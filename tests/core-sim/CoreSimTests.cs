using System;
using System.IO;
using System.Linq;
using System.Text.Json;
using System.Text.Json.Serialization;
using Westward.Contracts;
using Westward.Sim;

static partial class CoreSimTests
{
    static string fixtures;
    const int Seed = 20261222;
    static readonly JsonSerializerOptions Json = new JsonSerializerOptions {
        IncludeFields = true, Converters = { new JsonStringEnumConverter() }
    };
    static T Read<T>(string name) =>
        JsonSerializer.Deserialize<T>(File.ReadAllText(Path.Combine(fixtures, name + ".json")), Json);

    static GameRules Rules()
    {
        var r = Read<GameRules>("rules-min");
        var doc = Read<JsonElement>("rules-min");
        int Stat(string key) => doc.GetProperty("Start").GetProperty(key).GetInt32();
        r.Start = new StatBlock(Stat("MaxHp"), Stat("Damage"), Stat("FireIntervalTicks"),
            Stat("ManualReloadTicks"), Stat("EmptyReloadTicks"), Stat("WalkSpeed"), Stat("DepthSpeed"),
            Stat("RollCooldownTicks"));
        var heal = doc.GetProperty("Heal");
        r.Heal = new HealRule(heal.GetProperty("NormalPct").GetInt32(), heal.GetProperty("ElevatedPct").GetInt32(),
            JsonSerializer.Deserialize<int[]>(heal.GetProperty("ElevatedRoomIds").GetRawText()));
        return r;
    }

    static CombatSim Run(GameRules r = null, params Placement[] props) =>
        new CombatSim(new CompiledRules(r ?? Rules()), Seed, props.Length == 0 ? null : room => props);

    static void Check(bool ok, string message)
    {
        if (!ok) throw new Exception(message);
    }

    static void Until(CombatSim sim, int tick, TickInput input = default)
    {
        while (sim.Frame.Tick < tick)
        {
            int before = sim.Frame.Tick;
            sim.Step(input);
            Check(sim.Frame.Tick == before + 1, $"frozen at {before} ({sim.Frame.Phase})");
        }
    }

    static TickInput Fire => new TickInput { FireHeld = true };
    static TickInput Roll => new TickInput { RollPressed = true };
    static ActorView Player(CombatSim sim) => sim.Frame.Actors[0];
    static int Count(CombatSim sim, SimEventKind kind) => sim.Events.Count(e => e.Kind == kind);

    static void Main(string[] args)
    {
        fixtures = args.Length == 0 ? "tests/contracts/fixtures" : args[0];
#if M4M5_INTEGRATION
        Round2Checks.Run();
        Round2Checks.Round3();
#endif
        foreach (Action test in new Action[] {
            Geometry, WalkWindow, RollWindow, Counter, Pause, SeedTrace, Events, Transitions,
            Scheduler, DoubleDodge, Axe, Shield, Wood, FireAndBarrels, FallingFire, Trade,
            ShieldRecovery, BossCycle, RageAndVolley, BossClock, Chain, WaveGates, Settlement, Campaign, RoomSweep
        })
        {
            test();
            Console.WriteLine("PASS " + test.Method.Name);
        }
    }

    static void Geometry()
    {
        var f = Read<Frame>("frame-gunner-lock");
        var sim = Run();
        Until(sim, 30);
        var line = sim.Frame.Attacks[0];
        Check(line.Bounds.Equals(f.Attacks[0].Bounds) && line.LockTicks == 66 && line.Flags == 3, "lock");
        foreach (int sign in new[] { -1, 1 })
        {
            var gun = new Footprint(AttackKind.GunLine, 315, sign, 290, 306, 8);
            var axe = new Footprint(AttackKind.AxeWedge, 315, sign, 54);
            var bash = new Footprint(AttackKind.ShieldBash, 315, sign, 88);
            float x = 315 + sign * 53;
            Check(!gun.Contains(x, 298) && gun.Contains(x, 298.01f) &&
                gun.Contains(x, 313.99f) && !gun.Contains(x, 314), "strict depth");
            Check(axe.Contains(315, 293) && axe.Contains(x, 318) && !axe.Contains(315 - sign, 306)
                && !axe.Contains(315 + sign * 54, 306), "axe near/far");
            Check(bash.Contains(315 + sign * 87, 306) && !bash.Contains(315 + sign * 88, 306), "bash");
        }
        Check(new Footprint(AttackKind.GunLine, 315, -1, 290, 306, 8).Contains(25, 306), "wall");
        Until(sim, 96);
        Check(Player(sim).Hp == 85 && Count(sim, SimEventKind.Damage) == 1, "stationary damage");
        Check(sim.Frame.Attacks[0].Stage == 1 && sim.Frame.Attacks[0].TicksToResolve == 0, "impact frame");
        sim.Step(default);
        Check(sim.Frame.AttackCount == 0 && sim.Frame.Actors[1].Pose == ActorPose.Recover, "recovery");
    }

    static CombatSim Dodge(int departure = 96)
    {
        var sim = Run();
        Until(sim, departure - 9);
        Until(sim, departure, new TickInput { Y = 1 });
        Until(sim, 96);
        return sim;
    }

    static void WalkWindow()
    {
        for (int lead = 0; lead <= 9; lead++)
        {
            var sim = Dodge(96 - lead);
            Check(Player(sim).Hp == 100 && sim.CounterTicks == (lead == 9 ? 0 : 48), $"walk T-{lead}");
            Check(Count(sim, SimEventKind.PerfectDodge) == (lead == 9 ? 0 : 1), "one award");
        }
        var back = Run();
        Until(back, 79);
        Until(back, 88, new TickInput { Y = 1 });
        Until(back, 96, new TickInput { Y = -1 });
        Check(Player(back).Hp == 85 && back.CounterTicks == 0, "re-entry");
        var killed = Run();
        Until(killed, 57);
        killed.Step(Fire);
        Until(killed, 76);
        killed.Step(Fire);
        Until(killed, 95);
        killed.Step(Fire);
        Check(Player(killed).Hp == 100 && killed.CounterTicks == 0 && killed.Frame.Kills == 1, "owner death");
    }

    static void RollWindow()
    {
        for (int age = 0; age < 16; age++)
        {
            var sim = Run();
            Until(sim, 95 - age);
            sim.Step(Roll);
            Until(sim, 96);
            Check(Player(sim).Hp == (age < 12 ? 100 : 85), $"roll damage age {age}");
            Check(sim.CounterTicks == (age < 8 ? 48 : 0), $"roll perfect age {age}");
        }
        var motion = Run();
        motion.Step(Roll);
        Until(motion, 16, new TickInput { X = -1, Y = 1 });
        Check(Player(motion).X == 147 && Player(motion).Y == 318 && motion.RollTicks == 0, "roll movement");
        Until(motion, 80);
        motion.Step(Roll);
        Check(Player(motion).X == 147, "cooldown early");
        motion.Step(Roll);
        Check(Player(motion).X == 152.75f, "cooldown ready");
        var tap = Run();
        Until(tap, 95);
        tap.Step(Roll);
        Until(tap, 105);
        tap.Step(Fire);
        Until(tap, 111);
        Check(tap.CounterTicks > 0 && tap.Ammo == 5, "no shot during roll");
        tap.Step(default);
        Check(Count(tap, SimEventKind.CounterHit) == 1 && tap.Ammo == 5, "buffered tap");

        var exit = Run();
        Until(exit, 87);
        Until(exit, 95, new TickInput { Y = 1 });
        exit.Step(new TickInput { Y = 1, RollPressed = true });
        Check(exit.Events.Single(e => e.Kind == SimEventKind.PerfectDodge).C == 1, "roll leaves on T");
    }

    static void Counter()
    {
        foreach (int delay in new[] { 1, 48, 49 })
        {
            var sim = Dodge();
            Until(sim, 95 + delay);
            Check(sim.Ammo == 5 && Count(sim, SimEventKind.Shot) == 0, "no auto counter");
            sim.Step(Fire);
            Check(sim.Ammo == (delay <= 48 ? 5 : 4) && sim.CounterTicks == 0, "counter end");
            Check(sim.Frame.Actors[1].Hp == (delay <= 48 ? 10 : 20), "counter damage");
            Until(sim, 114 + delay, Fire);
            Check(Count(sim, SimEventKind.Shot) == 1, "normal spacing after counter");
            sim.Step(Fire);
            Check(sim.Ammo == (delay <= 48 ? 4 : 3), "spacing ready");
        }
        var miss = Dodge();
        miss.Step(new TickInput { Point = true, AimX = 1, AimY = 1, FireHeld = true });
        Check(miss.Ammo == 5 && miss.CounterTicks == 0 && Count(miss, SimEventKind.CounterHit) == 0, "miss");
        var empty = Run();
        Until(empty, 87, new TickInput { Point = true, FireHeld = true });
        Until(empty, 96, new TickInput { Y = 1 });
        int remaining = empty.ReloadTicks;
        empty.Step(Fire);
        Check(remaining == 80 && empty.ReloadTicks == 79 && empty.Ammo == 0
            && Count(empty, SimEventKind.CounterHit) == 1, "parallel empty reload");
        var gap = Run();
        Until(gap, 87);
        Until(gap, 95, new TickInput { Y = 1 });
        gap.Step(new TickInput { Y = 1, FireHeld = true });
        Check(gap.Ammo == 4 && gap.CounterTicks == 48, "T ordinary shot");
        gap.Step(Fire);
        Check(gap.Frame.Kills == 1 && gap.Ammo == 4, "T+1 bypass interval");
        var manual = Run();
        manual.Step(Fire);
        manual.Step(new TickInput { UsePressed = true, UseHeld = true });
        Check(manual.ReloadTicks == 0, "reload waits for release");
        manual.Step(default);
        Check(manual.ReloadTicks == 69, "manual reload");
        Until(manual, 72);
        Check(manual.Ammo == 5 && Count(manual, SimEventKind.ReloadDone) == 1, "reload complete");
    }
}
