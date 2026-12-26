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
        public Round2Rows.WeaponSpecV4Row[] Round3Weapons;

        // Explicit initialization for newly created assets only. Never reset authored rows on load.
        public void LoadDefaults() => Load(CampaignRules.Create());

        public void Load(GameRules rules)
        {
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
            ElevatedRoomIds = rules.Heal.ElevatedRoomIds.ToArray();
            TierRecoveryPct = rules.TierRecoveryPct.ToArray();
            Weapons = rules.Weapons.Select(Weapon.From).ToArray();
            Round3Weapons = (rules as GameRulesV4)?.Round3?.Weapons?.Select(Round2Rows.WeaponSpecV4Row.From).ToArray();
        }

        public GameRules ToDto()
        {
            Round2Book round2 = Revision >= GameEntry.Round2Revision ? new Round2Book {
                Enemies = Enemies ? Enemies.Motions?.Select(e => e.ToDto()).ToArray() : null,
                Attacks = Enemies ? Enemies.Volumes?.Select(a => a.ToDto()).ToArray() : null,
                Rooms = Rooms ? Rooms.Layouts?.Select(r => r?.ToDto()).ToArray() : null,
                Chunks = Rooms ? Rooms.MapChunks?.Select(c => c?.ToDto()).ToArray() : null
            } : null;

            GameRules rules = Revision == GameEntry.Round3Revision
                ? new GameRulesV4 {
                    Round2 = round2,
                    Round3 = new Round3Book {
                        Weapons = Round3Weapons?.Select(w => w?.ToDto()).ToArray()
                    }
                }
                : Revision == GameEntry.Round2Revision
                    ? new GameRulesV3 { Round2 = round2 }
                    : new GameRules { Revision = Revision };
            rules.Start = new StatBlock(MaxHp, Damage, FireIntervalTicks, ManualReloadTicks, EmptyReloadTicks,
                WalkSpeed, DepthSpeed, RollCooldownTicks);
            rules.Heal = new HealRule(NormalPct, ElevatedPct, ElevatedRoomIds?.ToArray());
            rules.Weapons = Weapons?.Select(w => w?.ToDto()).ToArray();
            rules.TierRecoveryPct = TierRecoveryPct?.ToArray();
            rules.Enemies = Enemies ? Enemies.ToDto() : null;
            rules.Rooms = Rooms ? Rooms.ToDto() : null;
            rules.Rewards = Rewards ? Rewards.ToDto() : null;
            return rules;
        }

        public ValidationReport Validate() => new RulesCompiler().Validate(ToDto());
        public CompiledRules Compile() => new RulesCompiler().Compile(ToDto());
    }
}
