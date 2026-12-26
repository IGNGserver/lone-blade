using System;

namespace Westward.Contracts
{
    public enum MechanismKind : byte
    {
        None, Spring, Brick, Bridge, Plate, Lever, Barrel, Brazier, Log, FallingBrick,
        ArrowWall, Mud, Smoke, FallingFire, Winch
    }

    public enum MechanismPhase : byte { Idle, Warning, Active, Cooldown, Spent, Held, Returning }
    public enum SensorKind : byte { Timer, Enter, Leave, Occupied, Hit, Interact, Chain }
    public enum MechanismAction : byte { Activate, Disable, Hold, Release, Lock, Reset }
    public enum CommandPriority : byte { Periodic, Pressure, Explicit }

    public struct MechanismDef
    {
        public int Id, SurfaceId;
        public MechanismKind Kind;
        public WorldPoint Origin, Travel;
        public XZRect Area;
        public int WarningTicks, ActiveTicks, CooldownTicks, PeriodTicks, AttackId;
        public bool Enabled;
    }

    public struct MechanismLink
    {
        public int Id, SensorId, TargetId, DelayTicks;
        public SensorKind Sensor;
        public MechanismAction Action;
        public CommandPriority Priority;
    }

    public struct MechanismCommand
    {
        // A new link keeps CauseId and Instigator. Deduplicate (ActivationId,Target).
        public int ActivationId, CauseId, EffectiveTick, Hops;
        public EntityRef Source, Target, Instigator;
        public MechanismAction Action;
        public CommandPriority Priority;
    }

    public struct MechanismView
    {
        public EntityRef Entity;
        public MechanismKind Kind;
        public MechanismPhase Phase;
        public int ActivationId, SurfaceId, RemainingTicks;
        public WorldPoint Position;
        public ShadowAnchor Shadow;
    }

    public enum ObjectiveKind : byte { None, Hold, Destroy, Collect, Light, Key, Boss }
    public enum ObjectivePhase : byte { Inactive, Active, Completed, ExitReady, Departed }
    [Flags]
    public enum ObjectiveFlags { None = 0, InZone = 1, KeyDropped = 2, KeyHeld = 4, Completed = 8, ExitReady = 16 }
    public enum InteractionKind : byte { None, Reload, Lever, Light, Pickup, Exit, ShootProp, LockedDoor }

    public struct ObjectiveDef
    {
        public int Id, Required, DurationTicks, GraceTicks, CriticalEnemyId, DropAnchorId;
        public ObjectiveKind Kind;
        public XZRect Zone;
        public TargetMask AcceptedSources;
    }

    // RoomLayout.Targets is the target set for the room's single objective.
    public struct ObjectiveTarget
    {
        public int Id, AnchorId, Durability;
        public EntityKind Kind;
    }

    public struct ObjectiveState
    {
        public EntityRef Objective, Critical;
        public ObjectiveKind Kind;
        public ObjectivePhase Phase;
        public ObjectiveFlags Flags;
        public int Done, Required, RemainingTicks;
        public bool CompletedThisTick;
    }

    public struct SpawnSlot
    {
        public int Id, AnchorId;
        public bool CriticalFallback;
    }

    public struct DirectorDef
    {
        public int LiveCap, CriticalSeats, EvaluationTicks, RefillTicks, BudgetCap;
        public int MarkerTicks, SafeStartTicks, MinDistanceX;
        public bool Duel;
    }

    public enum SpawnPriority : byte { Ordinary, Critical, Boss }

    public struct SpawnIntent
    {
        public int ReservationId, EnemyId, SlotId, WarningTick, DueTick;
        public SpawnPriority Priority;
        public WorldPoint Foot;
    }

    public struct InteractionCandidate
    {
        public EntityRef Target;
        public InteractionKind Kind;
        public int Sequence, SurfaceId;
        public WorldPoint Position;
    }

    public struct DamageRequest
    {
        public EntityRef Source, Target, Instigator;
        public int ActivationId, Amount;
        public WorldPoint Impact;
    }

    // M4 owns the tick, the actors and event sequence. M3 and M5 own per-visit
    // state. Borrow spans only for the call. A full output must defer, never drop.
    public interface IMechanismStep
    {
        void BeginTick(int tick, ReadOnlySpan<MechanismCommand> due, Span<SurfaceState> surfaces);
        int Collect(in CollisionSnapshot world, ReadOnlySpan<MechanismCommand> requests, Span<Threat> proposals);
    }

    public struct ObjectiveSignal
    {
        public EntityRef Subject, Instigator;
        public int ActivationId;
        public InteractionKind Interaction;
        public bool Destroyed;
    }

    public interface IObjectiveStep
    {
        ObjectiveState Advance(int tick, in BodyState player, ReadOnlySpan<ObjectiveSignal> signals);
        int Propose(int tick, in CollisionSnapshot world, ReadOnlySpan<BodyState> actors, Span<SpawnIntent> spawns);
    }
}
