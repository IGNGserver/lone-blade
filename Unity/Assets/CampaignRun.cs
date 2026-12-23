using System.Collections.Generic;
using Westward.Content;
using Westward.Contracts;
using Westward.Sim;

namespace Westward
{
    // Own exactly one planner, reward ledger and current plan per campaign.
    internal sealed class CampaignRun : ICampaign
    {
        readonly RoomPlanner planner;
        readonly uint seed;
        readonly int tier;
        public RunRewards Rewards { get; }
        public int WeaponId { get; }
        public RoomPlan Plan { get; private set; }
        public CombatSim Sim { get; }

        public CampaignRun(CompiledRules rules, int seed, int tier, ProfileData profile)
        {
            this.seed = unchecked((uint)seed);
            this.tier = tier;
            WeaponId = profile.weapon;
            planner = new RoomPlanner(rules);
            Rewards = new RunRewards(rules, this.seed, WeaponId, profile.unlocked);
            Sim = new CombatSim(rules, seed, Layout, tier, room => Rewards.Offer(room.Id), this);
        }

        Sim.Placement[] Layout(RoomDef room)
        {
            Plan = planner.Plan(seed, room.Id, tier: tier);
            return System.Array.ConvertAll(Plan.Props, p =>
                new Sim.Placement(p.Id, RoomPlanner.Kind(p.Id), p.X, p.Y));
        }

        public int Total => Plan.Total;
        public int ExitX => Plan.ExitX;
        public int LiveCap => Plan.LiveCap;
        public int FallInterval => Plan.FallInterval;
        public bool DelayWave => Plan.FirstWaveDelay > 0;
        public PropKind? Drop => Plan.FirstWaveDrop;
        public int PacketSize(int wave) => Plan.Packets[wave].Length;
        public bool Locate(int wave, int index, float x, ISet<int> reserved, out CombatSim.Spawn marker, int tick)
        {
            int slot = Plan.SpawnIndices[wave][index];
            bool ok = Plan.TrySafeSpawn(slot, x, reserved, out var point);
            marker = new CombatSim.Spawn(Plan.Packets[wave][index], point.X, point.Y,
                tick + Plan.MarkerDuration(wave), point.Id, index);
            return ok;
        }

        public bool Choose(int id, ref int hp) => Rewards.TryEnter(Plan.RoomId, id, ref hp);
        public StatBlock Stats => Rewards.Stats;
        public int ShotDamage(float distance) => Rewards.ShotDamage(distance, false);
        public int EchoDamage => Rewards.EchoDamage;
        public int Relic(int id) => Rewards.RelicBonus(id);
        public bool InstantReload => Rewards.InstantReload;
    }
}
