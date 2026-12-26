#if M4M5_INTEGRATION
using System;
using System.Collections.Generic;
using System.Linq;
using Westward;
using Westward.Content;
using Westward.Contracts;
using Westward.Sim;

static partial class Round2Checks
{
    static CompiledRules rules;

    // Fixture for M0. This deliberately implements no ICampaign wave API.
    sealed class Ledger : IRound2Rewards
    {
        readonly RunRewards rewards;
        public Ledger(uint seed, int weapon)
            : this(new RunRewards(rules, seed, weapon, new[] { 2, 9, 10 }), weapon) { }

        public Ledger(RunRewards rewards, int weapon)
        {
            WeaponId = weapon;
            this.rewards = rewards;
        }
        public int WeaponId { get; }
        public StatBlock Stats => rewards.Stats;
        public int EchoDamage => rewards.EchoDamage;
        public bool InstantReload => rewards.InstantReload;
        public int[] Offer(int room) => rewards.Offer(room);
        public int RelicBonus(int id) => rewards.RelicBonus(id);
        public int ShotDamage(float distance) => rewards.ShotDamage(distance, false);
        public bool TryEnter(int room, int card, ref int hp) => rewards.TryEnter(room, card, ref hp);
    }

    static CombatSim New(int tier = 0, int seed = 20261222, int weapon = 1, IRoomSource planner = null)
    {
        uint run = unchecked((uint)seed);
        var setup = new Round2Setup(planner ?? new Round2Planner(rules, run, tier),
            new Ledger(run, weapon), RouteProof.TryTraverse, CampaignRules.Reinforcements,
            CampaignRules.ThreatCost, CampaignRules.ProgressSupply,
            room => SeedStream.For(run, 0, 0, room, StreamId.Director).Index);
        return new CombatSim(rules, seed, tier: tier, round2: setup);
    }

    static void Campaign(int tier, int weapon)
    {
        var sim = New(tier, 20261222 + tier, weapon);
        var tail = new List<SimEvent>();
        int alive = 0, doors = 0, seq = 0;
        var latch = new InputLatch(WatchReadV3.Version);
        foreach (var input in Pilot(sim))
        {
            bool menu = sim.Frame.Phase == RunPhase.Draft;
            latch.CanExit = sim.Frame.Exit.CanUse;
            latch.Push(new InputFrame {
                X = input.X, Y = input.Y, AimX = input.AimX, AimY = input.AimY,
                Point = input.Point, Fire = input.FireHeld, Use = input.UsePressed, UseHeld = input.UseHeld,
                JumpPressed = input.JumpPressed, JumpHeld = input.JumpHeld, SlidePressed = input.SlidePressed,
                Pick = input.Pick
            }, false);
            Check(latch.TryTick(sim.Frame.Tick + 1, menu, out var step), "M6 budget");
            var f = sim.Step(step);
            if (f.Phase == RunPhase.Draft && !menu) latch.EnterOverlay();
            if (menu && f.Phase == RunPhase.Combat)
            {
                latch.LeaveOverlay();
                latch.Push(default, false);
            }
            Check(f.Phase != RunPhase.Lost, "pilot died " + Where(sim));
            Check(f.World.ThreatCount <= 12 && f.World.ProjectileCount <= 8 &&
                f.World.SpawnCount + f.ActorCount - 1 <= sim.Blueprint.Director.LiveCap, "budget");
            if (f.World.Objective.CompletedThisTick)
            {
                Check(f.Phase == RunPhase.ExitReady, "one completion tick");
                if (f.RemainingEnemies > 0) alive++;
            }
            foreach (var e in sim.Events)
            {
                Check(e.Seq == ++seq && e.RoomInstance > 0, "event order");
                if (e.Kind == SimEventKind.ExitReady) doors++;
                tail.Add(e);
            }
            sim.ClearEvents();
        }
        int Count(SimEventKind kind) => tail.Count(e => e.Kind == kind);
        Check(sim.Frame.Phase == RunPhase.Won && sim.Seals == 5 && doors == 12 && alive > 0 &&
            Count(Round2Events.ObjectiveDone) == 12 && Count(SimEventKind.RoomCleared) == 12 &&
            Count(SimEventKind.BossPhase) == 1 && Count(SimEventKind.DraftOffered) == 11 &&
            Count(SimEventKind.RewardTaken) == 11 && tail.Count(e => e.Kind == SimEventKind.HealApplied && e.C == 0) == 11 &&
            Count(SimEventKind.ProfileAward) == 3 && tail[^2].Kind == SimEventKind.RunWon &&
            tail[^1].Kind == SimEventKind.ProfileAward && tail[^1].Value == 3, "ledger " + Where(sim));
        sim.Step(Tap);
        Check(sim.Events.Count == 0 && sim.Seals == 5, "repeat victory");
        Console.WriteLine($"PASS V3 public inputs weapon={weapon} {Where(sim)} kills={sim.Frame.Kills} " +
            $"counters={sim.Counters} aliveExits={alive} events={seq} seals={sim.Seals}");
    }

    internal static void Run()
    {
        rules = new RulesCompiler().Compile(CampaignRules.CreateRound2());
        Actions();
        AimCases();
        Counters();
        Fairness();
        Objectives();
        KeyAndTrade();
        DirectorCases();
        Pursuit();
        Duel();
        Projectiles();
        for (int tier = 0; tier < 3; tier++) Campaign(tier, 1);
        Campaign(2, 2);
        Pressure();
        Reinforcements();
        Replay();
    }
}
#endif
