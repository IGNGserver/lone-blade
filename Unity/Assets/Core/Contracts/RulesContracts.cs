namespace Westward.Contracts
{
    public enum EnemyKind : byte
    {
        Gunner = 1, Axe = 2, Shield = 3, Boss = 4, Charger = 5, Thrower = 6
    }

    public enum ShapeKind : byte
    {
        GunLine, AxeWedge, ShieldBash, Bayonet, FallingColumn, Brazier, Barrel,
        LowCharge, Lob, Log, Arrow, FireZone
    }

    public enum CardKind : byte
    {
        Stat = 1, Relic = 2, Supply = 3
    }

    public enum RewardEffect : byte
    {
        Vitality = 1, Damage = 2, Tempo = 3, Mobility = 4, Bell = 5, Quickbelt = 6, FireWedge = 7,
        HeartMirror = 8, EchoShot = 9, TravelBoots = 10, SupplyHeal = 11, SupplyReload = 12, SupplyWard = 13
    }

    public readonly struct StatBlock
    {
        public readonly int MaxHp, Damage, FireIntervalTicks, ManualReloadTicks, EmptyReloadTicks,
          WalkSpeed, DepthSpeed, RollCooldownTicks;

        public StatBlock(int maxHp, int damage, int fireIntervalTicks, int manualReloadTicks,
            int emptyReloadTicks, int walkSpeed, int depthSpeed, int rollCooldownTicks)
        {
            MaxHp = maxHp;
            Damage = damage;
            FireIntervalTicks = fireIntervalTicks;
            ManualReloadTicks = manualReloadTicks;
            EmptyReloadTicks = emptyReloadTicks;
            WalkSpeed = walkSpeed;
            DepthSpeed = depthSpeed;
            RollCooldownTicks = rollCooldownTicks;
        }
    }

    public sealed class AttackDef
    {
        public int Id;
        public ShapeKind Shape;
        public int LockTicks, RecoveryTicks, Damage, A, B;
    }

    public sealed class WeaponDef
    {
        public int Id, Damage, FireIntervalTicks, ManualReloadTicks, EmptyReloadTicks, NearX, FarX, FarDamage;
    }

    public sealed class EnemyDef
    {
        public int Id;
        public EnemyKind Kind;
        public int Hp, Speed, PreferRange, BlockedWoodTicks;
        public AttackDef[] Attacks;
    }

    public sealed class BossDef
    {
        public int Id, Hp, PhaseHp, RestTicks;
        public int[] AboveHalf, BelowHalf;
    }

    public sealed class EnemyBook
    {
        public EnemyDef[] Enemies;
        public BossDef Boss;
    }

    public sealed class ChunkDef
    {
        public int Id, Socket;
        public int[] PropIds;
        public int[] SpawnSlotIds;
    }

    public sealed class RoomDef
    {
        public int Id, District, TemplateId, ActiveTargetSeconds;
        public bool Fixed;
        public int[] ChunkIds, Packets, HazardIds;
    }

    public sealed class RoomBook
    {
        public RoomDef[] Rooms;
        public ChunkDef[] Chunks;
        public int[] FallbackRoomIds;
    }

    public sealed class CardDef
    {
        public int Id;
        public CardKind Kind;
        public RewardEffect Effect;
        public int Amount, RankCap, UnlockId, SealPrice;
    }

    public sealed class RewardBook
    {
        public CardDef[] Cards;
        public int[] RelicIds;
        public int[] SupplyIds;
    }

    public readonly struct HealRule
    {
        public readonly int NormalPct, ElevatedPct;
        public readonly int[] ElevatedRoomIds;

        public HealRule(int normalPct, int elevatedPct, int[] elevatedRoomIds)
        {
            NormalPct = normalPct;
            ElevatedPct = elevatedPct;
            ElevatedRoomIds = elevatedRoomIds;
        }
    }

    public class GameRules
    {
        public int Revision;
        public StatBlock Start;
        public WeaponDef[] Weapons;
        public int[] TierRecoveryPct;
        public HealRule Heal;
        public EnemyBook Enemies;
        public RoomBook Rooms;
        public RewardBook Rewards;
    }

    // Keep the serialized Revision 1/2/3 books exact. Revision 3 attaches Round2
    // by numeric ID, and Revision 4 attaches Round3 weapon traits and statuses.
    public class GameRulesV3 : GameRules
    {
        public GameRulesV3() { Revision = GameEntry.Round2Revision; }
        public Round2Book Round2;
    }

    public sealed class WeaponSpecV4
    {
        public int WeaponId, Capacity;
        public int MeleeDamage, MeleeRange, MeleeIntervalTicks;
        public int MoveSpeedPct, SlideCooldownDelta, OverheatThreshold;
        public StatusKind BuffKind, DebuffKind;
        public int BuffDurationTicks, DebuffDurationTicks;
    }

    public sealed class Round3Book
    {
        public WeaponSpecV4[] Weapons;
    }

    public sealed class GameRulesV4 : GameRulesV3
    {
        public GameRulesV4() { Revision = GameEntry.Round3Revision; }
        public Round3Book Round3;
    }

    public sealed class CompiledRules
    {
        public int Revision { get; }
        public StatBlock Start { get; }
        public WeaponDef[] Weapons { get; }
        public EnemyBook Enemies { get; }
        public RoomBook Rooms { get; }
        public RewardBook Rewards { get; }
        public HealRule Heal { get; }
        public int[] TierRecoveryPct { get; }
        public Round2Book Round2 { get; }
        public Round3Book Round3 { get; }

        // The compiler transfers its validated, detached copy. Consumers must never mutate it.
        public CompiledRules(GameRules snapshot)
        {
            Revision = snapshot.Revision;
            Round2 = (snapshot as GameRulesV3)?.Round2;
            Round3 = (snapshot as GameRulesV4)?.Round3;
            if ((Revision >= GameEntry.Round2Revision) != (Round2 != null))
                throw new System.ArgumentException("Revision 3+ requires a detached Round2 book", nameof(snapshot));
            if ((Revision == GameEntry.Round3Revision) != (Round3 != null))
                throw new System.ArgumentException("Revision 4 requires a detached Round3 book", nameof(snapshot));
            Start = snapshot.Start;
            Weapons = snapshot.Weapons;
            Enemies = snapshot.Enemies;
            Rooms = snapshot.Rooms;
            Rewards = snapshot.Rewards;
            Heal = snapshot.Heal;
            TierRecoveryPct = snapshot.TierRecoveryPct;
        }
    }

    public sealed class ValidationReport
    {
        public bool Ok;
        public string[] Errors;
    }

    // M2 在 Core/Content 实现 sealed class RulesCompiler : IRulesCompiler
    public interface IRulesCompiler
    {
        ValidationReport Validate(GameRules rules); // 无 Unity 依赖
        CompiledRules Compile(GameRules rules);     // 校验后复制为只读数组/索引，永不回写资产
    }
}
