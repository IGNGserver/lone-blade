using System;
using System.Linq;
using Westward.Contracts;
using Westward.Sim;

static partial class CoreSimTests
{
    static void Chain()
    {
        var sim = Run(Scenario(1, 1), new Placement(20, PropKind.Brazier, 80, 306),
            new Placement(21, PropKind.Barrel, 143, 306), new Placement(22, PropKind.Barrel, 196, 306),
            new Placement(23, PropKind.Wood, 245, 306));
        sim.Step(PropShot(80));
        Until(sim, 36);
        Check(sim.Frame.Props[1].State == PropState.Idle, "no early ignition");
        Until(sim, 37);
        Check(sim.Frame.Props[1].TicksRemaining == 33, "burn lights barrel");
        Until(sim, 70);
        Check(sim.Frame.Props[2].TicksRemaining == 33, "blast lights second barrel");
        Until(sim, 103);
        Check(sim.Frame.Props[3].State == PropState.Broken, "chain breaks cover");
        var lit = sim.Events.Where(e => e.Kind == SimEventKind.PropLit).ToArray();
        Check(lit.Length == 3 && lit.Select(e => e.C).Distinct().Count() == 3, "unique activations");
        foreach (var e in lit)
        {
            var burst = sim.Events.Single(b => b.Kind == SimEventKind.PropBurst && b.A == e.A);
            Check(burst.C == e.C && burst.Tick == e.Tick + e.Value && burst.B == 1, "prop linkage");
        }

        var fall = Run(Scenario(9, 3), new Placement(90, PropKind.Barrel, 110, 306),
            new Placement(91, PropKind.Barrel, 150, 306));
        Until(fall, 444);
        Check(fall.Frame.ActorCount == 1 && fall.Frame.Props[0].TicksRemaining == 33 &&
            fall.Frame.Props[1].State == PropState.Idle, "fall before melee");
        Until(fall, 510);
        Check(fall.Frame.ActorCount == 2 && Count(fall, SimEventKind.PropBurst) == 2 &&
            fall.CounterTicks == 0, "reserve released and both fuses complete");

        var gun = Run(Scenario(1, 1), new Placement(30, PropKind.Brazier, 100, 306));
        Until(gun, 96);
        var burn = gun.Frame.Attacks[0];
        Check(burn.Kind == AttackKind.BrazierBurn && burn.Bounds.X0 == 36 && burn.Bounds.X1 == 100 &&
            gun.Events.Single(e => e.Kind == SimEventKind.PropLit).B == 2, "incoming direction");
        Until(gun, 132);
        Check(Player(gun).Hp == 77, "entry after grace");
        Until(gun, 252);
        Check(gun.Frame.Props[0].State == PropState.Spent, "spent once");

        var cancel = Run(Scenario(1, 1), new Placement(40, PropKind.Barrel, 90, 306));
        cancel.Step(Fire);
        Until(cancel, 20, Fire);
        Until(cancel, 38);
        cancel.Step(PropShot(90));
        Until(cancel, 80, Fire);
        Check(cancel.Frame.Phase == RunPhase.ExitReady && Player(cancel).Hp == 100 &&
            Count(cancel, SimEventKind.PropBurst) == 0 && cancel.Frame.AttackCount == 0, "clear cancels fuse");
    }

    static void WaveGates()
    {
        var sim = Run(Scenario(7, 1, 1, 1, 1), new Placement(41, PropKind.Brazier, 150, 306),
            new Placement(42, PropKind.Brazier, 280, 306));
        Check(sim.Frame.PropCount == 1, "second fire withheld");
        Until(sim, 45);
        while (sim.Frame.Kills < 3 && sim.Frame.Tick < 600) sim.Step(Fire);
        Check(sim.Frame.PropCount == 2 && sim.Frame.RemainingEnemies == 1 &&
            sim.Frame.Phase == RunPhase.Combat, "second fire unlocked at wave clear");
        int end = sim.Frame.Tick;
        Until(sim, end + 47);
        Check(sim.Markers.Count == 0, "breath");
        sim.Step(default);
        Check(sim.Markers.Single().At == end + 93, "full marker");
        var fifth = Run(Scenario(5, 3, 1, 1));
        Check(fifth.Markers.Single().EnemyId == 3, "shield opener");
        Until(fifth, 45);
        while (fifth.Frame.Kills == 0 && fifth.Frame.Tick < 650) fifth.Step(Fire);
        Check(fifth.Frame.PropCount == 1 && fifth.Frame.Props[0].Kind == PropKind.Ammo, "ammunition drop");
    }

    static void Campaign()
    {
        var r = Scenario(1, Rosters[0]);
        r.Rooms.Rooms = Rosters.Select((ids, i) => Scenario(i + 1, ids).Rooms.Rooms[0]).ToArray();
        var rewards = new[] { RewardEffect.Damage, RewardEffect.Bell, RewardEffect.Mobility,
            RewardEffect.FireWedge, RewardEffect.Quickbelt, RewardEffect.HeartMirror, RewardEffect.Tempo,
            RewardEffect.Vitality, RewardEffect.TravelBoots, RewardEffect.EchoShot, RewardEffect.SupplyWard,
            RewardEffect.SupplyReload, RewardEffect.SupplyHeal };
        r.Rewards.Cards = rewards.Select(effect => new CardDef { Id = (int)effect, Effect = effect,
            Amount = effect switch { RewardEffect.Damage => 2, RewardEffect.Bell => 18,
                RewardEffect.Mobility => 8, RewardEffect.Vitality => 15, _ => 1 } }).ToArray();
        var sim = new CombatSim(new CompiledRules(r), Seed, room => Scenery(room.Id, Seed),
            draft: room => new[] { (int)rewards[room.Id - 1], 12, 11 });
        for (int i = 0; i < 60000 && sim.Frame.Phase != RunPhase.Won; i++)
        {
            if (sim.Frame.Phase == RunPhase.Draft)
            {
                int at = sim.Frame.Tick, room = sim.Frame.Room;
                sim.Step(new TickInput { Interrupt = true, Pick = 1 });
                sim.Step(new TickInput { PausePressed = true, Pick = 1 });
                Check(sim.Frame.Phase == RunPhase.Draft && sim.Frame.Tick == at, "draft interrupted");
                sim.Step(new TickInput { Pick = 1 });
                Check(sim.Frame.Room == room + 1 && sim.RoomTicks == 0 && sim.CounterTicks == 0 &&
                    sim.ReloadTicks == 0 && sim.CooldownTicks == 0 && sim.Ammo == 5, "fresh room");
            }
            else
            {
                Check(sim.Frame.Phase != RunPhase.Lost, "campaign death");
                sim.Step(Pilot(sim));
            }
        }
        Check(sim.Frame.Phase == RunPhase.Won && sim.Frame.Kills == Rosters.Sum(ids => ids.Length) &&
            sim.Seals == 5 && Count(sim, SimEventKind.RoomCleared) == 12 &&
            Count(sim, SimEventKind.RewardTaken) == 11 && Count(sim, SimEventKind.RunWon) == 1 &&
            sim.Events.Where(e => e.Kind == SimEventKind.ProfileAward).Select(e => e.C)
                .SequenceEqual(new[] { 1, 2, 4 }), "campaign awards");
        Check(sim.Events.Select(e => e.Seq).SequenceEqual(Enumerable.Range(1, sim.Events.Count)),
            "run sequence across transitions");
        Console.WriteLine($"campaign seed={sim.Seed}, ticks={sim.Frame.Tick}, kills={sim.Frame.Kills}, " +
            $"seals={sim.Seals}, counters={sim.Counters}");
    }

    static void Settlement()
    {
        var r = Scenario(12, 4);
        r.Enemies.Boss.AboveHalf = new[] { 12 };
        r.Start = new StatBlock(20, 1650, 19, 69, 99, 125, 58, 81);
        var sim = Run(r);
        Until(sim, 113);
        sim.Step(Fire);
        Check(sim.Frame.Phase == RunPhase.Lost && sim.Frame.Kills == 1 && sim.Seals == 0 &&
            sim.Cause == AttackKind.FallingFire && Count(sim, SimEventKind.RoomCleared) == 0 &&
            Count(sim, SimEventKind.RunLost) == 1, "committed fall survives owner death on trade");
        sim.ClearEvents();
        sim.Step(new TickInput { Interrupt = true });
        sim.Step(new TickInput { UsePressed = true, FireHeld = true });
        Check(!sim.Frame.Paused && sim.Frame.Tick == 114 && sim.Frame.AttackCount == 0 &&
            sim.Events.Count == 0, "loss inert");
        var retry = new CombatSim(new CompiledRules(Rules()), sim.Seed + 1);
        Check(retry.Frame.Tick == 0 && retry.Frame.Kills == 0 && retry.Ammo == 5 &&
            retry.Frame.Room == 1 && retry.Cause == null && retry.Events.Count == 0, "retry pristine");
        retry.Step(Fire);
        Check(retry.Events[0].Seq == 1, "retry sequence");

        var win = Run(Scenario(8, 1));
        Until(win, 45);
        Until(win, 100, Fire);
        Check(win.Seals == 1 && win.Events.Single(e => e.Kind == SimEventKind.ProfileAward).C == 2,
            "district payout");
        Until(win, 350, new TickInput { X = 1 });
        win.Step(new TickInput { PausePressed = true, UsePressed = true });
        Check(win.Frame.Tick == 350 && win.Frame.Paused, "pause before exit");
        win.Step(new TickInput { PausePressed = true });
        win.Step(new TickInput { UsePressed = true });
        for (int i = 0; i < 10; i++) win.Step(new TickInput { UsePressed = true, PausePressed = true });
        Check(win.Frame.Phase == RunPhase.Won && !win.Frame.Paused && win.Frame.Tick == 351 &&
            Count(win, SimEventKind.RunWon) == 1 && win.Seals == 1, "win once");
    }
}
