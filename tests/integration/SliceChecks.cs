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

    public static void BrowserCampaign(CompiledRules rules, bool market = false)
    {
        var data = JsonSerializer.Deserialize<ProfileData>(Console.ReadLine(), Json);
        ProfileData changed = null;
        var profile = new ProfileSession(data, snapshot => changed = snapshot);
        var storage = rules.Revision == GameEntry.Round3Revision ?
            new MemorySaveStorage { Raw = Console.ReadLine() } : null;
        int writes = 0;
        var session = new SliceSession(Seed, rules, profile, storage == null ? null : new SaveSession(storage));
        if (market) CampaignChecks.ReachMarket(session);
        int version = GameEntry.Bridge(session.Mode);
        var host = new BrowserHost();
        int revision = -1;
        string line;
        while ((line = Console.ReadLine()) != null)
        {
            if (storage != null)
            {
                using var raw = JsonDocument.Parse(line);
                session.MenuClick(raw.RootElement.GetProperty("click").GetInt32());
                WatchBridge.Packet = raw.RootElement.GetProperty("input").Deserialize<float[]>();
            }
            else WatchBridge.Packet = JsonSerializer.Deserialize<float[]>(line);
            Check(host.TryRead(version, out var input), "Rejected browser packet");
            session.Display(input, false, 1d / 60);
            var hud = session.Hud;
            if (version >= WatchReadV3.Version)
            {
                WatchBridge.Slots = null;
                WatchBridge.Metadata = null;
                if (storage != null) host.PresentV4(hud);
                else host.PresentV3(hud);
                Check(WatchBridge.Slots == hud.Slots, "Missing browser presentation");
                Console.WriteLine(JsonSerializer.Serialize(new {
                    slots = WatchBridge.Slots, meta = WatchBridge.Metadata, save = changed,
                    catalog = storage != null && writes != storage.Writes ? storage.Raw : null,
                    jumped = session.Sim?.Events.Any(e => e.Kind == Round2Events.DoubleJumped) == true,
                    hits = session.Sim?.Events.Where(e => e.Kind == Round2Events.MeleeSlash).Sum(e => e.Value) ?? 0
                }, Json));
            }
            else Console.WriteLine(JsonSerializer.Serialize(new {
                slots = hud.Slots, meta = revision == hud.MetaRevision ? null : hud.MetaJson, save = changed
            }, Json));
            writes = storage?.Writes ?? 0;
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

    // Sample the same holds and single edges on 2-tick boundaries. At 120 Hz
    // some displays take no step, at 30 Hz the pair shares one event flush.
    static void CheckRound2Clock(CompiledRules rules)
    {
        var expected = new List<string>();
        foreach (int hz in new[] { 60, 30, 120 })
        {
            var session = new SliceSession(Seed, rules);
            session.Display(new InputFrame { Use = true }, false, 0);
            var sim = session.Sim;
            session.Display(default, false, 0);
            sim.ClearEvents();
            var events = new List<SimEvent>();
            for (int t = 0; t < 240; t += 2)
            {
                events.Clear();
                for (int i = 0; i < hz / 30; i++)
                {
                    session.Display(new InputFrame {
                        JumpPressed = i == 0 && t == 0, JumpHeld = t < 12,
                        Fire = t < 30 || t >= 90, SlidePressed = i == 0 && t == 46,
                        X = t >= 46 && t < 76 ? 1 : 0, Use = i == 0 && t == 80, UseHeld = t == 80
                    }, false, 1d / hz);
                    events.AddRange(sim.Events);
                    sim.ClearEvents();
                }
                var f = sim.Frame;
                var w = f.World;
                var snapshot = JsonSerializer.Serialize(new {
                    f.Tick, f.Phase, f.Room, f.Exit, f.Kills, actors = f.Actors.Take(f.ActorCount),
                    w.Objective, w.Interaction, w.Aim, bodies = w.Bodies.Take(w.BodyCount),
                    surfaces = w.Surfaces.Take(w.SurfaceCount), mechanisms = w.Mechanisms.Take(w.MechanismCount),
                    threats = w.Threats.Take(w.ThreatCount), projectiles = w.Projectiles.Take(w.ProjectileCount),
                    spawns = w.Spawns.Take(w.SpawnCount), events
                }, Json);
                if (hz == 60) expected.Add(snapshot);
                Check(f.Tick == t + 2 && expected[t / 2] == snapshot, $"V3 clock {hz} Hz, seed {Seed}, tick {t + 2}");
            }
            Check(session.Hud.Slots[HudSlotsV3.Done] == 1, "V3 clock must light one lantern");
        }
        Console.WriteLine("PASS V3 SliceSession 30/60/120 Hz, 240 ticks, jump, slide, fire, lantern, frames and events");
    }

    public static void Run(string resources, HashSet<string> art)
    {
        var source = SliceRules.Create();
        Check(JsonNode.DeepEquals(JsonNode.Parse(File.ReadAllText("rules-min.json")),
            JsonSerializer.SerializeToNode(source, Json)), "Runtime rules drifted from rules-min");
        var rules = new RulesCompiler(false).Compile(source);
        CheckEntries(rules);
        var original = JsonSerializer.Serialize(rules, Json);
        var cues = Directory.GetFiles(Path.Combine(resources, "Combat"), "*.ogg")
            .Select(Path.GetFileNameWithoutExtension).ToHashSet();
        CampaignChecks.Run(art, cues);
        var wave = Path.Combine(resources, "../Runtime/Audio/Resources/Wave2");
        cues.UnionWith(Directory.GetFiles(wave, "*.ogg").Select(Path.GetFileNameWithoutExtension));
        CampaignChecks.Round3(CampaignChecks.Load(resources));
        var round2 = new RulesCompiler().Compile(CampaignRules.CreateRound2());
        CheckRound2Clock(round2);
        using (var ledger = File.CreateText(Path.Combine(resources, "../../../ledger.jsonl")))
            CampaignChecks.Round2(round2, art, cues, p => ledger.WriteLine(JsonSerializer.Serialize(p, Json)));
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

    static void CheckEntries(CompiledRules fixture)
    {
        var campaign = new RulesCompiler().Compile(CampaignRules.Create());
        Check(new SliceSession(Seed, fixture).Mode == CampaignMode.TwoRoomFixture &&
            new SliceSession(Seed, campaign).Mode == CampaignMode.Campaign, "Revision 1/2 route");
        var session = new SliceSession(Seed);
        Check(session.Mode == CampaignMode.Round3 && GameEntry.Matches(4, 17, session.Hud.Slots),
            "default Round 3 menu");
        // Deliberately use the fixture's two rooms. A count-based selector would start V2 here.
        var v3 = new CompiledRules(new GameRulesV3 { Rooms = fixture.Rooms, Round2 = new Round2Book() });
        var profile = new ProfileSession(new ProfileData(), _ => throw new Exception("Invalid book wrote a profile"));
        try { _ = new SliceSession(Seed, v3, profile); throw new Exception("V3 fell through to V2"); }
        catch (ArgumentException e) when (e.ParamName == "rules") { }
        try { _ = SliceRules.Start(v3, Seed); throw new Exception("V3 ran as fixture"); }
        catch (ArgumentException e) when (e.ParamName == "rules") { }
        try { _ = new CampaignRun(v3, Seed, 0, profile.Read()); throw new Exception("V3 used old packets"); }
        catch (ArgumentException e) when (e.ParamName == "rules") { }
        var wrong = new CompiledRules(new GameRules { Revision = 2, Rooms = fixture.Rooms });
        try { _ = new SliceSession(Seed, wrong); throw new Exception("Revision 2 used two-room fallback"); }
        catch (ArgumentException e) when (e.ParamName == "rules") { }
        Console.WriteLine("PASS V1/V2/V3/V4 rules: revision selects campaign, mismatched books rejected before play");
    }
}
