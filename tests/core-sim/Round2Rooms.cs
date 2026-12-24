#if M4M5_INTEGRATION
using System;
using System.Linq;
using Westward.Contracts;
using Westward.Sim;

static partial class Round2Checks
{
    static void Objectives()
    {
        var s = Arena(1);
        s.SetLife(1);
        s.Lifted(s.Hero, -70);
        s.Step(default);
        Check(s.Hero.Hp == 1 && s.Hero.Body.SupportId == s.Blueprint.Entry.SurfaceId, "tutorial pit rescue");
        Steps(s, 45);
        s.Lifted(s.Hero, -70);
        s.Step(default);
        Check(s.Frame.Phase == RunPhase.Lost && s.Cause == AttackKind.Pit, "tutorial floor applies once");
        s = Arena(3);
        var w = s.Frame.World;
        Steps(s, 90);
        Check(w.Objective.RemainingTicks == 1200, "hold has not started");
        s.Stand(256);
        Steps(s, 20);
        s.Step(Jump);
        Steps(s, 37, new TickInput { JumpHeld = true });
        Check(w.Objective.RemainingTicks == 1142, "hold counts airborne");
        s.Stand(200);
        Steps(s, 120);
        Check(w.Objective.RemainingTicks == 1052 && (w.Objective.Flags & ObjectiveFlags.InZone) == 0, "grace");
        s.Step(new TickInput { PausePressed = true });
        for (int i = 0; i < 30; i++) s.Step(default);
        Check(w.Objective.RemainingTicks == 1052, "paused clock");
        s.Step(new TickInput { PausePressed = true });
        s.Stand(256);
        Steps(s, 1051);
        s.Add(EnemyKind.Shield, 428, floor: 11);
        s.Step(Tap);
        Check(s.Frame.Phase == RunPhase.ExitReady && w.Objective.CompletedThisTick &&
            s.Frame.RemainingEnemies == 1 && s.Frame.Kills == 0 && w.Objective.RemainingTicks == 0 &&
            w.ThreatCount == 0 && w.SpawnCount == 0, "live exit");
        var events = s.Events.SkipWhile(e => e.Kind != Round2Events.ObjectiveAdvanced).Take(4).Select(e => e.Kind).ToArray();
        Check(events.SequenceEqual(new[] { Round2Events.ObjectiveAdvanced, Round2Events.ObjectiveDone,
            SimEventKind.RoomCleared, SimEventKind.ExitReady }), "completion stream");
        s.Stand(600, 2, 0, 99);
        s.Step(Tap);
        Check(!s.Frame.Exit.CanUse && !w.Objective.CompletedThisTick, "door Z");
        s.Stand(600, 1, 0, 99);
        s.Step(Jump);
        s.Step(Tap);
        Check(!s.Frame.Exit.CanUse && s.Frame.Phase == RunPhase.ExitReady, "door in air");
        Steps(s, 40);
        Check(s.Frame.Exit.CanUse, "door inclusive depth");
        int hp = s.Hero.Hp;
        s.Lifted(s.Hero, -70);
        s.Step(default);
        Check(s.Hero.Hp == hp && s.Frame.Phase == RunPhase.ExitReady, "free exit rescue");
        // The full campaign checks the real draft. This arena has skipped rooms.
        Check(Count(s, SimEventKind.RoomCleared) == 1, "completion once");

        s = Arena(5);
        var upper = s.Blueprint.Anchors.Single(a => a.Id == 30);
        s.Stand(upper.Foot.X / P);
        s.Step(default);
        Check(s.Frame.World.Objective.Done == 0, "no pickup through floor");
        s.Stand(upper.Foot.X / P, -4, 40, upper.SurfaceId);
        Steps(s, 6);
        Check(s.Frame.World.Objective.Done == 1 && s.Supplied == 1, "token once + supply");
        s.Step(Shoot);
        Check(s.Ammo == 5, "single ammo pickup");
        Steps(s, 19, Shoot);
        Check(s.Ammo == 4, "no duplicate supply");
        s = Arena(7);
        s.Step(default);
        var brazier = s.Blueprint.Mechanisms.Single(m => m.Id == 22);
        s.Step(new TickInput { Point = true, FireHeld = true, AimX = brazier.Origin.X / (float)P,
            AimY = 306 + brazier.Origin.Z / (float)P - 12 });
        Check(s.Frame.World.Aim.Target.Id != 22, "locked brazier");
        s.Stand(s.Blueprint.Anchors.Single(a => a.Id == 10).Foot.X / P);
        s.Step(Tap);
        s.Step(default);
        Check(s.LastRefusal == BookingRefusal.Spacing && s.Frame.World.ThreatCount == 1,
            "second brazier must not override first reservation");
        Steps(s, 30);
        Check(s.Frame.World.Mechanisms.Single(m => m.Entity.Id == 22).Phase == MechanismPhase.Warning &&
            s.Frame.World.Threats.Single(t => t.Source.Id == 22).StartTick == s.Frame.Tick + 36, "light unlocks fire");

        s = Arena(6);
        var winch = s.Blueprint.Mechanisms.Single(m => m.Id == 34);
        s.Step(new TickInput { FireHeld = true, Point = true, AimX = winch.Origin.X / (float)P,
            AimY = 306 + winch.Origin.Z / (float)P - 12 });
        Check(s.Frame.World.Aim.Target.Id == 34, "winch pointer");
        Steps(s, 70);
        Check(s.Frame.Props[0].Durability == 10 && s.Frame.Props[1].Durability == 30 &&
            s.Frame.World.Mechanisms.Single(m => m.Entity.Id == 31).Phase == MechanismPhase.Held, "chain 20 + bridge lock");
        Console.WriteLine("PASS V3 hold grace, live exit, height gate, pickup/supply, brazier unlock, bridge and barrel");
    }

    static void KeyAndTrade()
    {
        var s = Arena(4);
        var courier = s.Add(EnemyKind.Gunner, 520, floor: 11, critical: true);
        s.Lifted(courier, -70);
        s.Step(default);
        var w = s.Frame.World;
        var fallback = s.Blueprint.Anchors.Single(a => a.Id == s.Blueprint.Objective.DropAnchorId);
        Check(w.Objective.Critical.Kind == EntityKind.Pickup && w.Objective.Done == 0 &&
            w.Objective.Flags == ObjectiveFlags.KeyDropped && s.Rest == 91, "pit key + rest");
        var key = w.Bodies.Take(w.BodyCount).Single(b => b.Entity.Kind == EntityKind.Pickup);
        Check(key.Foot.Equals(fallback.Foot), "safe key fallback");
        s.Stand(fallback.Foot.X / P, -4, 0, fallback.SurfaceId);
        s.Step(default);
        Steps(s, 90);
        Check(s.Seals == 1 && Count(s, SimEventKind.ProfileAward) == 1 &&
            (w.Objective.Flags & ObjectiveFlags.KeyHeld) != 0 && w.Objective.Critical.Id == 0, "no repeated seals");

        s = Arena(8);
        s.Stand(230);
        courier = s.Add(EnemyKind.Axe, 230, critical: true);
        s.Lifted(courier, -70);
        s.Step(default);
        fallback = s.Blueprint.Anchors.Single(a => a.Id == s.Blueprint.Objective.DropAnchorId);
        s.Stand(fallback.Foot.X / P);
        s.SetLife(1);
        s.Force(s.Add(EnemyKind.Gunner, 500));
        s.Step(default);
        Check(s.Frame.Phase == RunPhase.Lost && s.Seals == 0 && Count(s, Round2Events.ObjectiveDone) == 0 &&
            Count(s, SimEventKind.ProfileAward) == 0 && s.Frame.World.ThreatCount == 0, "fatal pickup before completion");
        Console.WriteLine("PASS V3 courier pit -> reachable key -> pickup once, lethal pickup no seal");
    }

    static void DirectorCases()
    {
        var s = Arena(1, false);
        Steps(s, 59);
        var w = s.Frame.World;
        Check(w.SpawnCount == 0 && s.Frame.RemainingEnemies == 0, "first safe start");
        s.Step(default);
        var first = w.Spawns[0];
        Check(w.SpawnCount == 1 && first.EnemyId == 1 && first.DueTick - first.WarningTick == 45, "full marker");
        s.Stand(first.Foot.X / P, -4, 0, 99);
        Steps(s, 45);
        var moved = w.Spawns[0];
        Check(w.SpawnCount == 1 && moved.ReservationId != first.ReservationId &&
            moved.SlotId != first.SlotId && moved.DueTick == 150 && s.Frame.RemainingEnemies == 0, "rebook full warning");
        Steps(s, 45);
        Check(s.Frame.RemainingEnemies == 1 && s.Frame.Actors[1].X == 96, "redeem far seat");
        Steps(s, 29);
        Check(!w.Threats.Take(w.ThreatCount).Any(t => t.Source.Kind == EntityKind.Actor), "30 tick recovery");
        s = Arena(1, false);
        Steps(s, 59);
        s.Stand(390, -4, 0, 11);
        s.Step(new TickInput { X = 1, JumpPressed = true, JumpHeld = true });
        Check(s.Frame.World.SpawnCount == 1 && s.Frame.World.Spawns[0].Foot.X == 96 * P,
            "don't reserve into a landing");
        s = Arena(1, false);
        Steps(s, 59);
        s.Add(EnemyKind.Gunner, 548, floor: 99);
        s.Step(default);
        Check(s.Frame.World.SpawnCount == 0 && s.Budget == 3, "blocked slots retain points");
        s = Arena(9, false);
        s.Step(default);
        Check(s.Frame.World.Threats[0].Shape == ShapeKind.FallingColumn, "fall lesson");
        Steps(s, 148);
        Check(s.Frame.World.SpawnCount == 0, "fall before infantry");
        s.Step(default);
        Check(s.Frame.World.SpawnCount == 1, "room 9 start");
        s = Arena(4, false);
        for (int i = 0; i < 3; i++) s.Add(EnemyKind.Axe, 200 + i * 12);
        s.Ready(500);
        Steps(s, 260);
        Check(s.Frame.World.Objective.Critical.Kind == EntityKind.Actor && s.Frame.RemainingEnemies == 3 &&
            s.Frame.Kills == 0, "recover stolen critical seat, no free kill");
        s = Arena(2, false);
        Steps(s, 60);
        s.Stand(190);
        s.Force(s.Add(EnemyKind.Gunner, 240));
        s.Step(default);
        int rest = s.Rest;
        Check(rest == s.Frame.Tick + 75 && s.Frame.World.SpawnCount == 0, "heavy hit breath");
        Steps(s, 74);
        Check(s.Frame.World.SpawnCount == 0, "no pressure during rest");
        Console.WriteLine("PASS V3 director safe start, t=60->105->150 relocation, critical seat recovery, breath");
    }
}
#endif
