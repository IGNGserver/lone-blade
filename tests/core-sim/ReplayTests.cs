using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.Json;
using Westward.Contracts;
using Westward.Sim;

static partial class CoreSimTests
{
    static void Pause()
    {
        var sim = Run();
        sim.Advance(1d / 120, _ => Fire);
        var interrupt = Read<JsonElement>("input-v2-13")[3].GetProperty("Expected");
        sim.Step(JsonSerializer.Deserialize<TickInput>(interrupt.GetRawText(), Json));
        Check(sim.Frame.Paused && sim.Advance(1, _ => Fire) == 0, "interrupt");
        sim.Step(new TickInput { PausePressed = true, FireHeld = true });
        Check(sim.Advance(1d / 120, _ => Fire) == 0 && sim.Ammo == 5, "discard partial step");
        Check(sim.Advance(2, _ => default) == 5 && sim.Advance(0, _ => Fire) == 0, "catch-up cap");
        sim.Step(Roll);
        Until(sim, 15);
        sim.Step(Fire);
        sim.Step(new TickInput { PausePressed = true });
        sim.Step(new TickInput { Interrupt = true, PausePressed = true });
        Check(sim.Frame.Tick == 16 && sim.Frame.Paused, "pause priority");
        sim.Step(new TickInput { PausePressed = true });
        Until(sim, 22);
        Check(sim.Ammo == 5, "flush buffered fire");
        var lost = Run();
        for (int i = 0; i < 1600 && lost.Frame.Phase == RunPhase.Combat; i++) lost.Step(default);
        int at = lost.Frame.Tick;
        lost.Step(Fire);
        Check(lost.Frame.Tick == at && lost.Frame.Phase == RunPhase.Lost, "lost freezes");
        var retry = Run();
        Check(retry.Frame.Tick == 0 && retry.Events.Count == 0 && Player(retry).Hp == 100, "fresh retry");
    }

    static List<string> Trace(int rate)
    {
        var sim = Run();
        var trace = new List<string>();
        for (int frame = 0; frame < 8 * rate; frame++)
        {
            sim.Advance(1d / rate, t => {
                trace.Add(JsonSerializer.Serialize(sim.Frame, Json));
                return new TickInput { Y = t >= 88 && t <= 96 ? 1 : 0, FireHeld = t >= 97 };
            });
        }
        Check(sim.Frame.Tick == 480, "tick count");
        trace.Add(JsonSerializer.Serialize(sim.Frame, Json));
        trace.Add(JsonSerializer.Serialize(sim.Events, Json));
        return trace;
    }

    static void SeedTrace()
    {
        var fixture = Read<JsonElement>("seed-room1");
        var expected = fixture.GetProperty("Expected");
        var sim = Run();
        Check(fixture.GetProperty("Seed").GetInt32() == sim.Seed &&
            fixture.GetProperty("Revision").GetInt32() == sim.Revision, "seed/revision");
        Check(sim.Frame.Room == 1 && sim.Frame.RemainingEnemies == 4 && sim.Frame.PropCount == 0 &&
            sim.Frame.Actors[1].X == expected.GetProperty("FirstGunnerX").GetInt32(), "opener");
        int at = expected.GetProperty("FirstLockTick").GetInt32();
        Until(sim, at - 1);
        Check(sim.Frame.AttackCount == 0, "safety");
        sim.Step(default);
        Check(sim.Frame.AttackCount == 1 && sim.Frame.Attacks[0].TicksToResolve + at ==
            expected.GetProperty("FirstResolveTick").GetInt32(), "first strike");
        int total = 0;
        foreach (var packet in expected.GetProperty("Packets").EnumerateArray())
        {
            while (sim.Frame.ActorCount == 1 && sim.Frame.Tick < 1500) sim.Step(default);
            Check(sim.Frame.ActorCount == packet.GetArrayLength() + 1, "packet size");
            int index = 1;
            foreach (var id in packet.EnumerateArray())
            {
                var actor = sim.Frame.Actors[index++];
                Check((int)actor.Kind - 1 == id.GetInt32(), "packet order");
                total += (int)actor.Hp;
            }
            while (sim.Frame.ActorCount > 1 && sim.Frame.Tick < 1500) sim.Step(Fire);
        }
        Check(total == expected.GetProperty("TotalEnemyHp").GetInt32() && sim.Frame.Kills == 4, "roster");
        var trace = Trace(60);
        Check(trace.SequenceEqual(Trace(30)) && trace.SequenceEqual(Trace(120)), "frame and event replay");
        Console.WriteLine($"seed={Seed}, revision={sim.Revision}, 480 ticks at 30/60/120 Hz, hp={total}");
    }

    static void Events()
    {
        // Independent room-4 scenario. Arrange an impact at 444 using a longer
        // test tell. Attack IDs are run-local, so bind the fixture ID to ours.
        var r = Rules();
        r.Rooms.Rooms[0].Id = 4;
        r.Rooms.Rooms[0].Packets = new[] { 1 };
        r.Enemies.Enemies[0].PreferRange = 600;
        r.Enemies.Enemies[0].Attacks[0].LockTicks = 369;
        var sim = Run(r);
        Until(sim, 419);
        sim.Step(Fire);
        Until(sim, 435);
        Until(sim, 444, new TickInput { Y = 1 });
        sim.Step(Fire);
        var expected = Read<SimEvent[]>("events-perfect-counter");
        var events = sim.Events;
        for (int i = 0; i < events.Count; i++)
            Check(events[i].Seq == i + 1 && (i == 0 || events[i - 1].Tick <= events[i].Tick), "total order");
        // Project out ShotHit, the counter's Shot and ExitReady, which have
        // their own consumers and are absent from the six-event excerpt.
        var actual = events.Where(e => e.Kind != SimEventKind.ShotHit && e.Kind != SimEventKind.ExitReady
            && !(e.Kind == SimEventKind.Shot && e.Flags == 1)).ToArray();
        Check(actual.Length == expected.Length && actual[1].B == actual[2].C && actual[1].B > 0
            && expected[1].B == expected[2].C, "event linkage");
        for (int i = 0; i < actual.Length; i++)
        {
            var a = actual[i];
            var e = expected[i];
            Check(e.Seq == i + 1 && a.Tick == e.Tick && a.Kind == e.Kind && a.A == e.A &&
                (a.Kind == SimEventKind.PerfectDodge || a.B == e.B) &&
                (a.Kind == SimEventKind.CounterHit || a.C == e.C) &&
                a.Flags == e.Flags && a.Value == e.Value, $"event {i}: {JsonSerializer.Serialize(a, Json)}");
        }
        sim.ClearEvents();
        Until(sim, 500);
        Check(sim.Events.Count == 0, "no repeat on clear");
    }

    static void Transitions()
    {
        var heal = Rules().Heal;
        Check(CombatSim.EntryHealth(0, 100, 5, heal) == 0 && CombatSim.EntryHealth(1, 100, 2, heal) == 40
            && CombatSim.EntryHealth(48, 100, 2, heal) == 56 && CombatSim.EntryHealth(95, 100, 2, heal) == 100
            && CombatSim.EntryHealth(1, 115, 12, heal) == 69, "heal floors");
        var sim = Run();
        Until(sim, 96);
        while (sim.Frame.Phase == RunPhase.Combat && sim.Frame.Tick < 2000)
            sim.Step(sim.Frame.ActorCount > 1 ? Fire : default);
        Check(sim.Frame.Phase == RunPhase.ExitReady && Count(sim, SimEventKind.RoomCleared) == 1, "clear");
        while (!sim.Frame.Exit.CanUse && sim.Frame.Tick < 2300) sim.Step(new TickInput { X = 1 });
        int hp = (int)Player(sim).Hp;
        sim.Step(new TickInput { UsePressed = true, Pick = 1 });
        int tick = sim.Frame.Tick;
        var ids = Read<JsonElement>("seed-room1").GetProperty("Expected").GetProperty("DraftCardIds");
        Check(sim.Frame.Phase == RunPhase.Draft && sim.Cards.SequenceEqual(
            ids.EnumerateArray().Select(x => x.GetInt32())), "exit before pick");
        sim.Step(default);
        sim.Step(new TickInput { Pick = 1 });
        Check(sim.Frame.Tick == tick && sim.Frame.Room == 2 && sim.Ammo == 5 && sim.Frame.Props[0].Id == 11
            && Player(sim).Hp == CombatSim.EntryHealth(hp, 100, 2, heal), "transition");
        sim.Step(default);
        Check(Count(sim, SimEventKind.HealApplied) == 1 && Count(sim, SimEventKind.RewardTaken) == 1, "once");
    }
}
