using System;
using System.Linq;
using Westward.Contracts;
using Westward.Sim;

static partial class CoreSimTests
{
    static GameRules Scenario(int room, params int[] roster)
    {
        var r = Rules();
        r.Rooms.Rooms = new[] { new RoomDef {
            Id = room, District = (room - 1) / 4 + 1, Packets = roster, ChunkIds = Array.Empty<int>(),
            HazardIds = room >= 9 && room <= 11 ? new[] { 1 } : Array.Empty<int>()
        } };
        var shield = new EnemyDef {
            Id = 3, Kind = EnemyKind.Shield, Hp = 60, Speed = 42, PreferRange = 76, BlockedWoodTicks = 30,
            Attacks = new[] { new AttackDef { Id = 3, Shape = ShapeKind.ShieldBash, A = 88,
                LockTicks = 54, RecoveryTicks = 84, Damage = 18 } }
        };
        var boss = new EnemyDef {
            Id = 4, Kind = EnemyKind.Boss, Hp = 1650, Speed = 64, PreferRange = 180,
            Attacks = new[] {
                new AttackDef { Id = 11, Shape = ShapeKind.GunLine, A = 8,
                    LockTicks = 66, RecoveryTicks = 72, Damage = 18 },
                new AttackDef { Id = 12, Shape = ShapeKind.FallingColumn, A = 62,
                    LockTicks = 84, RecoveryTicks = 60, Damage = 20 },
                new AttackDef { Id = 13, Shape = ShapeKind.Bayonet, A = 150,
                    LockTicks = 54, RecoveryTicks = 84, Damage = 22 },
                new AttackDef { Id = 14, Shape = ShapeKind.GunLine, A = 8,
                    LockTicks = 54, Damage = 15 },
                new AttackDef { Id = 15, Shape = ShapeKind.GunLine, A = 8,
                    LockTicks = 48, RecoveryTicks = 96, Damage = 15 }
            }
        };
        r.Enemies.Enemies = new[] { r.Enemies.Enemies[0], r.Enemies.Enemies[1], shield, boss };
        r.Enemies.Boss = new BossDef { Id = 4, Hp = boss.Hp, PhaseHp = 825, RestTicks = 60,
            AboveHalf = new[] { 11, 12, 13 }, BelowHalf = new[] { 14, 15, 13, 12, 11 } };
        return r;
    }

    static void ShieldRecovery()
    {
        var r = Scenario(1, 3);
        r.Start = new StatBlock(100, 11, 19, 69, 99, 125, 58, 81);
        var sim = Run(r);
        sim.Step(Fire);
        Check(sim.Frame.Actors[1].Hp == 54, "round front up");
        Until(sim, 292);
        Check(sim.Frame.AttackCount == 0, "pursuit at 42");
        sim.Step(default);
        var a = sim.Frame.Attacks[0];
        float x = sim.Frame.Actors[1].X;
        Check(a.LockTicks == 54 && a.Bounds.X1 == x && a.Bounds.X0 == x - 88, "planted");
        Until(sim, 347);
        Check(Player(sim).Hp == 82 && sim.Frame.Actors[1].X == x - 48 &&
            sim.Frame.Actors[1].Pose == ActorPose.Bash, "bash then advance once");
        Until(sim, 429);
        sim.Step(Fire);
        Check(sim.Frame.Actors[1].Hp == 43 && sim.Frame.Actors[1].Flags == 0, "exposed through T+83");
        sim.Step(default);
        Check(sim.Frame.Actors[1].Flags == 4, "guard at T+84");

        var rear = Run(r);
        Until(rear, 293);
        rear.Step(new TickInput { RollPressed = true, X = 1 });
        Until(rear, 310, Fire);
        Check(Player(rear).X > x && rear.Frame.Actors[1].Hp == 49, "back hit during planted tell");
        Until(rear, 347);
        Check(Player(rear).Hp == 100, "rear safe");

        var wood = Run(r, new Placement(80, PropKind.Wood, 200, 306));
        Until(wood, 191);
        Check(wood.Frame.AttackCount == 0 && wood.Frame.Actors[1].X > 222, "wait for obstruction");
        wood.Step(default);
        Check(wood.Frame.AttackCount == 1 && wood.Frame.Attacks[0].TicksToResolve == 54, "30 blocked ticks");
        Until(wood, 246);
        Check(wood.Frame.Props[0].Durability == 2 && wood.Frame.Actors[1].X > 222 &&
            Player(wood).Hp == 100, "bash blocked by wood");
        var margin = Run(r, new Placement(80, PropKind.Wood, 200, 301));
        Until(margin, 246);
        Check(margin.Frame.Props[0].Durability == 2, "wood blocks feet outside the shot row");
        var blast = Run(r, new Placement(81, PropKind.Barrel, 300, 306));
        blast.Step(PropShot(300));
        Until(blast, 34);
        Check(blast.Frame.Actors[1].Hp == 10 && blast.Frame.Actors[1].Flags == 4, "blast ignores guard");
    }

    static void BossCycle()
    {
        var r = Scenario(12, 4);
        r.Rooms.Rooms[0].HazardIds = new[] { 1 };
        var sim = Run(r);
        Check(sim.Frame.BossHp == 1650 && sim.Frame.BossMaxHp == 1650 && sim.Frame.Actors[1].X == 465,
            "fixed boss opener");
        Until(sim, 30);
        Check(sim.Frame.Attacks[0].Kind == AttackKind.BossGun && sim.Frame.Attacks[0].LockTicks == 66,
            "aim");
        Until(sim, 96);
        Check(Player(sim).Hp == 82, "boss shot");
        Until(sim, 168);
        var fall = sim.Frame.Attacks[0];
        Check(fall.Kind == AttackKind.FallingFire && fall.LockTicks == 84 && fall.OwnerId == 2 &&
            fall.Flags == 6 && fall.Bounds.X0 == -7, "boss fall");
        Until(sim, 252);
        Check(Player(sim).Hp == 62 && sim.CounterTicks == 0, "fall damage");
        Until(sim, 371);
        Check(sim.Frame.AttackCount == 0, "at most 60 closing ticks, no stacked fall");
        sim.Step(default);
        float x = sim.Frame.Actors[1].X;
        var thrust = sim.Frame.Attacks[0];
        Check(thrust.Kind == AttackKind.Bayonet && thrust.LockTicks == 54 &&
            thrust.Bounds.X0 == x - 150 && thrust.Bounds.X1 == x, "full thrust tell");
        Until(sim, 426);
        Check(Player(sim).Hp == 62 && sim.Frame.Actors[1].X == x, "clean whiff");
        Until(sim, 441);
        Check(sim.Frame.Actors[1].X == x - 110 && Player(sim).Hp == 62, "15-tick dash no hitbox");
        Until(sim, 524);
        Check(sim.Frame.AttackCount == 0, "84 recovery");
        sim.Step(default);
        Check(sim.Frame.Attacks[0].Kind == AttackKind.BossGun && sim.Frame.Attacks[0].Id == 4, "repeat");

        r.Enemies.Boss.AboveHalf = new[] { 13, 12 };
        var bait = Run(r);
        Until(bait, 110, new TickInput { X = 1 });
        Until(bait, 227);
        bait.Step(new TickInput { RollPressed = true, X = 1 });
        Until(bait, 243);
        Check(bait.Frame.Attacks[0].Kind == AttackKind.FallingFire &&
            Math.Abs(bait.Frame.Actors[1].X - Player(bait).X) < 62, "fall covers both");
        Until(bait, 327);
        Check(bait.Frame.BossHp == 1625, "bait boss into own fall");
        r.Enemies.Boss.AboveHalf = new[] { 13 };
        var near = Run(r);
        Until(near, 143, new TickInput { X = 1 });
        Until(near, 159);
        Check(Player(near).Hp == 78 && Count(near, SimEventKind.Damage) == 1, "one bayonet hit");
    }

    static void RageAndVolley()
    {
        var r = Scenario(12, 4);
        r.Enemies.Boss.Hp = 826;
        r.Start = new StatBlock(100, 1, 19, 69, 99, 125, 58, 81);
        var sim = Run(r);
        Until(sim, 30);
        sim.Step(Fire);
        Until(sim, 95);
        Check(sim.Frame.BossHp == 825 && Count(sim, SimEventKind.BossPhase) == 0, "committed at 825");
        sim.Step(default);
        Check(Player(sim).Hp == 82 && sim.Frame.Actors[1].Flags == 8 &&
            sim.Events.Single(e => e.Kind == SimEventKind.BossPhase).Tick == 96, "phase after shot");
        sim.Step(Fire);
        Until(sim, 155);
        Check(sim.Frame.AttackCount == 0 && sim.Frame.BossHp == 824, "vulnerable rest");
        sim.Step(default);
        var first = sim.Frame.Attacks[0];
        Check(first.LockTicks == 54 && first.Bounds.Y0 == 298, "first volley");
        Until(sim, 201);
        Until(sim, 210, new TickInput { Y = 1 });
        var second = sim.Frame.Attacks.Take(sim.Frame.AttackCount).Single(a => a.Stage == 0);
        Check(second.Id != first.Id && second.LockTicks == 48 && second.Bounds.Y0 == Player(sim).Y - 8 &&
            sim.CounterTicks == 48, "new aim after first");
        sim.Step(Fire);
        Until(sim, 249);
        Until(sim, 258, new TickInput { Y = -1 });
        sim.Step(Fire);
        var hits = sim.Events.Where(e => e.Kind == SimEventKind.CounterHit).ToArray();
        Check(hits.Length == 2 && hits[0].C == first.Id && hits[1].C == second.Id, "independent counters");
        Until(sim, 353);
        Check(sim.Frame.AttackCount == 0 && Count(sim, SimEventKind.BossPhase) == 1, "96 recovery");
        Until(sim, 414);
        Check(sim.Frame.Attacks[0].Kind == AttackKind.Bayonet, "rage sequence");
        Until(sim, 567);
        Check(sim.Frame.Attacks[0].Kind == AttackKind.FallingFire, "rage fall");
        Until(sim, 711);
        Check(sim.Frame.Attacks[0].Kind == AttackKind.BossGun &&
            sim.Frame.Attacks[0].LockTicks == 66, "rage single");
    }

    static void BossClock()
    {
        foreach (int t in new[] { 4799, 4800, 4801 })
        {
            var r = Scenario(12, 4);
            r.Start = new StatBlock(5000, 1650, 19, 69, 99, 125, 58, 81);
            var sim = Run(r);
            Until(sim, t - 1);
            sim.Step(new TickInput { Interrupt = true, FireHeld = true });
            Check(sim.Advance(5, _ => Fire) == 0 && sim.Frame.BossHp == 1650, "stop clock");
            sim.Step(new TickInput { PausePressed = true });
            sim.Step(Fire);
            Check(sim.Frame.Phase == RunPhase.ExitReady && sim.Frame.BossHp == 0 &&
                sim.Events.Single(e => e.Kind == SimEventKind.RoomCleared).Value == t &&
                sim.Frame.AttackCount == 0 && sim.Seals == 0, "no timeout at " + t);
            sim.Step(new TickInput { UsePressed = true });
            Check(sim.Frame.Phase == RunPhase.ExitReady, "gate proximity");
            while (!sim.Frame.Exit.CanUse && sim.Frame.Tick < t + 300) sim.Step(new TickInput { X = 1 });
            sim.Step(new TickInput { UsePressed = true, RollPressed = true, FireHeld = true });
            Check(sim.Frame.Exit.X == 516 && sim.Frame.Phase == RunPhase.Won && sim.Seals == 3 &&
                sim.Events.Single(e => e.Kind == SimEventKind.ProfileAward).C == 4, "escape");
        }
    }
}
