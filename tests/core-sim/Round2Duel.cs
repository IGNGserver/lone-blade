#if M4M5_INTEGRATION
using System;
using System.Linq;
using Westward.Contracts;
using Westward.Sim;

static partial class Round2Checks
{
    static void Pursuit()
    {
        var s = Arena(8);
        var ground = s.Blueprint.Anchors.Single(a => a.Id == 10);
        var high = s.Blueprint.Anchors.Single(a => a.Id == 20);
        s.Stand(high.Foot.X / P, -4, 40, high.SurfaceId);
        var axe = s.Add(EnemyKind.Axe, ground.Foot.X / P);
        var guard = s.Add(EnemyKind.Shield, ground.Foot.X / P);
        bool crossed = false;
        for (int i = 0; i < 260; i++)
        {
            s.Step(default);
            Check(guard.Foot.Y == 0, "shield cannot jump");
            crossed |= axe.Body.SupportId == high.SurfaceId;
        }
        Check(crossed, $"axe never reached eave x={axe.Foot.X / P} " + Where(s));

        s = Arena(12);
        s.Stand(178, 8, 32, 12);
        var boss = s.Add(EnemyKind.Boss, 410, 8, 0, 11, true);
        var w = s.Frame.World;
        s.SuppressDamage();
        bool carried = false, slope = false;
        int[] moves = { 4, 5, 6 };
        int locks = 0;
        for (int n = 0; n < 1200; n++)
        {
            s.Step(default);
            carried |= boss.Body.SupportId == 15 && boss.Foot.Y == 32 * P;
            for (int i = 0; i < w.ThreatCount; i++)
            {
                var t = w.Threats[i];
                if (t.LockTick != s.Frame.Tick) continue;
                Check(t.Source.Id == boss.Id && t.AttackId == moves[locks % 3], "phase 1 cycle");
                int duration = t.AttackId == 4 ? 66 : t.AttackId == 5 ? 84 : 54;
                Check(t.StartTick - t.LockTick == duration, "phase 1 full windup");
                slope |= t.Shape == ShapeKind.GunLine && t.Path.End.Y != t.Path.Start.Y;
                locks++;
            }
            if (carried && locks >= 3) break;
        }
        Check(carried && slope && locks >= 3 && w.SpawnCount == 0 && s.Frame.Kills == 0,
            $"lift={carried} slope={slope} locks={locks} boss=({boss.Foot.X/P},{boss.Foot.Z/P},{boss.Foot.Y/P})");
        Console.WriteLine("PASS V3 M2 eave pursuit, no shield jump, sloped gun, boss aboard lift Y=32, 66/84/54");
    }

    static void Duel()
    {
        var s = Arena(12);
        s.Stand(178, 8, 32, 12);
        var boss = s.Add(EnemyKind.Boss, 240, 8, 0, 10, true);
        s.Force(boss, 1, 6, 22);
        boss.Hp = 825;
        s.Step(default);
        Check(s.Hero.Hp == 100 && Count(s, SimEventKind.BossPhase) == 0, "roof over thrust");
        Steps(s, 14);
        Check(Count(s, SimEventKind.BossPhase) == 0, "finish dash before phase");
        s.Step(default);
        Check(Count(s, SimEventKind.BossPhase) == 1 && s.Rest == 76 && boss.Hp == 825 &&
            boss.Foot.X == 130 * P, "15 movement ticks, once at 825");
        Steps(s, 59);
        Check(s.Frame.World.ThreatCount == 0, "full phase rest");
        s.Step(default);
        var w = s.Frame.World;
        var first = w.Threats[0];
        Check(w.ThreatCount == 1 && first.AttackId == 7 && first.StartTick == s.Frame.Tick + 54, "first volley");
        Steps(s, 51);
        Steps(s, 3, Back);
        var second = w.Threats.Take(w.ThreatCount).Single(t => t.AttackId == 8);
        Check(second.LockTick == first.StartTick && second.StartTick == second.LockTick + 48 &&
            second.ActivationId != first.ActivationId && first.Bounds.Z0 != second.Bounds.Z0, "volley fresh sample");
        Steps(s, 48);
        Check(Count(s, SimEventKind.BossPhase) == 1 && s.Frame.RemainingEnemies == 1, "one phase");
        s = Arena(12);
        s.Stand(212);
        boss = s.Add(EnemyKind.Boss, 250, critical: true);
        boss.Hp = 825;
        Steps(s, 61);
        Check(s.Frame.World.Threats[0].AttackId == 7, "phase two first shot");
        Steps(s, 54);
        Check(s.Frame.World.Threats.Take(s.Frame.World.ThreatCount).Any(t => t.AttackId == 8),
            "second volley committed after damage");
        boss.Hp = 1;
        s.Step(Shoot);
        Check(s.Frame.Phase == RunPhase.ExitReady && s.Frame.World.ThreatCount == 0 &&
            s.Frame.World.SpawnCount == 0 && s.Seals == 0, "death cancels second volley before award");
        int hp = s.Hero.Hp;
        Steps(s, 150);
        Check(s.Hero.Hp == hp && Count(s, Round2Events.ObjectiveDone) == 1, "safe after duel");
        s = Arena(12);
        s.Stand(212);
        boss = s.Add(EnemyKind.Boss, 250, critical: true);
        s.Force(boss, 1, 5, 20);
        boss.Hp = 840;
        s.Step(default);
        Check(boss.Hp == 815 && s.Hero.Hp == 80 && Count(s, SimEventKind.BossPhase) == 1,
            "bait fire takes 25, keep overshoot");
        s = Arena(12);
        s.Stand(212);
        boss = s.Add(EnemyKind.Boss, 250, critical: true);
        s.SetLife(1);
        boss.Hp = 25;
        s.Force(boss, 1, 5, 20);
        s.Step(default);
        Check(s.Frame.Phase == RunPhase.Lost && boss.Hp == 0 && s.Frame.World.ThreatCount == 0 &&
            Count(s, Round2Events.ObjectiveDone) == 0 && s.Seals == 0, "mutual kill");
        // Inject a conflicting prior lock into the duel. The first line
        // must stay fixed and the second shot must restart with all 48 ticks.
        s = Arena(12);
        s.Stand(212);
        boss = s.Add(EnemyKind.Boss, 250, critical: true);
        boss.Hp = 825;
        Steps(s, 61);
        s.SuppressDamage();
        s.Force(s.Add(EnemyKind.Gunner, 270), 102);
        Steps(s, 54);
        Check(s.LastRefusal == BookingRefusal.Spacing && boss.Booking == 0, "defer second shot");
        Steps(s, 24);
        second = s.Frame.World.Threats.Take(s.Frame.World.ThreatCount).Single(t => t.AttackId == 8);
        Check(second.LockTick == 139 && second.StartTick == 187, "fresh windup after conflict");
        Console.WriteLine("PASS V3 thrust +15, phase at 825, rest 60, distinct 54+48, bait -25, mutual loss");
    }

    static void Projectiles()
    {
        var s = Arena(5);
        s.Stand(360);
        var enemy = s.Add(EnemyKind.Thrower, 500);
        enemy.Hp = 1;
        s.Force(enemy, 1, 0, 14);
        s.Step(default);
        s.Step(Shoot);
        Check(s.Frame.RemainingEnemies == 0 && s.Frame.World.ProjectileCount == 1, "released lob persists");
        Steps(s, 36);
        Check(s.Hero.Hp == 86 && s.Frame.World.ProjectileCount == 0 && Count(s, SimEventKind.Damage) == 1,
            "ballistic trajectory once");
        s = Gun(1);
        s.Frame.Actors[1].Hp = 1; // Borrowed presentation cannot be authoritative.
        s.Step(Shoot);
        Check(s.Frame.Actors[1].Hp == 19 && s.Hero.Hp == 85, "snapshot isolation");
        s = Arena(5);
        s.Stand(360);
        enemy = s.Add(EnemyKind.Gunner, 500);
        enemy.Hp = 1;
        s.Force(enemy);
        s.Step(Shoot);
        Check(s.Hero.Hp == 100 && s.Frame.RemainingEnemies == 0 && s.Frame.World.ThreatCount == 0,
            "unreleased gun cancelled");

        foreach (bool jump in new[] { false, true })
        {
            s = Arena(1);
            s.Stand(441, 8, 0, 11);
            Steps(s, 87);
            if (jump) s.Step(Jump);
            else s.Step(default);
            Steps(s, 25, new TickInput { JumpHeld = jump });
            Check(s.Hero.Hp == (jump ? 100 : 90) && s.CounterTicks == 0, "Y clears rolling log");
        }
        s = Arena(1);
        s.Stand(441, 8, 0, 11);
        s.SetLife(1);
        for (int i = 0; i < 113 && s.Frame.Phase == RunPhase.Combat; i++) s.Step(default);
        Check(s.Cause == AttackKind.RollingLog, "lethal rolling log must not report bayonet");
        Console.WriteLine("PASS V3 released lob, cancelled gun, real M3 log: grounded -10 / jump safe, no gold");
    }
}
#endif
