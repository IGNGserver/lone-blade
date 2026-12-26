using System;

namespace Westward.Contracts
{
    // All world coordinates, bounds and displacements are integer subpixels.
    // Only screen points and input axes are floats. No physics or rounding here.
    public static class WorldUnits
    {
        public const int Pixel = 256, GroundScreenY = 306;
        public const int MinX = 25 * Pixel, MaxX = 615 * Pixel;
        public const int MinZ = -13 * Pixel, MaxZ = 12 * Pixel;
    }

    public struct WorldPoint
    {
        public int X, Z, Y; // X right, Z near, Y absolute foot height (up).
    }

    public struct XZRect
    {
        public int X0, Z0, X1, Z1; // [min,max), except attacks sealed at the world edge
    }

    public struct Anchor
    {
        public int Id, SurfaceId;
        public WorldPoint Foot;
    }

    public enum SurfaceKind : byte { Solid, OneWay }

    public struct SurfaceDef
    {
        public int Id, MechanismId;
        public XZRect Bounds;
        public int TopY, Thickness;
        public SurfaceKind Kind;
        public bool BlocksShots;
    }

    public struct SurfaceState
    {
        public SurfaceDef Definition;
        public WorldPoint PreviousOffset, Offset; // translations relative to Definition
        public bool Enabled;
        public int TopologyVersion;
    }

    // Borrowed for a single query. The caller slices the live prefix, never capacity.
    public readonly ref struct CollisionSnapshot
    {
        public readonly int Tick, TopologyVersion;
        public readonly ReadOnlySpan<SurfaceState> Surfaces;

        public CollisionSnapshot(int tick, int topologyVersion, ReadOnlySpan<SurfaceState> surfaces)
        {
            Tick = tick;
            TopologyVersion = topologyVersion;
            Surfaces = surfaces;
        }
    }

    public struct MotionSpec
    {
        public int HalfX, HalfZ, StandingHeight, SlidingHeight;
        public int WalkPixelsPerSecond, DepthPixelsPerSecond, SlidePixelsPerSecond;
        public int JumpSpeed, Gravity, ReleaseSpeed; // subpixels per tick, gravity per tick squared
        public int CoyoteTicks, JumpBufferTicks, SlideBufferTicks;
        public int SlideTicks, InvulnerableTicks, SlideCooldownTicks, JumpCancelTicks;
        public int MaxAirJumps, DoubleJumpSpeed;

        public static MotionSpec Player => new MotionSpec {
            HalfX = 5 * WorldUnits.Pixel, HalfZ = 2 * WorldUnits.Pixel,
            StandingHeight = 42 * WorldUnits.Pixel, SlidingHeight = 20 * WorldUnits.Pixel,
            WalkPixelsPerSecond = 125, DepthPixelsPerSecond = 58, SlidePixelsPerSecond = 345,
            JumpSpeed = 1536, Gravity = -80, ReleaseSpeed = 768,
            CoyoteTicks = 6, JumpBufferTicks = 7, SlideBufferTicks = 6,
            SlideTicks = 16, InvulnerableTicks = 12, SlideCooldownTicks = 81, JumpCancelTicks = 6
        };

        public static MotionSpec PlayerRound3 => new MotionSpec {
            HalfX = 5 * WorldUnits.Pixel, HalfZ = 2 * WorldUnits.Pixel,
            StandingHeight = 42 * WorldUnits.Pixel, SlidingHeight = 20 * WorldUnits.Pixel,
            WalkPixelsPerSecond = 125, DepthPixelsPerSecond = 58, SlidePixelsPerSecond = 345,
            JumpSpeed = 1536, Gravity = -80, ReleaseSpeed = 768,
            CoyoteTicks = 6, JumpBufferTicks = 7, SlideBufferTicks = 6,
            SlideTicks = 16, InvulnerableTicks = 12, SlideCooldownTicks = 81, JumpCancelTicks = 6,
            MaxAirJumps = 1, DoubleJumpSpeed = 1408
        };
    }

    public struct BodyState
    {
        public EntityRef Entity;
        public WorldPoint Foot, Velocity, Remainder;
        public int Facing, SupportId, StableTicks;
        public Anchor SafeAnchor;
        public int CoyoteTicks, JumpBufferTicks, SlideBufferTicks, SlideTicks, SlideCooldownTicks;
        public bool JumpReleased;
        public int AirJumpsRemaining;
    }

    [Flags]
    public enum Contacts
    {
        None = 0, Landed = 1, LeftSupport = 2, Ceiling = 4, Side = 8, OutOfBounds = 16, Launched = 32, AirJumped = 64
    }

    public struct MotionResult
    {
        public BodyState Body;
        public WorldPoint Displacement;
        public Contacts Contacts;
        public int ContactSurfaceId, LandingSpeed;
    }

    public struct CameraState { public int X, Lift; }
    public struct ScreenPoint { public float X, FootY; }

    public enum TrajectoryKind : byte { Stationary, Segment, Ballistic, Falling }

    public struct Trajectory
    {
        public TrajectoryKind Kind;
        public WorldPoint Start, End, Velocity;
        public int Gravity;
    }

    [Flags]
    public enum TargetMask { None = 0, Player = 1, Enemies = 2, Props = 4, Mechanisms = 8, Objectives = 16 }

    // Published lock and authoritative hit volume. Never infer it from a projected FootRect.
    public struct Threat
    {
        public int ActivationId, AttackId, LockTick, StartTick, EndTick; // active [StartTick,EndTick)
        public EntityRef Source, Instigator;
        public ShapeKind Shape;
        public XZRect Bounds;
        public int MinY, MaxY, Facing, SurfaceId;
        public Trajectory Path;
        public EntityRef BlockedBy;
        public WorldPoint ClipPoint;
        public TargetMask Targets;
        public bool Counterable;
        public int Damage, ThrottleTicks; // 0 = once per activation and target
    }

    public struct HitQuery
    {
        public Threat Threat;
        public EntityRef Target;
        public TargetMask TargetGroup;
        public WorldPoint PreviousFoot, Foot;
        public int Height;
    }

    public enum HitReason : byte { None, Hit, Inactive, OutsideX, OutsideZ, OutsideY, Blocked }
    public struct HitResult
    {
        public HitReason Reason;
        public EntityRef BlockedBy;
        public int TimeNumerator, TimeDenominator; // tick fraction for sweep ordering, 0/0 if no contact
        public WorldPoint Impact, ExitDirection;
    }

    // M1 implements the same pure queries for M2 route evidence, M3 surfaces and M4 combat.
    public interface ISpatialQueries
    {
        MotionResult StepBody(in MotionSpec spec, in BodyState body, in TickInput intent, in CollisionSnapshot world);
        HitResult Query(in HitQuery query, in CollisionSnapshot world);
        ScreenPoint Project(in WorldPoint point, in CameraState camera);
    }
}
