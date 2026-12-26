using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.Json.Nodes;
using System.Text.Json;
using System.IO;
using Westward.Data;
using Westward;
using Westward.Content;
using Westward.Contracts;
using Westward.Sim;
using H = Westward.Contracts.HudSlots;

// Only the serialized fields and conversions are needed outside the Editor.
namespace UnityEngine
{
    public class ScriptableObject
    {
        public static implicit operator bool(ScriptableObject asset) => asset != null;
    }
}

static class CampaignChecks
{
    // V2 regression. Only public controls, including a real walk to every exit.
    static InputFrame LegacyPilot(CombatSim sim)
    {
        var f = sim.Frame;
        var p = f.Actors[0];
        if (f.Phase == RunPhase.ExitReady)
        {
            int dy = -1;
            for (int i = 0; i < f.PropCount; i++)
                if (f.Props[i].Kind == PropKind.Wood && f.Props[i].Y < 306) dy = 1;
            return new InputFrame { Use = f.Exit.CanUse, X = Math.Sign(f.Exit.X - p.X), Y = dy };
        }
        if (f.Phase == RunPhase.Draft)
        {
            foreach (int id in new[] { 2, 3, 1, 8, 6, 4, 5, 11 })
                for (byte i = 0; i < 3; i++)
                    if (sim.Cards[i] == id) return new InputFrame { Pick = (byte)(i + 1) };
            return new InputFrame { Pick = 1 };
        }
        var input = new InputFrame { Fire = f.ActorCount > 1 };
        for (int i = 0; i < f.AttackCount; i++)
        {
            var a = f.Attacks[i];
            if (a.Stage != 0 || p.X < a.Bounds.X0 || p.X > a.Bounds.X1) continue;
            if (a.Kind == AttackKind.BossGun || a.Kind == AttackKind.GunLine)
            {
                if (a.TicksToResolve <= 10 && p.Y >= a.Bounds.Y0 && p.Y < a.Bounds.Y1)
                    input.Y = a.Bounds.Y0 <= 298 ? 1 : -1;
            }
            else if (a.TicksToResolve == 1 && sim.CooldownTicks == 0)
            {
                input.X = -1;
                input.Roll = true;
            }
        }
        return input;
    }

    public static void Run(HashSet<string> art, HashSet<string> cues)
    {
        const int seed = 20261222;
        var rules = new RulesCompiler().Compile(CampaignRules.Create());
        var planner = new RoomPlanner(rules);
        var profile = new ProfileSession(new ProfileData());
        var session = new SliceSession(seed, rules, profile);
        var slots = session.Hud.Slots;
        var audio = new CueRouter((name, gain) => Check(cues.Contains(name), name), cues.Contains);
        bool Known(string name) => name == "-" || art.Contains(name);
        var painter = new PixelPainter((name, x, y, w, h, flip, tint, angle) => Check(Known(name), name), Known);
        void Check(bool ok, string reason)
        {
            if (!ok) throw new Exception($"campaign {reason}, room={slots[H.Room]} tick={session.Sim?.Frame.Tick} hp={slots[H.Hp]}");
        }
        void Menu(InputFrame input = default)
        {
            session.Display(input, false, 0);
            session.Sim?.ClearEvents();
        }
        for (int tier = 0; tier <= 2; tier++)
        {
            if (tier > 0)
            {
                Menu();
                Menu(new InputFrame { Pick = 2 });
                Check(session.Loadout, "result to loadout");
                Menu(new InputFrame { Pause = true });
                Menu();
                Check(slots[H.Tier] == tier, "difficulty");
            }
            Menu(new InputFrame { Use = true });
            var sim = session.Sim;
            Check(sim.Revision == 2 && sim.Tier == tier && sim.Seed == seed + tier, "new run");
            audio.BeginRun();
            painter.BeginRun();
            int room = 0, clears = 0, picks = 0, heals = 0, kills = 0, phases = 0;
            for (int step = 0; step < 120000 && sim.Frame.Phase != RunPhase.Won; step++)
            {
                var f = sim.Frame;
                Check(f.Phase != RunPhase.Lost, "lost");
                if (room != f.Room)
                {
                    Check(++room == f.Room, "room order");
                    Menu(); // Release the overlay before holding fire.
                    var plan = planner.Plan((uint)sim.Seed, room, tier: tier);
                    Check(plan.Total == f.RemainingEnemies && f.Exit.X == plan.ExitX, "plan");
                    var reserved = new HashSet<int>();
                    if (room != 1 && room != 9 && room != 12)
                        foreach (int slot in plan.SpawnIndices[0])
                        {
                            if (reserved.Count == plan.LiveCap ||
                                !plan.TrySafeSpawn(slot, RoomPlan.EntryX, reserved, out var point)) break;
                            var marker = sim.Markers[reserved.Count];
                            Check(marker.X == point.X && marker.Y == point.Y && marker.At == f.Tick + 45 &&
                                marker.EnemyId == plan.Packets[0][reserved.Count], "marker");
                            reserved.Add(point.Id);
                        }
                    Check(sim.Markers.Count == reserved.Count, "opener");
                    if (room == 12) Check(f.BossHp == 1650 && f.Actors[1].X == 465, "boss");
                    kills += plan.Total;
                }
                if (room == 9 && sim.RoomTicks < 444)
                    Check(f.ActorCount == 1 && sim.Markers.Count == 0, "early spawn");
                session.Display(LegacyPilot(sim), false, 1d / 60);
                foreach (var e in sim.Events)
                {
                    if (e.Kind == SimEventKind.BossPhase) phases++;
                    if (e.Kind == SimEventKind.RoomCleared) clears++;
                    if (e.Kind == SimEventKind.RewardTaken) picks++;
                    if (e.Kind == SimEventKind.HealApplied && e.C == 0) heals++;
                }
                audio.Flush(f, sim.Events, false);
                painter.Paint(f, sim.Events);
                sim.ClearEvents();
            }
            Check(sim.Frame.Phase == RunPhase.Won && clears == 12 && picks == 11 && heals == 11 &&
                phases == 1 && kills == (tier == 0 ? 105 : 114) && kills == sim.Frame.Kills, "completion");
            Menu();
            var saved = profile.Read();
            Check(saved.awardMask == 15 && saved.best[tier] == sim.Frame.Tick && saved.seals == 5 * (tier + 1) &&
                slots[H.Seals] == saved.seals && JsonNode.Parse(session.Hud.MetaJson)["result"]["seals"].GetValue<int>() == 5,
                "settlement");
            Console.WriteLine($"PASS V2 campaign tier={tier} seed={sim.Seed} rooms={room} kills={kills} picks={picks} ticks={sim.Frame.Tick} seals={sim.Seals}");
        }
        Menu(new InputFrame { Pick = 2 });
        Menu();
        for (byte i = 1; i <= 3; i++) Menu(new InputFrame { Pick = i });
        Check(profile.Read().weapon == 2 && slots[H.Seals] == 5, "purchases");
        Menu(new InputFrame { Use = true });
        Check(session.Sim.Frame.Tick == 0 && JsonNode.Parse(session.Hud.MetaJson)["result"] == null, "retry");
        Menu();
        session.Display(new InputFrame { Fire = true }, false, 1d / 60);
        Check(session.Sim.Events.Any(e => e.Kind == SimEventKind.ShotHit && e.B == 2 && e.Value == 8), "short gun");
    }

    internal static CompiledRules Load(string resources)
    {
        var options = new JsonSerializerOptions { IncludeFields = true,
            UnmappedMemberHandling = System.Text.Json.Serialization.JsonUnmappedMemberHandling.Disallow };
        var raw = File.ReadAllText(Path.Combine(resources, "../../../campaign.json"));
        var asset = JsonSerializer.Deserialize<GameRulesAsset>(raw, options);
        var compiled = asset.Compile();
        string Json(object value) => JsonSerializer.Serialize(value, value.GetType(), options);
        if (!JsonNode.DeepEquals(JsonNode.Parse(raw), JsonNode.Parse(Json(asset))) ||
            Json(asset.ToDto()) != Json(CampaignRules.CreateRound3()) ||
            Json(compiled) != Json(SliceRules.DefaultCampaign()))
            throw new Exception("Staged YAML, authored DTO and compiled Round 3 rules disagree");
        return compiled;
    }

    internal static void Round3(CompiledRules rules)
    {
        void Check(bool ok, string detail)
        {
            if (!ok) throw new Exception("V4 " + detail);
        }
        for (int weapon = 1; weapon <= 3; weapon++)
        for (int tier = 0; tier <= 2; tier++)
        {
            var disk = new MemorySaveStorage();
            var data = new ProfileData { weapon = weapon, unlocked = new[] { 2, 3 },
                clearedTier = 2, best = new[] { 50000, 50000, 50000 } };
            SliceSession NewSession() => new SliceSession(20261222, rules,
                new ProfileSession(data, p => data = p), new SaveSession(disk));
            bool replay = tier == 0 && weapon == 1;
            if (replay)
            {
                // A valid envelope can still carry an impossible magazine.
                var invalid = new RunSaveSlot { seed = 99, hp = 100, maxHp = 100, ammo = 8 };
                Check(new SaveSession(disk).SaveManual(3, invalid), "invalid fixture");
            }
            var session = NewSession();
            void Display(InputFrame input = default, double seconds = 0)
            {
                session.Display(input, false, seconds);
                Check(GameEntry.Matches(4, 17, session.Hud.Slots), "HUD");
                session.Sim?.ClearEvents();
            }
            void Click(int index)
            {
                session.MenuClick(session.MenuPageCode + index);
                Display();
            }
            Click(2);
            for (int i = 0; i < tier; i++) Click(4);
            Click(5);
            Display();
            var sim = session.Sim;
            Check(sim.Tier == tier && sim.Revision == 4 && session.Hud.Slots[H.Capacity] == sim.MagazineCapacity,
                "loadout and magazine");
            if (replay)
            {
                Display(new InputFrame { Pause = true });
                Click(2);
                Click(9);
                Check(session.Sim == sim && sim.Frame.Paused && data.run == 1 &&
                    session.Hud.Slots[H.Phase] == (int)WirePhase.SaveLoad, "invalid load replaced run");
                Click(11);
                Check(session.Hud.Slots[H.Selection] == 27 && new SaveSession(disk).GetSlot(3).occupied,
                    "delete confirmation");
                Click(11);
                Check(!new SaveSession(disk).GetSlot(3).occupied, "delete");
                Click(7); // Manual slot 2, before earning any seals.
                Click(0);
                Display();
            }
            // Heavy changes travel time. Certify a new input sequence over a copy
            // of the actual plan, without changing the live blueprint or actors.
            IReadOnlyList<RouteStep> Route(RoomBlueprint b)
            {
                int speed = rules.Round3.Weapons.Single(w => w.WeaponId == weapon).MoveSpeedPct;
                if (speed == 100) return b.SafeRoute;
                var motion = MotionSpec.PlayerRound3;
                motion.WalkPixelsPerSecond = rules.Start.WalkSpeed * speed / 100;
                motion.DepthPixelsPerSecond = rules.Start.DepthSpeed * speed / 100;
                var copy = new RoomLayout {
                    RoomId = b.RoomId, MapId = b.MapId, Entry = b.Entry, Door = b.Door,
                    Objective = b.Objective, Director = b.Director, Anchors = b.Anchors.ToArray(),
                    Surfaces = b.Surfaces.ToArray(), Mechanisms = b.Mechanisms.ToArray(),
                    Links = b.Links.ToArray(), Spawns = b.Spawns.ToArray(), Targets = b.Targets.ToArray()
                };
                RouteProof.Build(copy, motion);
                return copy.SafeRoute;
            }
            int room = 0;
            foreach (var action in Round2Checks.Pilot(sim, Route))
            {
                if (room != sim.Frame.Room)
                {
                    var auto = new SaveSession(disk).GetSlot(0);
                    Check(auto.occupied && auto.room == ++room && auto.weaponId == weapon &&
                        auto.tier == tier && auto.seed == sim.Seed, "room checkpoint");
                }
                if (action.Pick != 0 && room == 4)
                {
                    Display(new InputFrame { Pause = true });
                    Click(1);
                    Click(4);
                    Click(0);
                    Display();
                    Check(!sim.Frame.Paused && sim.Frame.Phase == RunPhase.Draft, "resume draft");
                }
                Display(Decode(action), 1d / 60);
                if (action.Pick != 0) Display();
            }
            Check(room == 12 && sim.Frame.Phase == RunPhase.Won && data.seals == 5 &&
                !new SaveSession(disk).GetSlot(0).occupied, "win and auto cleanup");
            session = NewSession();
            Click(1);
            Click(3);
            Check(session.Sim.Frame.Room == 4 && session.Sim.Frame.Phase == RunPhase.Draft &&
                data.awardMask == 7 && data.seals == 5, "reload paid draft");
            Display(new InputFrame { Pick = 1 });
            Check(session.Sim.Frame.Room == 5 && new SaveSession(disk).GetSlot(0).room == 5, "draft to room 5");
            if (replay)
            {
                session = NewSession();
                Click(1);
                Click(6);
                Display();
                // Restoring enters the checkpoint after the fresh simulation's bootstrap room.
                foreach (var action in Round2Checks.Pilot(session.Sim, restored: true))
                {
                    Display(Decode(action), 1d / 60);
                    if (action.Pick != 0) Display();
                }
                Check(session.Sim.Frame.Phase == RunPhase.Won && data.seals == 5 &&
                    data.awardMask == 15, "old manual checkpoint paid twice");
                Console.WriteLine("PASS V4 invalid load, delete confirmation and a second win from room 1 without duplicate seals");
            }
            Console.WriteLine($"PASS V4 YAML campaign tier={tier} weapon={weapon} rooms={room} ticks={sim.Frame.Tick} seals={data.seals}, manual draft reload");
        }
    }

    static InputFrame Decode(TickInput action)
    {
        float Bit(bool value) => value ? 1 : 0;
        var packet = new[] { action.X, action.Y, action.AimX, action.AimY, Bit(action.Point),
            Bit(action.FireHeld), Bit(action.UsePressed), Bit(action.SlidePressed), 0, 0,
            Bit(action.UseHeld), action.NavEdge, action.Pick, Bit(action.JumpPressed), Bit(action.JumpHeld) };
        return InputPacket.Decode(packet, WatchReadV3.Version);
    }

    // Browser sample for room 6. Play through 1..5 without touching sim state
    // or shipping a skip command in the game. Hand control over before tick 1.
    internal static void ReachMarket(SliceSession session)
    {
        session.Display(new InputFrame { Use = true }, false, 0);
        var sim = session.Sim;
        session.Display(default, false, 0);
        sim.ClearEvents();
        foreach (var action in Round2Checks.Pilot(sim))
        {
            session.Display(Decode(action), false, 1d / 60);
            sim.ClearEvents();
            if (action.Pick != 0) session.Display(default, false, 0);
            if (sim.Frame.Room == 6 && sim.RoomTicks == 0) return;
        }
        throw new Exception("Market entry not reached");
    }

    internal static void Round2(CompiledRules rules, HashSet<string> art, HashSet<string> cues,
        Action<ProfileData> record)
    {
        const int seed = 20261222;
        ProfileData disk = null;
        var profile = new ProfileSession(new ProfileData(), snapshot => {
            disk = snapshot;
            record(snapshot);
        });
        var session = new SliceSession(seed, rules, profile);
        var slots = session.Hud.Slots;
        int layers = 0, seq = 0, exits = 0;
        var heard = new List<string>();
        var batch = new List<SimEvent>();
        bool Known(string name) => name == "-" || art.Contains(name);
        var painter = new PixelPainter((name, x, y, w, h, flip, tint, angle) => {
            Check(Known(name), name);
            layers++;
        }, Known);
        var audio = new CueRouter((name, gain) => {
            Check(cues.Contains(name), name);
            heard.Add(name);
        }, cues.Contains);
        void Check(bool ok, string reason)
        {
            var sim = session.Sim;
            if (!ok) throw new Exception($"Round 2 {reason}, seed={sim?.Seed} room={slots[H.Room]} tick={sim?.Frame.Tick}");
        }
        void Display(InputFrame raw = default, double seconds = 0, bool lost = false)
        {
            if (session.Display(raw, lost, seconds))
            {
                painter.BeginRun();
                audio.BeginRun();
                batch.Clear();
                heard.Clear();
                exits = seq = 0;
            }
            Check(GameEntry.Matches(3, 15, slots) && slots == session.Hud.Slots, "wire");
            var sim = session.Sim;
            if (sim == null) return;
            var f = sim.Frame;
            if (!session.Loadout)
            {
                var current = profile.Read();
                Check(slots[H.Room] == f.Room && slots[H.Enemies] == f.ActorCount - 1 &&
                    slots[HudSlotsV3.Done] == f.World.Objective.Done && slots[HudSlotsV3.Run] == current.run &&
                    slots[HudSlotsV3.Interaction] == (int)f.World.Interaction.Kind && slots[H.Seals] == current.seals,
                    "frame/profile/HUD");
            }
            foreach (var e in sim.Events)
            {
                Check(e.Seq == ++seq, "event order");
                batch.Add(e);
            }
            layers = 0;
            painter.Blueprint = sim.Blueprint;
            painter.Paint(f, sim.Events);
            Check(layers > 0, "empty scene");
            audio.Flush(f, sim.Events, session.Settings.mute);
            sim.ClearEvents();
        }

        Check(slots[H.Phase] == 0 && disk == null, "title");
        Console.WriteLine("PASS V3 defaults, 32-slot menu");
        for (int turn = 0; turn < 4; turn++)
        {
            int tier = Math.Min(2, turn);
            if (turn > 0)
            {
                Display();
                Display(new InputFrame { Pick = 2 });
                Check(session.Loadout, "loadout");
                Display();
                if (turn <= 2) Display(new InputFrame { Pause = true });
                else for (byte pick = 1; pick <= 3; pick++) Display(new InputFrame { Pick = pick });
                Display();
            }
            int balance = profile.Read().seals;
            Display(new InputFrame { Use = true });
            Display();
            var sim = session.Sim;
            var frame = sim.Frame;
            Check(sim.Revision == 3 && sim.Tier == tier && sim.Seed == seed + turn &&
                slots[HudSlotsV3.Run] == turn + 1 && profile.Read().weapon == (turn == 3 ? 2 : 1), "new run");
            int alive = 0;
            foreach (var action in Round2Checks.Pilot(sim))
            {
                if (action.UsePressed && frame.Exit.CanUse) exits++;
                Display(Decode(action), 1d / 60);
                if (frame.World.Objective.CompletedThisTick && frame.RemainingEnemies > 0) alive++;
                if (action.Pick != 0) Display(); // Neutral on leaving the draft, no extra simulation tick.
                Check(frame.Phase != RunPhase.Lost, "pilot died");
            }
            int Count(SimEventKind kind) => batch.Count(e => e.Kind == kind);
            Check(frame.Phase == RunPhase.Won && alive > 0 && exits == 12 &&
                Count(Round2Events.ObjectiveDone) == 12 && Count(SimEventKind.RoomCleared) == 12 &&
                Count(SimEventKind.ExitReady) == 12 && Count(SimEventKind.RewardTaken) == 11 &&
                batch.Count(e => e.Kind == SimEventKind.HealApplied && e.C == 0) == 11 &&
                Count(SimEventKind.BossPhase) == 1 && Count(SimEventKind.ProfileAward) == 3 &&
                batch[^2].Kind == SimEventKind.RunWon && batch[^1].Value == 3, "campaign ledger");
            Check(heard.Count(n => n == "talent_pick") == 11 && heard.Contains("shot_enemy"), "Wave 2 cues");
            var meta = JsonNode.Parse(session.Hud.MetaJson);
            Check(disk.Valid() && disk.run == turn + 1 && disk.awardMask == 15 && disk.clearedTier == tier &&
                disk.seals == balance + 5 && disk.best[tier] <= frame.Tick && meta["result"]["seals"].GetValue<int>() == 5 &&
                meta["weapon"].GetValue<int>() == disk.weapon && meta["run"].GetValue<int>() == disk.run, "saved result");
            Console.WriteLine($"PASS V3 session tier={tier} seed={sim.Seed} weapon={disk.weapon} ticks={frame.Tick} " +
                $"kills={frame.Kills} counters={sim.Counters} aliveExits={alive} exits={exits} picks/heals=11 phase=1 seals=5 balance={disk.seals}");
        }
        Display();
        Display(new InputFrame { Use = true });
        Display();
        Display(new InputFrame { JumpPressed = true, JumpHeld = true, Fire = true }, 2);
        Check(session.Sim.Frame.Tick == 5 && session.Sim.Frame.World.Bodies[0].Foot.Y > 0 && slots[H.Ammo] == 4,
            "catch-up and jump");
        Display(default, 1, true);
        Display(new InputFrame { Fire = true }, 1);
        Check(session.Sim.Frame.Paused && session.Sim.Frame.Tick == 5, "focus freeze");
        Display(new InputFrame { Pause = true });
        Display();
        // Leave the safe starting position and stop in the first lantern lane.
        for (int i = 0; i < 8; i++) Display(default, 5d / 60);
        Display(new InputFrame { X = 1, SlidePressed = true }, 1d / 60);
        Check(slots[HudSlotsV3.SlideCooldown] == 81, "slide cooldown");
        for (int i = 0; i < 6; i++) Display(new InputFrame { X = 1 }, 5d / 60);
        Check(slots[HudSlotsV3.Interaction] == (int)InteractionKind.Light, "slide to lantern");
        for (int i = 0; i < 1200 && session.Sim.Frame.Phase != RunPhase.Lost; i++) Display(default, 5d / 60);
        Check(session.Sim.Frame.Phase == RunPhase.Lost && disk.awardMask == 8, "idle death");
        Display();
        Display(new InputFrame { Use = true });
        Check(slots[HudSlotsV3.Run] == 6 && slots[H.Hp] == 100 && session.Sim.Frame.Tick == 0 &&
            JsonNode.Parse(session.Hud.MetaJson)["result"] == null, "clean retry");
        Console.WriteLine("PASS V3 catch-up, interruption, loss, retry and fresh feedback");
    }
}
