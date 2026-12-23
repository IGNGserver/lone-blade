using System;
using System.Linq;
using UnityEngine;
using Westward.Content;
using Westward.Contracts;

namespace Westward.Data
{
    public sealed class EnemyBookAsset : ScriptableObject
    {
        [Serializable]
        public sealed class Attack
        {
            public int Id;
            public ShapeKind Shape;
            public int LockTicks, RecoveryTicks, Damage, A, B;

            internal static Attack From(AttackDef d) => new Attack
            {
                Id = d.Id, Shape = d.Shape, LockTicks = d.LockTicks, RecoveryTicks = d.RecoveryTicks,
                Damage = d.Damage, A = d.A, B = d.B
            };

            internal AttackDef ToDto() => new AttackDef
            {
                Id = Id, Shape = Shape, LockTicks = LockTicks, RecoveryTicks = RecoveryTicks,
                Damage = Damage, A = A, B = B
            };
        }

        [Serializable]
        public sealed class BossRow
        {
            public int Id, Hp, PhaseHp, RestTicks;
            public int[] AboveHalf, BelowHalf;

            internal static BossRow From(BossDef d) => new BossRow
            {
                Id = d.Id, Hp = d.Hp, PhaseHp = d.PhaseHp, RestTicks = d.RestTicks, AboveHalf = d.AboveHalf,
                BelowHalf = d.BelowHalf
            };

            internal BossDef ToDto() => new BossDef
            {
                Id = Id, Hp = Hp, PhaseHp = PhaseHp, RestTicks = RestTicks, AboveHalf = AboveHalf,
                BelowHalf = BelowHalf
            };
        }

        [Serializable]
        public sealed class Enemy
        {
            public int Id;
            public EnemyKind Kind;
            public int Hp, Speed, PreferRange, BlockedWoodTicks;
            public Attack[] Attacks;
        }

        public Enemy[] Enemies;
        public BossRow Boss;

        public void LoadDefaults()
        {
            var book = CampaignRules.Create().Enemies;
            Enemies = book.Enemies.Select(e => new Enemy
            {
                Id = e.Id, Kind = e.Kind, Hp = e.Hp, Speed = e.Speed, PreferRange = e.PreferRange,
                BlockedWoodTicks = e.BlockedWoodTicks, Attacks = e.Attacks.Select(Attack.From).ToArray()
            }).ToArray();
            Boss = BossRow.From(book.Boss);
        }

        internal EnemyBook ToDto() => new EnemyBook
        {
            Enemies = Enemies?.Select(e => e == null ? null : new EnemyDef
            {
                Id = e.Id, Kind = e.Kind, Hp = e.Hp, Speed = e.Speed, PreferRange = e.PreferRange,
                BlockedWoodTicks = e.BlockedWoodTicks, Attacks = e.Attacks?.Select(a => a?.ToDto()).ToArray()
            }).ToArray(),
            Boss = Boss?.ToDto()
        };
    }
}
