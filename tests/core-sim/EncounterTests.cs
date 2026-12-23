using System;
using System.Linq;
using Westward.Contracts;
using Westward.Sim;

static partial class CoreSimTests
{
    static void Scheduler()
    {
        foreach (int room in new[] { 2, 3 })
        {
            var r = Rules();
            r.Rooms.Rooms[0].Id = room;
            r.Rooms.Rooms[0].Packets = new[] { 1, 1, 1 };
            r.Enemies.Enemies[0].PreferRange = 600;
            var sim = Run(r);
            Until(sim, 98);
            Check(sim.Frame.AttackCount == 1, "impact gap below 24");
            sim.Step(default);
            Check(sim.Frame.AttackCount == (room == 2 ? 1 : 2), "lock cap");
            Until(sim, 165);
            Check(Player(sim).Hp == 85, "grace after 24 ticks");
        }
        foreach (int gap in new[] { 32, 33 })
        {
            var r = Rules();
            r.Rooms.Rooms[0].Id = 3;
            r.Rooms.Rooms[0].Packets = new[] { 1, 2 };
            foreach (var e in r.Enemies.Enemies) e.PreferRange = 600;
            var second = r.Enemies.Enemies[1].Attacks[0];
            second.Shape = ShapeKind.GunLine;
            second.LockTicks = 66 + gap;
            second.A = 8;
            var sim = Run(r);
            Until(sim, 141 + gap);
            Check(Player(sim).Hp == (gap == 32 ? 85 : 65), $"grace {gap}");
        }
        var unsafeRules = Rules();
        unsafeRules.Enemies.Enemies[0].Attacks[0].LockTicks = 6;
        var unsafeSim = Run(unsafeRules);
        Until(unsafeSim, 90);
        Check(unsafeSim.Frame.AttackCount == 0 && unsafeSim.Frame.Actors[1].X > 315, "reject and reposition");
    }

    static void DoubleDodge()
    {
        var r = Rules();
        r.Rooms.Rooms[0].Id = 3;
        r.Rooms.Rooms[0].Packets = new[] { 1, 1 };
        r.Enemies.Enemies[0].PreferRange = 600;
        var sim = Run(r);
        Until(sim, 132);
        Until(sim, 141, new TickInput { Y = 1 });
        Until(sim, 150, new TickInput { Y = -1 });
        Until(sim, 156);
        Until(sim, 165, new TickInput { Y = 1 });
        Check(Count(sim, SimEventKind.PerfectDodge) == 2 && sim.CounterTicks == 48, "refresh only");
        sim.Step(Fire);
        Until(sim, 185, Fire);
        var hit = sim.Events.Single(e => e.Kind == SimEventKind.CounterHit);
        Check(hit.B == 3 && hit.C == 2 && sim.Ammo == 4, "one charge, latest attacker");
    }

    static void Axe()
    {
        var r = Rules();
        r.Rooms.Rooms[0].Packets = new[] { 2 };
        var sim = Run(r);
        while (sim.Frame.AttackCount == 0 && sim.Frame.Tick < 300) sim.Step(default);
        Check(sim.Frame.AttackCount == 1 && sim.Frame.Actors[1].Hp == 40, "axe pursuit");
        var lockView = sim.Frame.Attacks[0];
        Check(lockView.Kind == AttackKind.AxeWedge && lockView.LockTicks == 39, "axe lock");
        int impact = sim.Frame.Tick + 39;
        Until(sim, impact - 9, new TickInput { Y = -1 });
        Check(sim.Frame.Actors[1].Pose == ActorPose.Peak &&
            sim.Frame.Attacks[0].Bounds.Equals(lockView.Bounds), "fixed axe tell");
        Until(sim, impact);
        Check(Player(sim).Hp == 80 && sim.Frame.Actors[1].Pose == ActorPose.Strike, "axe full depth");
        Until(sim, impact + 59);
        Check(sim.Frame.AttackCount == 0, "axe recovery");
        sim.Step(default);
        Check(sim.Frame.AttackCount == 1 && sim.Frame.Attacks[0].Id != lockView.Id, "new lock");
    }

    static void Shield()
    {
        var r = Rules();
        var shield = r.Enemies.Enemies[0];
        shield.Kind = EnemyKind.Shield;
        shield.Hp = 60;
        shield.Speed = 42;
        shield.PreferRange = 76;
        shield.Attacks[0] = new AttackDef { Shape = ShapeKind.ShieldBash, A = 88, Damage = 18,
            LockTicks = 54, RecoveryTicks = 84 };
        var sim = Run(r);
        sim.Step(Fire);
        Check(sim.Frame.Actors[1].Hp == 55, "front armour");
        while (sim.Frame.AttackCount == 0 && sim.Frame.Tick < 400) sim.Step(default);
        Check(sim.Frame.AttackCount == 1 && sim.Frame.Attacks[0].Kind == AttackKind.ShieldBash, "bash booked");
        int t = sim.Frame.Tick + 54;
        Until(sim, t - 7);
        Until(sim, t, new TickInput { X = -1 });
        Check(sim.CounterTicks == 48, "bash walk dodge");
        sim.Step(Fire);
        Check(sim.Frame.Actors[1].Hp == 35, "counter damage");

        // Keep the shield raised by using a separate gunner as the dodge source.
        var mixed = Rules();
        mixed.Rooms.Rooms[0].Id = 3;
        mixed.Rooms.Rooms[0].Packets = new[] { 1, 2 };
        mixed.Enemies.Enemies[0].PreferRange = 600;
        shield.Id = 2;
        mixed.Enemies.Enemies[1] = shield;
        var both = Run(mixed);
        Until(both, 132);
        Until(both, 141, new TickInput { Y = 1 });
        var target = both.Frame.Actors[2];
        Check((target.Flags & 4) != 0, "shield raised");
        both.Step(new TickInput { Point = true, AimX = target.X, AimY = target.Y - 32, FireHeld = true });
        Check(both.Frame.Actors[2].Hp == 40, "pierce raised shield");
    }

    static TickInput PropShot(int x) => new TickInput { Point = true, AimX = x, AimY = 294, FireHeld = true };

    static void Wood()
    {
        var sim = Run(null, new Placement(11, PropKind.Wood, 160, 306));
        Until(sim, 30);
        Check(sim.Frame.Attacks[0].Bounds.X0 == 176, "clipped warning");
        Until(sim, 96, new TickInput { X = 1 });
        Check(Player(sim).X < 138 && Player(sim).Hp == 100 && sim.CounterTicks == 0
            && sim.Frame.Props[0].Durability == 2, "blocked strike");
        Until(sim, 116, Fire);
        Check(sim.Frame.Props[0].State == PropState.Broken && sim.Frame.Actors[1].Hp == 30, "first blocker");
        sim.Step(new TickInput { X = 1 });
        Check(Player(sim).X > 138, "released collision");
    }

    static void FireAndBarrels()
    {
        var sim = Run(null, new Placement(12, PropKind.Barrel, 90, 306),
            new Placement(13, PropKind.Barrel, 135, 306), new Placement(14, PropKind.Wood, 170, 306));
        sim.Step(PropShot(90));
        Check(sim.Frame.Props[0].TicksRemaining == 33, "fuse");
        Until(sim, 34);
        Check(Player(sim).Hp == 80 && sim.Frame.Props[1].TicksRemaining == 33, "deferred chain");
        Until(sim, 67);
        Check(Count(sim, SimEventKind.PropBurst) == 2 && sim.Frame.Props[2].State == PropState.Broken
            && sim.CounterTicks == 0, "blast breaks wood");

        var same = Run(null, new Placement(12, PropKind.Barrel, 90, 306));
        Until(same, 62);
        same.Step(PropShot(90));
        Until(same, 87);
        Until(same, 96, new TickInput { Y = 1 });
        Check(Player(same).Hp == 80 && same.CounterTicks == 0 &&
            Count(same, SimEventKind.PerfectDodge) == 0, "same-tick damage cancels perfect");
        var slow = Rules();
        slow.Enemies.Enemies[0].Attacks[0].LockTicks = 180;
        var fire = Run(slow, new Placement(15, PropKind.Brazier, 80, 306));
        fire.Step(PropShot(80));
        Until(fire, 30, new TickInput { X = 1 });
        Until(fire, 37);
        Check(Player(fire).Hp == 92 && fire.Frame.Props[0].TicksRemaining == 120, "ignition");
        Until(fire, 97);
        Check(Player(fire).Hp == 84 && fire.CounterTicks == 0, "pulse and grace");
        Until(fire, 157);
        Check(fire.Frame.Props[0].State == PropState.Spent, "burn expiry");
    }

    static void FallingFire()
    {
        var r = Rules();
        r.Rooms.Rooms[0].HazardIds = new[] { 1 };
        var sim = Run(r);
        Until(sim, 359);
        Check(sim.Frame.AttackCount == 0, "no early fall");
        sim.Step(default);
        var fall = sim.Frame.Attacks.Take(sim.Frame.AttackCount).Single(a => a.Kind == AttackKind.FallingFire);
        Check(fall.TicksToResolve == 84 && fall.Bounds.X1 - fall.Bounds.X0 == 124, "fall lock");
        Until(sim, 444);
        Check(Player(sim).Hp == 50 && sim.CounterTicks == 0, "fall impact");
    }

    static void Trade()
    {
        var r = Rules();
        r.Rooms.Rooms[0].Packets = new[] { 1 };
        r.Start = new StatBlock(20, 10, 19, 69, 99, 125, 58, 81);
        var sim = Run(r, new Placement(12, PropKind.Barrel, 280, 306));
        Until(sim, 61, new TickInput { X = 1 });
        sim.Step(PropShot(280));
        Check(sim.Frame.Tick + sim.Frame.Props[0].TicksRemaining == 95, "blast before gun");
        Until(sim, 95, new TickInput { X = 1 });
        Check(sim.Frame.Phase == RunPhase.Lost && sim.Frame.Kills == 1 &&
            Count(sim, SimEventKind.RoomCleared) == 0, "trade loses before clear");
    }
}
