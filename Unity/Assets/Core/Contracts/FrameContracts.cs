namespace Westward.Contracts
{
    public enum RunPhase
    {
        Title, Combat, ExitReady, Draft, Won, Lost, Loadout
    }

    public enum ActorKind : byte
    {
        Player = 1, Gunner = 2, Axe = 3, Shield = 4, Boss = 5
    }

    public enum ActorPose : byte
    {
        Idle, Walk, Aim, Fire, Hit, Roll, Windup, Peak, Strike, Recover, Bash, Thrust, Fall, Down
    }

    public enum AttackKind : byte
    {
        GunLine, AxeWedge, ShieldBash, Bayonet, BossGun, FallingFire, BrazierBurn, BarrelBlast,
        // Appended causes only. Keep the original V2 wire ordinals 0..7.
        LowCharge, Lob, RollingLog, Arrow, FallingBrick, Pit
    }

    public enum PropKind : byte
    {
        Wood, Brazier, Barrel, Medicine, Ammo
    }

    public enum PropState : byte
    {
        Idle, Cracked, Armed, Fuse, Burning, Spent, Broken
    }

    public enum ExitState : byte
    {
        Locked, Ready, Open
    }

    // 左/上闭、右/下开；以 Sim 的 Contains 为唯一权威
    public struct FootRect
    {
        public float X0, Y0, X1, Y1;
    }

    public struct ActorView
    {
        public int Id;
        public ActorKind Kind;
        public ActorPose Pose;
        public int Facing;
        public float X, Y, Hp, MaxHp;
        public int PoseAgeTicks;
        public byte Flags; // Invulnerable/CounterArmed/Shield/BossRage
    }

    public struct AttackView
    {
        public int Id, OwnerId;
        public AttackKind Kind;
        public FootRect Bounds;
        public int LockTicks, TicksToResolve;
        public byte Stage;
        public byte Flags; // Windup/Active/Done; Counterable/Danger/Hazard
    }

    public struct PropView
    {
        public int Id;
        public PropKind Kind;
        public PropState State;
        public float X, Y;
        public int Durability, TicksRemaining;
    }

    public struct ExitView
    {
        public int Id;
        public float X, Y;
        public ExitState State;
        public bool CanUse;
    }

    // Sim owns the arrays. Read only the counted entries during the current display frame.
    public sealed partial class Frame
    {
        public int Tick;
        public RunPhase Phase;
        public bool Paused;
        public ActorView[] Actors;
        public int ActorCount;
        public AttackView[] Attacks;
        public int AttackCount;
        public PropView[] Props;
        public int PropCount;
        public ExitView Exit;
        public int Room, Kills, RemainingEnemies, BossHp, BossMaxHp;
    }
}
