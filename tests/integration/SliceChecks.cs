using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.Json.Serialization;
using Westward;
using Westward.Content;
using Westward.Contracts;
using Westward.Sim;
using H = Westward.Contracts.HudSlots;

static class SliceChecks
{
    const int Seed = 20261222;
    static readonly JsonSerializerOptions Json = new JsonSerializerOptions {
        IncludeFields = true, Converters = { new JsonStringEnumConverter() }
    };

    static void Check(bool ok, string detail)
    {
        if (!ok) throw new Exception(detail);
    }

    public static void BrowserCampaign()
    {
        var data = JsonSerializer.Deserialize<ProfileData>(Console.ReadLine(), Json);
        ProfileData changed = null;
        var profile = new ProfileSession(data, snapshot => changed = snapshot);
        var session = new SliceSession(Seed, profile: profile);
        int revision = -1;
        string line;
        while ((line = Console.ReadLine()) != null)
        {
            var input = InputPacket.Decode(JsonSerializer.Deserialize<float[]>(line));
            session.Display(input, false, 1d / 60);
            var hud = session.Hud;
            Console.WriteLine(JsonSerializer.Serialize(new {
                slots = hud.Slots, meta = revision == hud.MetaRevision ? null : hud.MetaJson, save = changed
            }, Json));
            revision = hud.MetaRevision;
            changed = null;
            session.Sim?.ClearEvents();
        }
    }

    public static void Browser()
    {
        var session = new SliceSession(Seed, new RulesCompiler(false).Compile(SliceRules.Create()));
        string line;
        while ((line = Console.ReadLine()) != null)
        {
            var input = InputPacket.Decode(JsonSerializer.Deserialize<float[]>(line));
            session.Display(input, false, 1d / 60);
            Console.WriteLine(JsonSerializer.Serialize(session.Hud.Slots));
            session.Sim?.ClearEvents();
        }
    }

    public static void Run(string resources, HashSet<string> art)
    {
        var source = SliceRules.Create();
        Check(JsonNode.DeepEquals(JsonNode.Parse(File.ReadAllText("rules-min.json")),
            JsonSerializer.SerializeToNode(source, Json)), "Runtime rules drifted from rules-min");
        var rules = new RulesCompiler(false).Compile(source);
        var original = JsonSerializer.Serialize(rules, Json);
        var cues = Directory.GetFiles(Path.Combine(resources, "Combat"), "*.ogg")
            .Select(Path.GetFileNameWithoutExtension).ToHashSet();
        CampaignChecks.Run(art, cues);
        string[] expected = null;
        foreach (int hz in new[] { 30, 60, 120 })
        {
            var a = SliceRules.Start(rules, Seed);
            var b = SliceRules.Start(rules, Seed);
            var heard = new List<string>();
            var audio = new CueRouter((name, gain) => heard.Add(name), cues.Contains);
            bool Known(string name) => name == "-" || art.Contains(name);
            var painter = new PixelPainter((name, x, y, w, h, flip, tint, angle) =>
                Check(Known(name) && !name.StartsWith("child"), name), Known);
            painter.BeginRun();
            audio.BeginRun();
            TickInput Input(int t) => new TickInput { Y = t >= 88 && t <= 96 ? 1 : 0, FireHeld = t >= 97 };
            for (int display = 0; display < 8 * hz; display++)
            {
                a.Advance(1d / hz, Input);
                b.Advance(1d / hz, Input);
                audio.Flush(b.Frame, b.Events, false);
                painter.Paint(b.Frame, b.Events);
                Check(JsonSerializer.Serialize(a.Frame, Json) == JsonSerializer.Serialize(b.Frame, Json)
                    && a.Events.SequenceEqual(b.Events), "Presentation changed simulation");
                a.ClearEvents();
                b.ClearEvents();
            }
            expected ??= heard.ToArray();
            Check(b.Frame.Tick == 480 && heard.Contains("enemy_warn") && heard.Contains("prop_break")
                && expected.SequenceEqual(heard), "cue replay");
            Console.WriteLine($"PASS M1/M5 {hz} Hz, 480 ticks, seed {Seed}, frames/events and {heard.Count} cues");
        }
        Check(original == JsonSerializer.Serialize(rules, Json), "Compiled arrays mutated");

        var session = new SliceSession(Seed, new RulesCompiler(false).Compile(SliceRules.Create()));
        var slots = session.Hud.Slots;
        var confirm = new InputFrame { Use = true, UseHeld = true };
        var shoot = new InputFrame { Fire = true };
        var walk = new InputFrame { X = 1 };
        int picked = 0, healed = 0, last = 0;
        void Step(InputFrame raw = default, double dt = 1d / 60, bool focusLost = false)
        {
            if (session.Display(raw, focusLost, dt)) last = 0;
            var sim = session.Sim;
            foreach (var e in sim.Events)
            {
                Check(e.Seq == ++last, "lost or repeated event");
                if (e.Kind == SimEventKind.RewardTaken) picked++;
                if (e.Kind == SimEventKind.HealApplied) healed++;
            }
            sim.ClearEvents();
            Check(slots[H.Ver] == 2 && slots[H.Phase] == (int)sim.Frame.Phase, "HUD wire");
        }
        void Until(Func<bool> done, InputFrame raw)
        {
            for (int i = 0; i < 3000 && !done(); i++) Step(raw);
            Check(done(), $"stalled phase {session.Sim.Frame.Phase}, room {slots[H.Room]}, hp {slots[H.Hp]}");
        }

        Check(slots[H.Phase] == 0 && slots[H.Selection] == -1, "title");
        Step(confirm, 0);
        Check(slots[H.Enemies] == 4 && session.Sim.Frame.Actors[1].Kind == ActorKind.Gunner, "first confirm");
        Step(default, 0);
        Step(default, 2);
        Check(session.Sim.Frame.Tick == 5, "catch-up");
        Step(shoot, 0, true);
        Step(shoot, 1);
        Check(session.Sim.Frame.Paused && session.Sim.Frame.Tick == 5, "focus freeze");
        Step(new InputFrame { Pause = true }, 0);
        Step(shoot);
        Check(!session.Sim.Frame.Paused && slots[H.Ammo] == 5, "neutral required");
        Step();
        Step(new InputFrame { Roll = true });
        Check(slots[H.RollTicks] == 81 && session.Sim.RollTicks == 15, "cooldown vs roll travel");
        Until(() => session.Sim.Frame.Phase == RunPhase.Lost, default);
        Step();
        Step(confirm);
        Check(session.Sim.Seed == Seed + 1 && slots[H.Hp] == 100 && session.Sim.Frame.Tick == 0, "retry");
        Until(() => session.Sim.Frame.Tick == 96, default);
        Until(() => session.Sim.Frame.Phase == RunPhase.ExitReady, shoot);
        Until(() => (slots[H.Flags] & (int)HudFlags.NearExit) != 0, walk);
        int hp = slots[H.Hp];
        Step(new InputFrame { Use = true, Roll = true, Fire = true, Pick = 3 }, 1);
        Check(session.Picking && session.Sim.Cards.SequenceEqual(Rewards.Draft(rules, Seed + 1, 1)), "draft order");
        Step(new InputFrame { UseHeld = true });
        Step();
        Step(new InputFrame { NavEdge = 1 }, 0);
        Check(slots[H.Selection] == 1 && picked == 0, "gate use leaked to draft");
        Step(new InputFrame { Pick = 1 }, 0);
        var wood = session.Sim.Frame.Props[0];
        Check(picked == 1 && healed == 1 && slots[H.Room] == 2 && hp < 100 &&
            slots[H.Hp] == Rewards.FloorHeal(rules.Heal, hp, 100, 2) &&
            wood.Id == 11 && wood.Kind == PropKind.Wood && wood.X == 160 && wood.Y == 295, "room 2 entry");
        Step();
        Until(() => session.Sim.Frame.Phase == RunPhase.ExitReady, shoot);
        Until(() => session.Sim.Frame.Exit.CanUse, walk);
        Step(confirm);
        Check(session.Sim.Frame.Phase == RunPhase.Won && slots[H.Kills] == 10 && healed == 1 && picked == 1, "win");
        Check(JsonNode.Parse(session.Hud.MetaJson)["result"]["kills"].GetValue<int>() == 10, "result meta");
        Console.WriteLine("PASS V2 rules, focus, death/retry, draft, wood, floor heal, 2 rooms, 10 kills");
    }
}
