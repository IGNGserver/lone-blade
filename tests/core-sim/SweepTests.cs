using System;
using Westward.Contracts;
using Westward.Sim;

static partial class CoreSimTests
{
    // Whole-room budgets in the design. No Content or runtime assemblies.
    static readonly int[][] Rosters = {
        new[] { 1,2,1,2 }, new[] { 1,2,1,2,1,2 }, new[] { 1,2,2,1,2,1,2 },
        new[] { 1,2,1,2,1,2,2,1,2 }, new[] { 3,1,2,1,2,3,1,2 },
        new[] { 1,2,3,2,1,2,3,1,2 }, new[] { 1,2,3,2,1,1,2,3,1,2 },
        new[] { 1,2,3,2,1,2,1,2,1,2,3,3 }, new[] { 2,1,3,1,2,3,1,2,3,1,2 },
        new[] { 1,2,3,1,2,3,1,2,3,1,2,1,2 },
        new[] { 3,1,2,3,1,2,2,1,3,1,2,3,1,2,2 }, new[] { 4 }
    };

    static Placement[] Scenery(int room, int seed)
    {
        int y = 295 + seed / 12 % 3 * 11;
        var wood = new Placement(11, PropKind.Wood, 160, y);
        var fire = new Placement(12, PropKind.Brazier, 280, 306);
        var keg = new Placement(13, PropKind.Barrel, 280, 306);
        return room switch {
            2 => new[] { wood },
            3 or 11 => new[] { fire },
            4 => new[] { wood, fire },
            6 or 10 => new[] { wood, keg },
            7 => new[] { fire, new Placement(14, PropKind.Brazier, 400, 306) },
            8 => new[] { keg, new Placement(15, PropKind.Barrel, 330, 295) },
            _ => Array.Empty<Placement>()
        };
    }

    static TickInput Pilot(CombatSim sim)
    {
        var f = sim.Frame;
        var p = Player(sim);
        if (f.Phase == RunPhase.ExitReady)
        {
            float dy = -1;
            for (int i = 0; i < f.PropCount; i++)
                if (f.Props[i].Kind == PropKind.Wood && f.Props[i].Y < 306) dy = 1;
            return new TickInput { UsePressed = f.Exit.CanUse, X = Math.Sign(f.Exit.X - p.X), Y = dy };
        }
        var input = new TickInput { FireHeld = f.ActorCount > 1 };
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
                input.RollPressed = true;
            }
        }
        return input;
    }

    static void Same(CombatSim reference, CombatSim other)
    {
        var a = reference.Frame;
        var b = other.Frame;
        Check(a.Tick == b.Tick && a.Phase == b.Phase && a.Paused == b.Paused && a.Room == b.Room &&
            a.Kills == b.Kills && a.RemainingEnemies == b.RemainingEnemies && a.BossHp == b.BossHp &&
            a.BossMaxHp == b.BossMaxHp && a.Exit.Id == b.Exit.Id && a.Exit.State == b.Exit.State &&
            a.Exit.CanUse == b.Exit.CanUse && a.Exit.X == b.Exit.X && a.Exit.Y == b.Exit.Y &&
            a.ActorCount == b.ActorCount && a.AttackCount == b.AttackCount && a.PropCount == b.PropCount, "frame mismatch");
        // Compare every contract field, excluding spare capacity and CLR alignment padding.
        for (int i = 0; i < a.ActorCount; i++)
        {
            var x = a.Actors[i];
            var y = b.Actors[i];
            Check(x.Id == y.Id && x.Kind == y.Kind && x.Pose == y.Pose && x.Facing == y.Facing &&
                x.X == y.X && x.Y == y.Y && x.Hp == y.Hp && x.MaxHp == y.MaxHp &&
                x.PoseAgeTicks == y.PoseAgeTicks && x.Flags == y.Flags, "actor mismatch");
        }
        for (int i = 0; i < a.AttackCount; i++)
        {
            var x = a.Attacks[i];
            var y = b.Attacks[i];
            Check(x.Id == y.Id && x.Kind == y.Kind && x.OwnerId == y.OwnerId &&
                x.LockTicks == y.LockTicks && x.TicksToResolve == y.TicksToResolve &&
                x.Stage == y.Stage && x.Flags == y.Flags && x.Bounds.X0 == y.Bounds.X0 &&
                x.Bounds.X1 == y.Bounds.X1 && x.Bounds.Y0 == y.Bounds.Y0 &&
                x.Bounds.Y1 == y.Bounds.Y1, "attack mismatch");
        }
        for (int i = 0; i < a.PropCount; i++)
        {
            var x = a.Props[i];
            var y = b.Props[i];
            Check(x.Id == y.Id && x.Kind == y.Kind && x.State == y.State && x.X == y.X && x.Y == y.Y &&
                x.Durability == y.Durability && x.TicksRemaining == y.TicksRemaining, "prop mismatch");
        }
        Check(reference.Ammo == other.Ammo && reference.RollTicks == other.RollTicks &&
            reference.CooldownTicks == other.CooldownTicks && reference.ReloadTicks == other.ReloadTicks &&
            reference.CounterTicks == other.CounterTicks && reference.Counters == other.Counters &&
            reference.Seals == other.Seals && reference.Cause == other.Cause, "timer or result mismatch");
        Check(reference.Markers.Count == other.Markers.Count, "marker count");
        for (int i = 0; i < reference.Markers.Count; ++i)
        {
            var m = reference.Markers[i];
            var n = other.Markers[i];
            Check(m.EnemyId == n.EnemyId && m.At == n.At && m.X == n.X && m.Y == n.Y, "marker mismatch");
        }
        Check(reference.Events.Count == other.Events.Count, "event count");
        for (int i = 0; i < reference.Events.Count; ++i)
        {
            var e = reference.Events[i];
            var f = other.Events[i];
            Check(e.Tick == f.Tick && e.Seq == f.Seq && e.Kind == f.Kind && e.Flags == f.Flags &&
                e.A == f.A && e.B == f.B && e.C == f.C && e.Value == f.Value, "event mismatch");
        }
    }

    static int ClearAtAllRates(int room, int seed, int tier)
    {
        var rules = new CompiledRules(Scenario(room, Rosters[room - 1]));
        CombatSim Start() => new CombatSim(rules, seed, _ => Scenery(room, seed), tier);
        var slow = Start();
        var normal = Start();
        var fast = Start();
        int seq = 0, clears = 0, wins = 0;
        void Compare()
        {
            Same(slow, normal);
            Same(slow, fast);
            for (int i = 0; i < slow.Events.Count; ++i)
            {
                var e = slow.Events[i];
                Check(e.Seq == ++seq && e.Tick == slow.Frame.Tick, "event order");
                if (e.Kind == SimEventKind.RoomCleared) clears++;
                if (e.Kind == SimEventKind.RunWon) wins++;
            }
            slow.ClearEvents();
            normal.ClearEvents();
            fast.ClearEvents();
        }

        TickInput input = default;
        Func<int, TickInput> replay = _ => input;
        // Advance the other two schedules at every 30 Hz substep. Compare
        // before requesting the next input, including the first and last tick.
        Func<int, TickInput> drive = t => {
            Compare();
            input = Pilot(slow);
            Check(normal.Advance(1d / 60, replay) == 1 && fast.Advance(1d / 120, replay) == 0 &&
                fast.Advance(1d / 120, replay) == 1, "substep count");
            return input;
        };
        try
        {
            for (int frame = 0; frame < 6000 && slow.Frame.Phase != RunPhase.Won; frame++)
                Check(slow.Advance(1d / 30, drive) > 0, "stalled or lost");
            Compare();
            Check(slow.Frame.Phase == RunPhase.Won && clears == 1 && wins == 1 &&
                slow.Frame.Kills == Rosters[room - 1].Length && slow.Frame.RemainingEnemies == 0 &&
                slow.Markers.Count == 0 && slow.Frame.AttackCount == 0, "timeout or incomplete exit");
            return slow.Frame.Tick;
        }
        catch (Exception ex)
        {
            throw new Exception($"seed={seed} room={room} tier={tier} tick={slow.Frame.Tick} " +
                $"phase={slow.Frame.Phase} hp={Player(slow).Hp} pos={Player(slow).X},{Player(slow).Y}", ex);
        }
    }

    static void RoomSweep()
    {
        int ticks = 0, longest = 0;
        for (int i = 0; i < 1000; i++)
        {
            int n = ClearAtAllRates(1 + i % 12, Seed + i, i / 12 % 3);
            ticks += n;
            longest = Math.Max(longest, n);
        }
        Console.WriteLine($"1000/1000 cleared, seeds {Seed}..{Seed + 999}, 30/60/120 Hz identical, " +
            $"{ticks} ticks per rate, max={longest}");
    }
}
