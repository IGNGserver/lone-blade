using System;
using Westward.Content;
using Westward.Contracts;
using Westward.Sim;

namespace Westward
{
    internal static class SliceRules
    {
        // Headless default. The scene uses its authored, validated copy of the same book.
        public static CompiledRules DefaultCampaign() =>
            new RulesCompiler().Compile(CampaignRules.CreateRound2());

        // Frozen two-room regression only. Never infer a mode from room count.
        public static GameRules Create() => new GameRules {
            Revision = GameEntry.FixtureRevision,
            Start = new StatBlock(100, 10, 19, 69, 99, 125, 58, 81),
            Weapons = new[] {
                new WeaponDef { Id = 1, Damage = 10, FireIntervalTicks = 19,
                    ManualReloadTicks = 69, EmptyReloadTicks = 99, FarX = 640, FarDamage = 10 }
            },
            TierRecoveryPct = new[] { 100, 100, 85 },
            Heal = new HealRule(40, 60, new[] { 5, 9, 12 }),
            Enemies = new EnemyBook { Enemies = new[] {
                new EnemyDef { Id = 1, Kind = EnemyKind.Gunner, Hp = 30, Speed = 48, PreferRange = 260,
                    Attacks = new[] { new AttackDef { Id = 1, Shape = ShapeKind.GunLine,
                        LockTicks = 66, RecoveryTicks = 120, Damage = 15, A = 8 } } },
                new EnemyDef { Id = 2, Kind = EnemyKind.Axe, Hp = 40, Speed = 67, PreferRange = 38,
                    BlockedWoodTicks = 30, Attacks = new[] { new AttackDef { Id = 2, Shape = ShapeKind.AxeWedge,
                        LockTicks = 39, RecoveryTicks = 60, Damage = 20, A = 54, B = 9 } } }
            } },
            Rooms = new RoomBook {
                Rooms = new[] {
                    new RoomDef { Id = 1, District = 1, TemplateId = 1, Fixed = true, ActiveTargetSeconds = 25,
                        ChunkIds = new[] { 1, 2, 3 }, Packets = new[] { 1, 2, 1, 2 }, HazardIds = Array.Empty<int>() },
                    new RoomDef { Id = 2, District = 1, TemplateId = 2, Fixed = true, ActiveTargetSeconds = 35,
                        ChunkIds = new[] { 4, 2, 3 }, Packets = new[] { 1, 2, 1, 2, 1, 2 }, HazardIds = Array.Empty<int>() }
                },
                Chunks = new[] {
                    new ChunkDef { Id = 1, Socket = 1, PropIds = Array.Empty<int>(), SpawnSlotIds = new[] { 1 } },
                    new ChunkDef { Id = 2, Socket = 2, PropIds = Array.Empty<int>(), SpawnSlotIds = new[] { 2 } },
                    new ChunkDef { Id = 3, Socket = 3, PropIds = Array.Empty<int>(), SpawnSlotIds = new[] { 3, 4 } },
                    new ChunkDef { Id = 4, Socket = 1, PropIds = new[] { 11 }, SpawnSlotIds = new[] { 1 } }
                },
                FallbackRoomIds = new[] { 1 }
            },
            Rewards = new RewardBook {
                Cards = new[] {
                    new CardDef { Id = 2, Kind = CardKind.Stat, Effect = RewardEffect.Damage, Amount = 2, RankCap = 3 },
                    new CardDef { Id = 5, Kind = CardKind.Relic, Effect = RewardEffect.Bell, Amount = 18, RankCap = 1 },
                    new CardDef { Id = 4, Kind = CardKind.Stat, Effect = RewardEffect.Mobility, Amount = 8, RankCap = 2 }
                },
                RelicIds = new[] { 5 }, SupplyIds = Array.Empty<int>()
            }
        };

        public static CombatSim Start(CompiledRules rules, int seed)
        {
            if (rules.Revision != GameEntry.FixtureRevision || rules.Rooms.Rooms.Length != 2)
                throw new ArgumentException("Expected the two-room Revision 1 fixture", nameof(rules));
            var planner = new RoomPlanner(rules);
            // Only props cross the layout seam in v0. M1 owns spawn timing and
            // packet scheduling. Neither side may modify the compiled arrays.
            return new CombatSim(rules, seed, room => {
                var plan = planner.Plan(unchecked((uint)seed), room.Id);
                return Array.ConvertAll(plan.Props, p =>
                    new Sim.Placement(p.Id, RoomPlanner.Kind(p.Id), p.X, p.Y));
            });
        }
    }
}
