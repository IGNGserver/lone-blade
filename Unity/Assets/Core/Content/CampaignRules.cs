using System;
using System.Linq;
using Westward.Contracts;

namespace Westward.Content
{
    // Revisions 2 and 3. Numeric IDs are stable across authoring order, locale and presentation.
    public static class CampaignRules
    {
        public const int FallingFire = 1;
        public const int BossMinX = 100, BossMaxX = 530, ThrustTicks = 15, CloseTicks = 60, StopShortX = 40;
        public const int FirstFallTicks = 360, FallLockTicks = 84, FallHalfWidth = 62;
        public const int FallEnemyDamage = 35, FallPlayerDamage = 20, FallBossDamage = 25;
        public const int Magazine = 5, CounterTicks = 48, EchoRange = 90;
        public const int MedicineHp = 18, PickupX = 22, PickupY = 9;
        public const int ShortGun = 2, HeavyBladeGun = 3;

        public static GameRules Create() => new GameRules
        {
            Revision = 2,
            Start = new StatBlock(100, 10, 19, 69, 99, 125, 58, 81),
            Weapons = new[] { Weapon(1, 10, 0, 10), Weapon(ShortGun, 13, 100, 8) },
            TierRecoveryPct = new[] { 100, 100, 85 },
            Heal = new HealRule(40, 60, new[] { 5, 9, 12 }),
            Enemies = Enemies(), Rooms = Rooms(), Rewards = Cards()
        };

        public static GameRules Create(int revision) => revision switch {
            GameEntry.CampaignRevision => Create(),
            GameEntry.Round2Revision => CreateRound2(),
            GameEntry.Round3Revision => CreateRound3(),
            _ => throw new ArgumentOutOfRangeException(nameof(revision))
        };

        // Explicit opt-in. Keep the shipped V2 book and its packet IDs untouched.
        public static GameRulesV3 CreateRound2()
        {
            var basis = Create();
            basis.Enemies.Enemies = basis.Enemies.Enemies.Concat(new[] {
                Enemy(EnemyKind.Charger, 35, 90, 110, 0, Attack(100, ShapeKind.LowCharge, 42, 72, 16, 110)),
                Enemy(EnemyKind.Thrower, 30, 54, 210, 0, Attack(101, ShapeKind.Lob, 48, 90, 14, 240))
            }).ToArray();
            var chunks = new[] { Round2Maps.Wing(false), Round2Maps.Wing(true) }
                .Concat(Enumerable.Range(1, 12).Select(id => Round2Maps.Middle(id))).ToArray();
            return new GameRulesV3 {
                Start = basis.Start, Weapons = basis.Weapons, TierRecoveryPct = basis.TierRecoveryPct,
                Heal = basis.Heal, Enemies = basis.Enemies, Rooms = basis.Rooms, Rewards = basis.Rewards,
                Round2 = new Round2Book {
                    Chunks = chunks, Rooms = Enumerable.Range(1, 12).Select(id =>
                        Round2Maps.Join(Round2Maps.Template(id), chunks[0], chunks[id + 1], chunks[1])).ToArray(),
                    Enemies = basis.Enemies.Enemies.Select(Movement).ToArray(),
                    Attacks = basis.Enemies.Enemies.SelectMany(e =>
                        e.Attacks.Select(a => Volume(e.Id, a))).ToArray()
                }
            };
        }

        public static GameRulesV4 CreateRound3()
        {
            var basis = CreateRound2();
            var chunks = new[] { Round2Maps.Wing(false), Round2Maps.Wing(true) }
                .Concat(Enumerable.Range(1, 12).Select(id => Round2Maps.Middle(id, round3: true))).ToArray();
            return new GameRulesV4 {
                Start = basis.Start,
                Weapons = new[] {
                    Weapon(1, 10, 0, 10, 19, 69, 99),
                    Weapon(ShortGun, 13, 100, 8, 17, 63, 90),
                    Weapon(HeavyBladeGun, 15, 160, 11, 23, 78, 112)
                },
                TierRecoveryPct = basis.TierRecoveryPct,
                Heal = basis.Heal,
                Enemies = basis.Enemies,
                Rooms = basis.Rooms,
                Rewards = basis.Rewards,
                Round2 = new Round2Book {
                    Chunks = chunks,
                    Rooms = Enumerable.Range(1, 12).Select(id =>
                        Round2Maps.Join(Round2Maps.Template(id), chunks[0], chunks[id + 1], chunks[1],
                            0, MotionSpec.PlayerRound3)).ToArray(),
                    Enemies = basis.Round2.Enemies,
                    Attacks = basis.Round2.Attacks
                },
                Round3 = new Round3Book {
                    Weapons = new[] {
                        new WeaponSpecV4 {
                            WeaponId = 1, Capacity = 5, MeleeDamage = 12, MeleeRange = 46, MeleeIntervalTicks = 16,
                            MoveSpeedPct = 100, SlideCooldownDelta = 0, OverheatThreshold = 0,
                            BuffKind = StatusKind.None, DebuffKind = StatusKind.None,
                            BuffDurationTicks = 0, DebuffDurationTicks = 0
                        },
                        new WeaponSpecV4 {
                            WeaponId = ShortGun, Capacity = 5, MeleeDamage = 15, MeleeRange = 50, MeleeIntervalTicks = 15,
                            MoveSpeedPct = 100, SlideCooldownDelta = 0, OverheatThreshold = 0,
                            BuffKind = StatusKind.WindStep, DebuffKind = StatusKind.FarSpreadPenalty,
                            BuffDurationTicks = 150, DebuffDurationTicks = 90
                        },
                        new WeaponSpecV4 {
                            WeaponId = HeavyBladeGun, Capacity = 4, MeleeDamage = 18, MeleeRange = 54, MeleeIntervalTicks = 18,
                            MoveSpeedPct = 88, SlideCooldownDelta = 12, OverheatThreshold = 4,
                            BuffKind = StatusKind.ArmorBreak, DebuffKind = StatusKind.Overheat,
                            BuffDurationTicks = 180, DebuffDurationTicks = 90
                        }
                    }
                }
            };
        }

        // Presentation aliases until Contracts has dedicated charger and thrower
        // actors. EnemyId, not the sprite family, selects behaviour.
        internal static ActorKind Actor(EnemyKind kind) => kind switch {
            EnemyKind.Gunner or EnemyKind.Thrower => ActorKind.Gunner,
            EnemyKind.Axe or EnemyKind.Charger => ActorKind.Axe,
            EnemyKind.Shield => ActorKind.Shield,
            EnemyKind.Boss => ActorKind.Boss,
            _ => throw new ArgumentOutOfRangeException(nameof(kind))
        };

        static EnemyMotion Movement(EnemyDef enemy)
        {
            var spec = MotionSpec.Player;
            spec.WalkPixelsPerSecond = enemy.Speed;
            spec.DepthPixelsPerSecond = Math.Min(58, enemy.Speed);
            return new EnemyMotion {
                EnemyId = enemy.Id, Actor = Actor(enemy.Kind), Motion = spec, CanRide = true,
                CanJump = enemy.Kind is EnemyKind.Axe or EnemyKind.Charger
            };
        }

        internal static AttackVolume Volume(int owner, AttackDef attack)
        {
            var (reach, depth, low, high, path) = attack.Shape switch {
                ShapeKind.GunLine => (640, 5, 24, 30, TrajectoryKind.Stationary),
                ShapeKind.AxeWedge => (54, 7, 0, 36, TrajectoryKind.Stationary),
                ShapeKind.ShieldBash => (88, 7, 0, 28, TrajectoryKind.Stationary),
                ShapeKind.Bayonet => (150, 6, 0, 18, TrajectoryKind.Stationary),
                ShapeKind.FallingColumn => (62, 8, 0, 10, TrajectoryKind.Falling),
                ShapeKind.LowCharge => (110, 6, 0, 14, TrajectoryKind.Segment),
                ShapeKind.Lob => (240, 6, 0, 8, TrajectoryKind.Ballistic),
                _ => throw new ArgumentOutOfRangeException(nameof(attack))
            };
            const int p = WorldUnits.Pixel;
            return new AttackVolume {
                AttackId = attack.Id, OwnerEnemyId = owner, Shape = attack.Shape,
                Reach = reach * p, HalfDepth = depth * p, MinY = low * p, MaxY = high * p, Trajectory = path,
                Counterable = path == TrajectoryKind.Stationary
            };
        }

        // DirectorDef owns timing and seats. These are content lookups for M5,
        // not V2 packets. First entry = introductory ordinary enemy. Critical
        // roles use Objective.CriticalEnemyId and never draw from this list.
        public static EnemyKind[] Reinforcements(int roomId)
        {
            const EnemyKind g = EnemyKind.Gunner, a = EnemyKind.Axe, s = EnemyKind.Shield;
            const EnemyKind c = EnemyKind.Charger, t = EnemyKind.Thrower;
            return roomId switch {
                1 => new[] { g, a },
                2 => new[] { a, g },
                3 => new[] { c, g, a },
                4 => new[] { a, c, g },
                5 => new[] { s, g, a },
                6 => new[] { g, s, c },
                7 => new[] { t, a, g },
                8 => new[] { s, a, g, c },
                9 => new[] { a, g, s },
                10 => new[] { g, t, s, a },
                11 => new[] { c, s, g, t },
                12 => Array.Empty<EnemyKind>(),
                _ => throw new ArgumentOutOfRangeException(nameof(roomId))
            };
        }

        public static int ThreatCost(EnemyKind kind) => kind switch {
            EnemyKind.Axe or EnemyKind.Charger => 1,
            EnemyKind.Gunner or EnemyKind.Shield => 2,
            EnemyKind.Thrower => 3,
            _ => throw new ArgumentOutOfRangeException(nameof(kind))
        };

        public static PropKind? ProgressSupply(int roomId) => roomId switch {
            2 or 8 => PropKind.Medicine,
            5 or 10 => PropKind.Ammo,
            _ => null
        };

        static WeaponDef Weapon(int id, int damage, int nearX, int farDamage,
            int fireInterval = 19, int manualReload = 69, int emptyReload = 99) => new WeaponDef
        {
            Id = id, Damage = damage, NearX = nearX, FarX = 640, FarDamage = farDamage,
            FireIntervalTicks = fireInterval, ManualReloadTicks = manualReload, EmptyReloadTicks = emptyReload
        };

        static AttackDef Attack(int id, ShapeKind shape, int windup, int recovery, int damage, int a, int b = 0)
            => new AttackDef { Id = id, Shape = shape, LockTicks = windup, RecoveryTicks = recovery,
                Damage = damage, A = a, B = b };

        static EnemyDef Enemy(EnemyKind kind, int hp, int speed, int range, int blocked, params AttackDef[] attacks)
            => new EnemyDef { Id = (int)kind, Kind = kind, Hp = hp, Speed = speed, PreferRange = range,
                BlockedWoodTicks = blocked, Attacks = attacks };

        static EnemyBook Enemies() => new EnemyBook
        {
            Enemies = new[]
            {
                Enemy(EnemyKind.Gunner, 30, 48, 260, 0, Attack(1, ShapeKind.GunLine, 66, 120, 15, 8)),
                Enemy(EnemyKind.Axe, 40, 67, 38, 30, Attack(2, ShapeKind.AxeWedge, 39, 60, 20, 54, 9)),
                Enemy(EnemyKind.Shield, 60, 42, 76, 30, Attack(3, ShapeKind.ShieldBash, 54, 84, 18, 88, 48)),
                Enemy(EnemyKind.Boss, 1650, 64, 180, 0,
                    Attack(4, ShapeKind.GunLine, 66, 72, 18, 8),
                    Attack(5, ShapeKind.FallingColumn, FallLockTicks, 60, FallPlayerDamage, FallHalfWidth, FallBossDamage),
                    Attack(6, ShapeKind.Bayonet, 54, 84, 22, 150, 110),
                    // 7 and 8 form one committed move. Relock Y after 7, rest only after 8.
                    Attack(7, ShapeKind.GunLine, 54, 0, 15, 8),
                    Attack(8, ShapeKind.GunLine, 48, 96, 15, 8))
            },
            Boss = new BossDef { Id = 4, Hp = 1650, PhaseHp = 825, RestTicks = 60,
                AboveHalf = new[] { 4, 5, 6 }, BelowHalf = new[] { 7, 8, 6, 5, 4 } }
        };

        // Slot IDs 1/5, 2/6 and 3/4 belong to sockets L, M and R respectively.
        static ChunkDef Chunk(int id, int socket, int prop, params int[] slots) => new ChunkDef
        {
            Id = id, Socket = socket, PropIds = prop == 0 ? Array.Empty<int>() : new[] { prop }, SpawnSlotIds = slots
        };

        static RoomDef Room(int id, int seconds, int[] chunks, params int[] roster) => new RoomDef
        {
            Id = id, TemplateId = id, District = (id - 1) / 4 + 1, Fixed = id == 1 || id == 5 || id == 12,
            ActiveTargetSeconds = seconds, ChunkIds = chunks, Packets = roster,
            HazardIds = id >= 9 && id <= 11 ? new[] { FallingFire } : Array.Empty<int>()
        };

        static RoomBook Rooms()
        {
            const int G = 1, A = 2, S = 3, B = 4;
            return new RoomBook
            {
                FallbackRoomIds = new[] { 1, 5, 12 },
                Chunks = new[]
                {
                    Chunk(1, 1, 0, 1), Chunk(2, 2, 0, 2), Chunk(3, 3, 0, 3, 4),
                    Chunk(4, 1, 11, 1, 5), Chunk(5, 2, 21, 2, 6), Chunk(6, 2, 31, 2, 6),
                    Chunk(7, 1, 21, 1, 5), Chunk(8, 3, 22, 3, 4),
                    Chunk(9, 1, 31, 1, 5), Chunk(10, 3, 32, 3, 4),
                    Chunk(11, 1, 0, 1, 5), Chunk(12, 2, 0, 2, 6), Chunk(13, 3, 0, 3)
                },
                Rooms = new[]
                {
                    Room(1, 25, new[] { 1, 2, 3 }, G,A, G,A),
                    Room(2, 35, new[] { 4, 2,12, 3 }, G,A,G, A,G,A),
                    Room(3, 42, new[] { 1,11, 5, 3,13 }, G,A,A, A,G,A,G),
                    Room(4, 50, new[] { 4, 5, 3,13 }, G,A,G, A,A,G, A,G,A),
                    Room(5, 44, new[] { 11, 12, 3 }, S, G,A,S, A,G,A,G),
                    Room(6, 50, new[] { 4, 6, 3,13 }, G,A,S, A,G,A, S,A,G),
                    Room(7, 56, new[] { 7, 2,12, 8 }, S,A,G, G,A,A, G,S,G,A),
                    Room(8, 62, new[] { 9, 2,12, 10 }, A,G,A, G,S,A, G,A,G,A, S,S),
                    Room(9, 56, new[] { 1,11, 2,12, 3 }, S,A,G, G,A,S, A,G,S, G,A),
                    Room(10, 63, new[] { 4, 6, 3,13 }, A,G,S, G,A,G, S,A,A, G,A,G,S),
                    Room(11, 70, new[] { 1,11, 5, 3 }, S,G,S, A,G,A, S,A,G, G,A,A, A,S,G),
                    Room(12, 110, new[] { 1, 2, 3 }, B)
                }
            };
        }

        static RewardBook Cards()
        {
            // Indexed by RewardEffect. EchoShot is a percentage of base damage.
            var amounts = new[] { 0, 15, 2, 2, 8, 18, 2, 10, 8, 50, 24, 20, 1, 5 };
            return new RewardBook
            {
                Cards = Enumerable.Range(1, 13).Select(id => new CardDef
                {
                    Id = id, Effect = (RewardEffect)id, Amount = amounts[id],
                    Kind = id <= 4 ? CardKind.Stat : id <= 10 ? CardKind.Relic : CardKind.Supply,
                    RankCap = id == 1 || id == 4 ? 2 : id <= 4 ? 3 : 1,
                    UnlockId = id == 9 || id == 10 ? id : 0, SealPrice = id == 9 || id == 10 ? Progression.Price(id) : 0
                }).ToArray(),
                RelicIds = new[] { 5, 6, 7, 8, 9, 10 }, SupplyIds = new[] { 11, 12, 13 }
            };
        }
    }
}
