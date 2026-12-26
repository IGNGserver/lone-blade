using System;
using System.Linq;
using Westward.Contracts;

namespace Westward.Data
{
    // Core DTOs have no Unity serialization attributes. Keep typed, editable rows
    // and explicitly translate nested arrays in both directions. No runtime reflection.
    public static class Round2Rows
    {
        [Serializable]
        public struct WorldPointRow
        {
            public int X, Z, Y;

            internal static WorldPointRow From(WorldPoint d) => new WorldPointRow {
                X = d.X, Z = d.Z, Y = d.Y
            };

            internal WorldPoint ToDto() => new WorldPoint {
                X = X, Z = Z, Y = Y
            };
        }

        [Serializable]
        public struct XZRectRow
        {
            public int X0, Z0, X1, Z1;

            internal static XZRectRow From(XZRect d) => new XZRectRow {
                X0 = d.X0, Z0 = d.Z0, X1 = d.X1, Z1 = d.Z1
            };

            internal XZRect ToDto() => new XZRect {
                X0 = X0, Z0 = Z0, X1 = X1, Z1 = Z1
            };
        }

        [Serializable]
        public struct AnchorRow
        {
            public int Id, SurfaceId;
            public WorldPointRow Foot;

            internal static AnchorRow From(Anchor d) => new AnchorRow {
                Id = d.Id, SurfaceId = d.SurfaceId, Foot = WorldPointRow.From(d.Foot)
            };

            internal Anchor ToDto() => new Anchor {
                Id = Id, SurfaceId = SurfaceId, Foot = Foot.ToDto()
            };
        }

        [Serializable]
        public struct SurfaceDefRow
        {
            public int Id, MechanismId;
            public XZRectRow Bounds;
            public int TopY, Thickness;
            public SurfaceKind Kind;
            public bool BlocksShots;

            internal static SurfaceDefRow From(SurfaceDef d) => new SurfaceDefRow {
                Id = d.Id, MechanismId = d.MechanismId, Bounds = XZRectRow.From(d.Bounds), TopY = d.TopY,
                Thickness = d.Thickness, Kind = d.Kind, BlocksShots = d.BlocksShots
            };

            internal SurfaceDef ToDto() => new SurfaceDef {
                Id = Id, MechanismId = MechanismId, Bounds = Bounds.ToDto(), TopY = TopY, Thickness = Thickness,
                Kind = Kind, BlocksShots = BlocksShots
            };
        }

        [Serializable]
        public struct NavigationEdgeRow
        {
            public int Id, FromAnchor, ToAnchor, RequiredMechanism, Clearance, Ticks;
            public TravelKind Travel;

            internal static NavigationEdgeRow From(NavigationEdge d) => new NavigationEdgeRow {
                Id = d.Id, FromAnchor = d.FromAnchor, ToAnchor = d.ToAnchor,
                RequiredMechanism = d.RequiredMechanism, Clearance = d.Clearance, Ticks = d.Ticks,
                Travel = d.Travel
            };

            internal NavigationEdge ToDto() => new NavigationEdge {
                Id = Id, FromAnchor = FromAnchor, ToAnchor = ToAnchor, RequiredMechanism = RequiredMechanism,
                Clearance = Clearance, Ticks = Ticks, Travel = Travel
            };
        }

        [Serializable]
        public struct MechanismDefRow
        {
            public int Id, SurfaceId;
            public MechanismKind Kind;
            public WorldPointRow Origin, Travel;
            public XZRectRow Area;
            public int WarningTicks, ActiveTicks, CooldownTicks, PeriodTicks, AttackId;
            public bool Enabled;

            internal static MechanismDefRow From(MechanismDef d) => new MechanismDefRow {
                Id = d.Id, SurfaceId = d.SurfaceId, Kind = d.Kind, Origin = WorldPointRow.From(d.Origin),
                Travel = WorldPointRow.From(d.Travel), Area = XZRectRow.From(d.Area),
                WarningTicks = d.WarningTicks, ActiveTicks = d.ActiveTicks, CooldownTicks = d.CooldownTicks,
                PeriodTicks = d.PeriodTicks, AttackId = d.AttackId, Enabled = d.Enabled
            };

            internal MechanismDef ToDto() => new MechanismDef {
                Id = Id, SurfaceId = SurfaceId, Kind = Kind, Origin = Origin.ToDto(), Travel = Travel.ToDto(),
                Area = Area.ToDto(), WarningTicks = WarningTicks, ActiveTicks = ActiveTicks,
                CooldownTicks = CooldownTicks, PeriodTicks = PeriodTicks, AttackId = AttackId, Enabled = Enabled
            };
        }

        [Serializable]
        public struct MechanismLinkRow
        {
            public int Id, SensorId, TargetId, DelayTicks;
            public SensorKind Sensor;
            public MechanismAction Action;
            public CommandPriority Priority;

            internal static MechanismLinkRow From(MechanismLink d) => new MechanismLinkRow {
                Id = d.Id, SensorId = d.SensorId, TargetId = d.TargetId, DelayTicks = d.DelayTicks,
                Sensor = d.Sensor, Action = d.Action, Priority = d.Priority
            };

            internal MechanismLink ToDto() => new MechanismLink {
                Id = Id, SensorId = SensorId, TargetId = TargetId, DelayTicks = DelayTicks, Sensor = Sensor,
                Action = Action, Priority = Priority
            };
        }

        [Serializable]
        public struct ObjectiveDefRow
        {
            public int Id, Required, DurationTicks, GraceTicks, CriticalEnemyId, DropAnchorId;
            public ObjectiveKind Kind;
            public XZRectRow Zone;
            public TargetMask AcceptedSources;

            internal static ObjectiveDefRow From(ObjectiveDef d) => new ObjectiveDefRow {
                Id = d.Id, Required = d.Required, DurationTicks = d.DurationTicks, GraceTicks = d.GraceTicks,
                CriticalEnemyId = d.CriticalEnemyId, DropAnchorId = d.DropAnchorId, Kind = d.Kind,
                Zone = XZRectRow.From(d.Zone), AcceptedSources = d.AcceptedSources
            };

            internal ObjectiveDef ToDto() => new ObjectiveDef {
                Id = Id, Required = Required, DurationTicks = DurationTicks, GraceTicks = GraceTicks,
                CriticalEnemyId = CriticalEnemyId, DropAnchorId = DropAnchorId, Kind = Kind, Zone = Zone.ToDto(),
                AcceptedSources = AcceptedSources
            };
        }

        [Serializable]
        public struct ObjectiveTargetRow
        {
            public int Id, AnchorId, Durability;
            public EntityKind Kind;

            internal static ObjectiveTargetRow From(ObjectiveTarget d) => new ObjectiveTargetRow {
                Id = d.Id, AnchorId = d.AnchorId, Durability = d.Durability, Kind = d.Kind
            };

            internal ObjectiveTarget ToDto() => new ObjectiveTarget {
                Id = Id, AnchorId = AnchorId, Durability = Durability, Kind = Kind
            };
        }

        [Serializable]
        public struct SpawnSlotRow
        {
            public int Id, AnchorId;
            public bool CriticalFallback;

            internal static SpawnSlotRow From(SpawnSlot d) => new SpawnSlotRow {
                Id = d.Id, AnchorId = d.AnchorId, CriticalFallback = d.CriticalFallback
            };

            internal SpawnSlot ToDto() => new SpawnSlot {
                Id = Id, AnchorId = AnchorId, CriticalFallback = CriticalFallback
            };
        }

        [Serializable]
        public struct DirectorDefRow
        {
            public int LiveCap, CriticalSeats, EvaluationTicks, RefillTicks, BudgetCap;
            public int MarkerTicks, SafeStartTicks, MinDistanceX;
            public bool Duel;

            internal static DirectorDefRow From(DirectorDef d) => new DirectorDefRow {
                LiveCap = d.LiveCap, CriticalSeats = d.CriticalSeats, EvaluationTicks = d.EvaluationTicks,
                RefillTicks = d.RefillTicks, BudgetCap = d.BudgetCap, MarkerTicks = d.MarkerTicks,
                SafeStartTicks = d.SafeStartTicks, MinDistanceX = d.MinDistanceX, Duel = d.Duel
            };

            internal DirectorDef ToDto() => new DirectorDef {
                LiveCap = LiveCap, CriticalSeats = CriticalSeats, EvaluationTicks = EvaluationTicks,
                RefillTicks = RefillTicks, BudgetCap = BudgetCap, MarkerTicks = MarkerTicks,
                SafeStartTicks = SafeStartTicks, MinDistanceX = MinDistanceX, Duel = Duel
            };
        }

        [Serializable]
        public struct TickInputRow
        {
            public float X, Y, AimX, AimY;
            public bool Point, FireHeld, UsePressed, UseHeld, RollPressed, PausePressed, Interrupt;
            public bool RollExitBuffered;
            public sbyte NavEdge;
            public byte Pick;
            public bool SlidePressed, JumpPressed, JumpHeld, UseReleased;
            public sbyte TargetNavX, TargetNavY;

            internal static TickInputRow From(TickInput d) => new TickInputRow {
                X = d.X, Y = d.Y, AimX = d.AimX, AimY = d.AimY, Point = d.Point, FireHeld = d.FireHeld,
                UsePressed = d.UsePressed, UseHeld = d.UseHeld, RollPressed = d.RollPressed,
                PausePressed = d.PausePressed, Interrupt = d.Interrupt, RollExitBuffered = d.RollExitBuffered,
                NavEdge = d.NavEdge, Pick = d.Pick, SlidePressed = d.SlidePressed, JumpPressed = d.JumpPressed,
                JumpHeld = d.JumpHeld, UseReleased = d.UseReleased, TargetNavX = d.TargetNavX, TargetNavY = d.TargetNavY
            };

            internal TickInput ToDto() => new TickInput {
                X = X, Y = Y, AimX = AimX, AimY = AimY, Point = Point, FireHeld = FireHeld,
                UsePressed = UsePressed, UseHeld = UseHeld, RollPressed = RollPressed,
                PausePressed = PausePressed, Interrupt = Interrupt, RollExitBuffered = RollExitBuffered,
                NavEdge = NavEdge, Pick = Pick, SlidePressed = SlidePressed, JumpPressed = JumpPressed,
                JumpHeld = JumpHeld, UseReleased = UseReleased, TargetNavX = TargetNavX, TargetNavY = TargetNavY
            };
        }

        [Serializable]
        public struct RouteStepRow
        {
            public TickInputRow Input;
            public int Ticks, EndSurfaceId;

            internal static RouteStepRow From(RouteStep d) => new RouteStepRow {
                Input = TickInputRow.From(d.Input), Ticks = d.Ticks, EndSurfaceId = d.EndSurfaceId
            };

            internal RouteStep ToDto() => new RouteStep {
                Input = Input.ToDto(), Ticks = Ticks, EndSurfaceId = EndSurfaceId
            };
        }

        [Serializable]
        public struct SeamRow
        {
            public int MinZ, MaxZ, TopY, Clearance;

            internal static SeamRow From(Seam d) => new SeamRow {
                MinZ = d.MinZ, MaxZ = d.MaxZ, TopY = d.TopY, Clearance = d.Clearance
            };

            internal Seam ToDto() => new Seam {
                MinZ = MinZ, MaxZ = MaxZ, TopY = TopY, Clearance = Clearance
            };
        }

        [Serializable]
        public struct MotionSpecRow
        {
            public int HalfX, HalfZ, StandingHeight, SlidingHeight;
            public int WalkPixelsPerSecond, DepthPixelsPerSecond, SlidePixelsPerSecond;
            public int JumpSpeed, Gravity, ReleaseSpeed;
            public int CoyoteTicks, JumpBufferTicks, SlideBufferTicks;
            public int SlideTicks, InvulnerableTicks, SlideCooldownTicks, JumpCancelTicks;
            public int MaxAirJumps, DoubleJumpSpeed;

            internal static MotionSpecRow From(MotionSpec d) => new MotionSpecRow {
                HalfX = d.HalfX, HalfZ = d.HalfZ, StandingHeight = d.StandingHeight,
                SlidingHeight = d.SlidingHeight, WalkPixelsPerSecond = d.WalkPixelsPerSecond,
                DepthPixelsPerSecond = d.DepthPixelsPerSecond, SlidePixelsPerSecond = d.SlidePixelsPerSecond,
                JumpSpeed = d.JumpSpeed, Gravity = d.Gravity, ReleaseSpeed = d.ReleaseSpeed,
                CoyoteTicks = d.CoyoteTicks, JumpBufferTicks = d.JumpBufferTicks,
                SlideBufferTicks = d.SlideBufferTicks, SlideTicks = d.SlideTicks,
                InvulnerableTicks = d.InvulnerableTicks, SlideCooldownTicks = d.SlideCooldownTicks,
                JumpCancelTicks = d.JumpCancelTicks, MaxAirJumps = d.MaxAirJumps,
                DoubleJumpSpeed = d.DoubleJumpSpeed
            };

            internal MotionSpec ToDto() => new MotionSpec {
                HalfX = HalfX, HalfZ = HalfZ, StandingHeight = StandingHeight, SlidingHeight = SlidingHeight,
                WalkPixelsPerSecond = WalkPixelsPerSecond, DepthPixelsPerSecond = DepthPixelsPerSecond,
                SlidePixelsPerSecond = SlidePixelsPerSecond, JumpSpeed = JumpSpeed, Gravity = Gravity,
                ReleaseSpeed = ReleaseSpeed, CoyoteTicks = CoyoteTicks, JumpBufferTicks = JumpBufferTicks,
                SlideBufferTicks = SlideBufferTicks, SlideTicks = SlideTicks,
                InvulnerableTicks = InvulnerableTicks, SlideCooldownTicks = SlideCooldownTicks,
                JumpCancelTicks = JumpCancelTicks, MaxAirJumps = MaxAirJumps,
                DoubleJumpSpeed = DoubleJumpSpeed
            };
        }

        [Serializable]
        public sealed class WeaponSpecV4Row
        {
            public int WeaponId, Capacity;
            public int MeleeDamage, MeleeRange, MeleeIntervalTicks;
            public int MoveSpeedPct, SlideCooldownDelta, OverheatThreshold;
            public StatusKind BuffKind, DebuffKind;
            public int BuffDurationTicks, DebuffDurationTicks;

            internal static WeaponSpecV4Row From(WeaponSpecV4 d) => new WeaponSpecV4Row {
                WeaponId = d.WeaponId, Capacity = d.Capacity, MeleeDamage = d.MeleeDamage,
                MeleeRange = d.MeleeRange, MeleeIntervalTicks = d.MeleeIntervalTicks,
                MoveSpeedPct = d.MoveSpeedPct, SlideCooldownDelta = d.SlideCooldownDelta,
                OverheatThreshold = d.OverheatThreshold, BuffKind = d.BuffKind, DebuffKind = d.DebuffKind,
                BuffDurationTicks = d.BuffDurationTicks, DebuffDurationTicks = d.DebuffDurationTicks
            };

            internal WeaponSpecV4 ToDto() => new WeaponSpecV4 {
                WeaponId = WeaponId, Capacity = Capacity, MeleeDamage = MeleeDamage,
                MeleeRange = MeleeRange, MeleeIntervalTicks = MeleeIntervalTicks,
                MoveSpeedPct = MoveSpeedPct, SlideCooldownDelta = SlideCooldownDelta,
                OverheatThreshold = OverheatThreshold, BuffKind = BuffKind, DebuffKind = DebuffKind,
                BuffDurationTicks = BuffDurationTicks, DebuffDurationTicks = DebuffDurationTicks
            };
        }

        [Serializable]
        public struct EnemyMotionRow
        {
            public int EnemyId;
            public ActorKind Actor;
            public MotionSpecRow Motion;
            public bool CanJump, CanRide;

            internal static EnemyMotionRow From(EnemyMotion d) => new EnemyMotionRow {
                EnemyId = d.EnemyId, Actor = d.Actor, Motion = MotionSpecRow.From(d.Motion), CanJump = d.CanJump,
                CanRide = d.CanRide
            };

            internal EnemyMotion ToDto() => new EnemyMotion {
                EnemyId = EnemyId, Actor = Actor, Motion = Motion.ToDto(), CanJump = CanJump, CanRide = CanRide
            };
        }

        [Serializable]
        public struct AttackVolumeRow
        {
            public int AttackId, OwnerEnemyId;
            public ShapeKind Shape;
            public int Reach, HalfDepth, MinY, MaxY;
            public TrajectoryKind Trajectory;
            public bool Counterable;

            internal static AttackVolumeRow From(AttackVolume d) => new AttackVolumeRow {
                AttackId = d.AttackId, OwnerEnemyId = d.OwnerEnemyId, Shape = d.Shape, Reach = d.Reach,
                HalfDepth = d.HalfDepth, MinY = d.MinY, MaxY = d.MaxY, Trajectory = d.Trajectory,
                Counterable = d.Counterable
            };

            internal AttackVolume ToDto() => new AttackVolume {
                AttackId = AttackId, OwnerEnemyId = OwnerEnemyId, Shape = Shape, Reach = Reach,
                HalfDepth = HalfDepth, MinY = MinY, MaxY = MaxY, Trajectory = Trajectory,
                Counterable = Counterable
            };
        }

        [Serializable]
        public sealed class ChunkLayoutRow
        {
            public int ChunkId, Width;
            public WorldPointRow Origin;
            public SeamRow Left, Right;
            public SurfaceDefRow[] Surfaces;
            public AnchorRow[] Anchors;
            public MechanismDefRow[] Mechanisms;
            public MechanismLinkRow[] Links;
            public SpawnSlotRow[] Spawns;
            public ObjectiveTargetRow[] Targets;

            internal static ChunkLayoutRow From(ChunkLayout d) => new ChunkLayoutRow {
                ChunkId = d.ChunkId, Width = d.Width, Origin = WorldPointRow.From(d.Origin),
                Left = SeamRow.From(d.Left), Right = SeamRow.From(d.Right),
                Surfaces = d.Surfaces?.Select(SurfaceDefRow.From).ToArray(),
                Anchors = d.Anchors?.Select(AnchorRow.From).ToArray(),
                Mechanisms = d.Mechanisms?.Select(MechanismDefRow.From).ToArray(),
                Links = d.Links?.Select(MechanismLinkRow.From).ToArray(),
                Spawns = d.Spawns?.Select(SpawnSlotRow.From).ToArray(),
                Targets = d.Targets?.Select(ObjectiveTargetRow.From).ToArray()
            };

            internal ChunkLayout ToDto() => new ChunkLayout {
                ChunkId = ChunkId, Width = Width, Origin = Origin.ToDto(), Left = Left.ToDto(),
                Right = Right.ToDto(), Surfaces = Surfaces?.Select(a => a.ToDto()).ToArray(),
                Anchors = Anchors?.Select(a => a.ToDto()).ToArray(),
                Mechanisms = Mechanisms?.Select(a => a.ToDto()).ToArray(),
                Links = Links?.Select(a => a.ToDto()).ToArray(),
                Spawns = Spawns?.Select(a => a.ToDto()).ToArray(),
                Targets = Targets?.Select(a => a.ToDto()).ToArray()
            };
        }

        [Serializable]
        public sealed class RoomLayoutRow
        {
            public int RoomId, MapId;
            public AnchorRow Entry, Door;
            public AnchorRow[] Anchors;
            public SurfaceDefRow[] Surfaces;
            public NavigationEdgeRow[] Edges;
            public MechanismDefRow[] Mechanisms;
            public MechanismLinkRow[] Links;
            public ObjectiveDefRow Objective;
            public ObjectiveTargetRow[] Targets;
            public SpawnSlotRow[] Spawns;
            public DirectorDefRow Director;
            public RouteStepRow[] SafeRoute;

            internal static RoomLayoutRow From(RoomLayout d) => new RoomLayoutRow {
                RoomId = d.RoomId, MapId = d.MapId, Entry = AnchorRow.From(d.Entry),
                Door = AnchorRow.From(d.Door), Anchors = d.Anchors?.Select(AnchorRow.From).ToArray(),
                Surfaces = d.Surfaces?.Select(SurfaceDefRow.From).ToArray(),
                Edges = d.Edges?.Select(NavigationEdgeRow.From).ToArray(),
                Mechanisms = d.Mechanisms?.Select(MechanismDefRow.From).ToArray(),
                Links = d.Links?.Select(MechanismLinkRow.From).ToArray(),
                Objective = ObjectiveDefRow.From(d.Objective),
                Targets = d.Targets?.Select(ObjectiveTargetRow.From).ToArray(),
                Spawns = d.Spawns?.Select(SpawnSlotRow.From).ToArray(),
                Director = DirectorDefRow.From(d.Director),
                SafeRoute = d.SafeRoute?.Select(RouteStepRow.From).ToArray()
            };

            internal RoomLayout ToDto() => new RoomLayout {
                RoomId = RoomId, MapId = MapId, Entry = Entry.ToDto(), Door = Door.ToDto(),
                Anchors = Anchors?.Select(a => a.ToDto()).ToArray(),
                Surfaces = Surfaces?.Select(a => a.ToDto()).ToArray(),
                Edges = Edges?.Select(a => a.ToDto()).ToArray(),
                Mechanisms = Mechanisms?.Select(a => a.ToDto()).ToArray(),
                Links = Links?.Select(a => a.ToDto()).ToArray(), Objective = Objective.ToDto(),
                Targets = Targets?.Select(a => a.ToDto()).ToArray(),
                Spawns = Spawns?.Select(a => a.ToDto()).ToArray(), Director = Director.ToDto(),
                SafeRoute = SafeRoute?.Select(a => a.ToDto()).ToArray()
            };
        }
    }
}
