#if M4M5_INTEGRATION
using System;
using System.Linq;
using Westward.Contracts;
using Westward.Sim;

static partial class Round2Checks
{
    static CombatSim Arena(int room = 10, bool quiet = true)
    {
        var s = New();
        s.Arena(room, quiet);
        return s;
    }

    static void Steps(CombatSim s, int n, TickInput input = default)
    {
        for (int i = 0; i < n; i++)
        {
            int t = s.Frame.Tick;
            s.Step(input);
            if (s.Frame.Tick != t + 1) throw new Exception("Unexpected freeze " + Where(s));
        }
    }

    static readonly TickInput Shoot = new TickInput { FireHeld = true };
    static readonly TickInput Jump = new TickInput { JumpPressed = true, JumpHeld = true };
    static readonly TickInput Slide = new TickInput { SlidePressed = true };
    static readonly TickInput Back = new TickInput { Y = -1 };
    static int Count(CombatSim s, SimEventKind kind) => s.Events.Count(e => e.Kind == kind);

    static void Actions()
    {
        var s = Arena();
        s.Step(new TickInput { JumpPressed = true, JumpHeld = true, SlidePressed = true, FireHeld = true });
        Check(s.Hero.Foot.Y > 0 && s.CooldownTicks == 0 && s.Ammo == 4, "jump + shoot beats slide");
        Steps(s, 37, new TickInput { JumpHeld = true });
        Check(Count(s, Round2Events.Landed) == 1, "one landing");
        s.Step(Slide);
        int cd = s.CooldownTicks;
        Steps(s, 9);
        s.Step(Shoot);
        s.Step(Jump);
        Check(s.Hero.Foot.Y > 0 && s.Ammo == 3 && s.CooldownTicks == cd - 11 && !s.Frame.World.Bodies[0].Sliding,
            "cancel flushes one buffered shot and preserves cooldown");
        Steps(s, 36);
        Check(Count(s, SimEventKind.Shot) == 2, "no duplicate fire");

        s = Arena(1);
        s.Stand(164);
        s.Step(new TickInput { UsePressed = true, UseHeld = true });
        Steps(s, 14, new TickInput { X = 1, UseHeld = true });
        s.Step(new TickInput { UseReleased = true });
        Check(s.Frame.World.Objective.Done == 0 && s.ReloadTicks == 0, "obsolete interaction");
        s.Stand(164);
        s.Step(new TickInput { UsePressed = true, UseReleased = true, FireHeld = true });
        Check(s.Frame.World.Objective.Done == 0 && s.Ammo == 4, "manual shot cancels release");
        s.Step(Tap);
        Check(s.Frame.World.Objective.Done == 1, "light by tap");
        s.Step(new TickInput { UsePressed = true, UseHeld = true });
        Check(Count(s, Round2Events.ObjectiveAdvanced) == 1, "idempotent lamp");
        s.Step(new TickInput { Interrupt = true });
        int t = s.Frame.Tick;
        s.Step(Tap);
        Check(s.Frame.Paused && s.Frame.Tick == t, "pause freezes mechanisms and interaction");
        s.Step(new TickInput { PausePressed = true });
        s.Step(new TickInput { UseReleased = true });
        Check(!s.Frame.Paused && s.ReloadTicks == 0, "interrupt clears pending reload");
        Console.WriteLine("PASS V3 actions, release identity, jump/slide/fire, interrupt");
    }

    static void AimCases()
    {
        var s = Arena();
        s.Stand(150, 0);
        var close = s.Add(EnemyKind.Gunner, 220, 11);
        var far = s.Add(EnemyKind.Gunner, 290, 1);
        var w = s.Frame.World;
        s.Step(Shoot);
        Check(w.Aim.Mode == AimMode.SameLane && w.Aim.Target.Id == far.Id && far.Hp == 19 && close.Hp == 30 &&
            w.Aim.Aligned && Count(s, Round2Events.PrecisionHit) == 1, "same lane > adjacent, +1");
        s.Refill();
        s.Step(Point(w.Bodies[1]));
        Check(w.Aim.Target.Id == close.Id && !w.Aim.Aligned && close.Hp == 20, "pointer crosses depth");
        s.Step(new TickInput { AimX = -1, X = 1 });
        Check(w.Aim.Mode == AimMode.Forward && w.Aim.Target.Id == 0, "no reverse snap");
        s.Step(new TickInput { AimX = 1, X = -1 });
        Check(w.Aim.Target.Id == far.Id && s.Frame.Actors[0].Facing == 1, "backpedal");
        s.Refill();
        s.Step(new TickInput { Point = true, AimX = 20, AimY = 15, FireHeld = true });
        Check(s.Ammo == 4 && w.Aim.Target.Id == 0, "miss spends ammo");
        s = Arena();
        s.Stand(200, 0);
        var lower = s.Add(EnemyKind.Axe, 275, -3);
        s.Add(EnemyKind.Axe, 275, 3);
        s.SwitchOrder();
        s.Step(default);
        Check(s.Frame.World.Aim.Target.Id == lower.Id, "insertion independent");
        s = Arena(2);
        s.Stand(221);
        var covered = s.Add(EnemyKind.Axe, 388);
        s.Step(Shoot);
        Check(s.Frame.World.Aim.BlockedBy.Kind == EntityKind.Surface && s.Frame.World.Aim.Target.Id == 0 &&
            covered.Hp == 40, "cover prevents snap");
        var visible = s.Add(EnemyKind.Axe, 261, 2);
        s.Refill();
        s.Step(Shoot);
        Check(s.Frame.World.Aim.Target.Id == visible.Id && visible.Hp == 30, "visible adjacent > blocked");
        s = Arena(6);
        s.Stand(184);
        s.Step(Shoot);
        Check(s.Frame.World.Aim.Target.Id == 0, "assist must not ignite barrels");
        s = Arena();
        s.Stand(180, 0);
        var guard = s.Add(EnemyKind.Shield, 240, 0);
        s.Step(Shoot);
        Check(guard.Hp == 54, "shield after precision");
        s.Stand(290, 0);
        s.Refill();
        s.Step(new TickInput { AimX = -1, FireHeld = true });
        Check(guard.Hp == 43, "shield cannot flip every tick");
        Console.WriteLine("PASS V3 aim priority, occlusion, pointer, stable IDs, precision, shield");
    }

    static CombatSim Gun(int delay = 16)
    {
        var s = Arena(5);
        s.Stand(360);
        var attacker = s.Add(EnemyKind.Gunner, 500);
        s.Force(attacker, delay);
        return s;
    }

    static void Counters()
    {
        var s = Gun();
        Steps(s, 16);
        Check(s.Hero.Hp == 85 && s.CounterTicks == 0 && Count(s, SimEventKind.Damage) == 1, "inside line");
        s = Gun();
        s.Armor();
        Steps(s, 16);
        Check(s.Hero.Hp == 98 && Count(s, Round2Events.DefenseSpent) == 2 && s.Frame.World.Defenses == 0,
            "armor consumed once");
        s = Gun();
        Steps(s, 5);
        Steps(s, 11, Back);
        Check(s.Hero.Hp == 100 && s.CounterTicks == 48 && Count(s, SimEventKind.PerfectDodge) == 1, "Z exit");
        s.EmptyGun();
        s.Step(Shoot);
        Check(s.Ammo == 0 && s.Counters == 1 && s.CounterTicks == 0 && s.Frame.Actors[1].Hp == 10 &&
            Count(s, Round2Events.PrecisionHit) == 0 && s.ReloadTicks == 89, "gold through empty reload");
        s = Gun();
        Steps(s, 16, Back);
        Check(s.Hero.Hp == 100 && s.CounterTicks == 0, "early exit safe but not gold");
        s = Gun();
        s.Buff();
        s.DelaySlide(80);
        Steps(s, 2);
        Steps(s, 14, Back);
        Check(s.CounterTicks == 66 && s.CooldownTicks == 40, "T-8, bell and boots");
        Steps(s, 65);
        s.Step(new TickInput { FireHeld = true, AimX = -1 });
        Check(s.Ammo == 5 && s.CounterTicks == 0 && Count(s, SimEventKind.CounterHit) == 0, "last tick gold miss");
        s = Gun();
        s.Buff();
        s.DelaySlide(80);
        Steps(s, 8);
        s.Step(Jump);
        Steps(s, 7, new TickInput { JumpHeld = true });
        Check(s.Hero.Hp == 100 && s.CounterTicks == 66 && s.CooldownTicks == 64, "Y departure, no boot refund");
        foreach (int age in new[] { 0, 7, 8, 11, 12 })
        {
            s = Arena(5);
            s.Stand(615, -4, 0, 99);
            s.Force(s.Add(EnemyKind.Axe, 575, -4, 0, 99), 16);
            Steps(s, 15 - age);
            s.Step(new TickInput { SlidePressed = true, X = 1 });
            Steps(s, age);
            Check((s.CounterTicks > 0) == (age < 8) && (s.Hero.Hp == 100) == (age < 12), "slide age " + age);
            s = Gun();
            Steps(s, 15 - age);
            s.Step(Slide);
            Steps(s, age);
            Check((s.CounterTicks > 0) == (age < 8), "slide under high line age " + age);
        }
        s = Gun();
        s.Force(s.Add(EnemyKind.Gunner, 450), 16);
        Steps(s, 5);
        Steps(s, 11, Back);
        Check(Count(s, SimEventKind.PerfectDodge) == 1 && s.Events.Single(e =>
            e.Kind == SimEventKind.PerfectDodge).A == 2, "lowest activation only");
        s = Gun();
        Steps(s, 5);
        Steps(s, 10, Back);
        s.Force(s.Add(EnemyKind.Gunner, 455, -13));
        s.Step(Back);
        Check(s.Hero.Hp == 85 && s.CounterTicks == 0 && Count(s, SimEventKind.PerfectDodge) == 0,
            "other damage cancels batch reward");
        Console.WriteLine("PASS V3 gun (-4, Y=0) hit -15, Z exit/gold, Y jump/gold, T-8, slide ages 0/7/8/11/12");
    }

    static void Fairness()
    {
        var s = Arena(5);
        s.Stand(360);
        s.Step(default);
        var wall = new Threat { Shape = ShapeKind.GunLine, Targets = TargetMask.Player, Facing = 1,
            StartTick = 67, EndTick = 68, MinY = -P, MaxY = 200 * P,
            Bounds = new XZRect { X0 = 25 * P, X1 = 615 * P, Z0 = -13 * P, Z1 = 12 * P } };
        s.DelaySlide(81);
        Check(!s.Probe(wall) && s.LastRefusal == BookingRefusal.NoEscape, "no escape while cooling");
        s.DelaySlide(0);
        Check(s.Probe(wall), "legal grounded slide");
        wall.EndTick += 24;
        Check(!s.Probe(wall) && s.LastRefusal == BookingRefusal.NoEscape, "whole persistent interval");
        wall.MaxY = 12 * P;
        wall.Path.Start = new WorldPoint { X = 360 * P, Y = 6 * P, Z = -4 * P };
        wall.EndTick = 68;
        s.DelaySlide(81);
        Check(s.Probe(wall), "jump clears a low booking");
        wall.StartTick = 11;
        wall.EndTick = 12;
        Check(!s.Probe(wall), "reaction window");
        wall.StartTick = 67;
        wall.EndTick = 68;
        s.Force(s.Add(EnemyKind.Axe, 400), 60);
        Check(!s.Probe(wall) && s.LastRefusal == BookingRefusal.Spacing, "cannot move earlier locks");
        Console.WriteLine("PASS V3 NoEscape X=25..615 Z=-13..12 Y=-1..200 T=67 cooldown=81, slide ready yes, persistent no");
    }
}
#endif
