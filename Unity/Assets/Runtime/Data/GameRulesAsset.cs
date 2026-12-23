using System;
using System.Linq;
using UnityEngine;
using Westward.Content;
using Westward.Contracts;

namespace Westward.Data
{
    public sealed class GameRulesAsset : ScriptableObject
    {
        [Serializable]
        public sealed class Weapon
        {
            public int Id, Damage, FireIntervalTicks, ManualReloadTicks, EmptyReloadTicks;
            public int NearX, FarX, FarDamage;

            internal static Weapon From(WeaponDef d) => new Weapon
            {
                Id = d.Id, Damage = d.Damage, FireIntervalTicks = d.FireIntervalTicks,
                ManualReloadTicks = d.ManualReloadTicks, EmptyReloadTicks = d.EmptyReloadTicks,
                NearX = d.NearX, FarX = d.FarX, FarDamage = d.FarDamage
            };

            internal WeaponDef ToDto() => new WeaponDef
            {
                Id = Id, Damage = Damage, FireIntervalTicks = FireIntervalTicks,
                ManualReloadTicks = ManualReloadTicks, EmptyReloadTicks = EmptyReloadTicks, NearX = NearX,
                FarX = FarX, FarDamage = FarDamage
            };
        }

        public EnemyBookAsset Enemies;
        public RoomBookAsset Rooms;
        public RewardBookAsset Rewards;
        public int Revision, MaxHp, Damage, FireIntervalTicks, ManualReloadTicks, EmptyReloadTicks;
        public int WalkSpeed, DepthSpeed, RollCooldownTicks, NormalPct, ElevatedPct;
        public int[] TierRecoveryPct, ElevatedRoomIds;
        public Weapon[] Weapons;

        // Explicit initialization for newly created assets only. Never reset authored rows on load.
        public void LoadDefaults()
        {
            var rules = CampaignRules.Create();
            Revision = rules.Revision;
            MaxHp = rules.Start.MaxHp;
            Damage = rules.Start.Damage;
            FireIntervalTicks = rules.Start.FireIntervalTicks;
            ManualReloadTicks = rules.Start.ManualReloadTicks;
            EmptyReloadTicks = rules.Start.EmptyReloadTicks;
            WalkSpeed = rules.Start.WalkSpeed;
            DepthSpeed = rules.Start.DepthSpeed;
            RollCooldownTicks = rules.Start.RollCooldownTicks;
            NormalPct = rules.Heal.NormalPct;
            ElevatedPct = rules.Heal.ElevatedPct;
            ElevatedRoomIds = rules.Heal.ElevatedRoomIds;
            TierRecoveryPct = rules.TierRecoveryPct;
            Weapons = rules.Weapons.Select(Weapon.From).ToArray();
        }

        GameRules Source() => new GameRules
        {
            Revision = Revision,
            Start = new StatBlock(MaxHp, Damage, FireIntervalTicks, ManualReloadTicks, EmptyReloadTicks,
                WalkSpeed, DepthSpeed, RollCooldownTicks),
            Heal = new HealRule(NormalPct, ElevatedPct, ElevatedRoomIds),
            Weapons = Weapons?.Select(w => w?.ToDto()).ToArray(),
            TierRecoveryPct = TierRecoveryPct,
            Enemies = Enemies ? Enemies.ToDto() : null,
            Rooms = Rooms ? Rooms.ToDto() : null,
            Rewards = Rewards ? Rewards.ToDto() : null
        };

        public ValidationReport Validate() => new RulesCompiler().Validate(Source());
        public CompiledRules Compile() => new RulesCompiler().Compile(Source());
    }
}
