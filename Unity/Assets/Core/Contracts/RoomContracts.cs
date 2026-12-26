using System;
using System.Collections.Generic;

namespace Westward.Contracts
{
    // Append-only stream numbers shared with Content.StreamId. Never draw from Cards on a retry.
    public enum RoomStream : uint { Layout = 1, Waves = 2, Cards = 3, Director = 4, Mechanisms = 5 }

    public enum TravelKind : byte { Walk, ChangeDepth, Drop, Jump, Bounce, Ride, Wait, DoubleJump }

    public struct NavigationEdge
    {
        public int Id, FromAnchor, ToAnchor, RequiredMechanism, Clearance, Ticks;
        public TravelKind Travel;
    }

    public struct RouteStep
    {
        public TickInput Input;
        public int Ticks, EndSurfaceId;
    }

    public struct Seam
    {
        public int MinZ, MaxZ, TopY, Clearance;
    }

    public sealed class ChunkLayout
    {
        public int ChunkId, Width;
        public WorldPoint Origin;
        public Seam Left, Right;
        public SurfaceDef[] Surfaces;
        public Anchor[] Anchors;
        public MechanismDef[] Mechanisms;
        public MechanismLink[] Links;
        public SpawnSlot[] Spawns;
        public ObjectiveTarget[] Targets;
    }

    public struct EnemyMotion
    {
        public int EnemyId;
        public ActorKind Actor;
        public MotionSpec Motion;
        public bool CanJump, CanRide;
    }

    public struct AttackVolume
    {
        public const int FirstNewAttackId = 100; // Boss keeps 4..8
        public int AttackId, OwnerEnemyId;
        public ShapeKind Shape;
        public int Reach, HalfDepth, MinY, MaxY;
        public TrajectoryKind Trajectory;
        public bool Counterable;
    }

    public sealed class Round2Book
    {
        public RoomLayout[] Rooms;
        public ChunkLayout[] Chunks;
        public EnemyMotion[] Enemies;
        public AttackVolume[] Attacks;
    }

    // Mutable authoring/planner DTO. M2 validates every row and owns the detached compiler copy.
    public sealed class RoomLayout
    {
        public int RoomId, MapId;
        public Anchor Entry, Door;
        public Anchor[] Anchors;
        public SurfaceDef[] Surfaces;
        public NavigationEdge[] Edges;
        public MechanismDef[] Mechanisms;
        public MechanismLink[] Links;
        public ObjectiveDef Objective;
        public ObjectiveTarget[] Targets;
        public SpawnSlot[] Spawns;
        public DirectorDef Director;
        public RouteStep[] SafeRoute;
    }

    // One immutable result of planning. No hit points, occupancy or clocks live here.
    public sealed class RoomBlueprint
    {
        public int RoomId { get; }
        public int MapId { get; }
        public Anchor Entry { get; }
        public Anchor Door { get; }
        public IReadOnlyList<Anchor> Anchors { get; }
        public IReadOnlyList<SurfaceDef> Surfaces { get; }
        public IReadOnlyList<NavigationEdge> Edges { get; }
        public IReadOnlyList<MechanismDef> Mechanisms { get; }
        public IReadOnlyList<MechanismLink> Links { get; }
        public ObjectiveDef Objective { get; }
        public IReadOnlyList<ObjectiveTarget> Targets { get; }
        public IReadOnlyList<SpawnSlot> Spawns { get; }
        public DirectorDef Director { get; }
        public IReadOnlyList<RouteStep> SafeRoute { get; }

        public RoomBlueprint(RoomLayout layout)
        {
            if (layout == null) throw new ArgumentNullException(nameof(layout));
            RoomId = layout.RoomId;
            MapId = layout.MapId;
            Entry = layout.Entry;
            Door = layout.Door;
            Objective = layout.Objective;
            Director = layout.Director;
            Anchors = Freeze(layout.Anchors, nameof(Anchors));
            Surfaces = Freeze(layout.Surfaces, nameof(Surfaces));
            Edges = Freeze(layout.Edges, nameof(Edges));
            Mechanisms = Freeze(layout.Mechanisms, nameof(Mechanisms));
            Links = Freeze(layout.Links, nameof(Links));
            Targets = Freeze(layout.Targets, nameof(Targets));
            Spawns = Freeze(layout.Spawns, nameof(Spawns));
            SafeRoute = Freeze(layout.SafeRoute, nameof(SafeRoute));
        }

        // Unmanaged excludes nested mutable reference fields from every copied row.
        IReadOnlyList<T> Freeze<T>(T[] items, string path) where T : unmanaged
        {
            if (items == null) throw new ArgumentException($"Room {RoomId}.{path} missing");
            return Array.AsReadOnly((T[])items.Clone());
        }
    }

    // Content -> composition root -> Sim. Open before entering the room, once per visit.
    public interface IRoomSource
    {
        RoomBlueprint Open(int roomId);
    }
}
