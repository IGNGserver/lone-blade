namespace Westward.Contracts
{
    public struct ShadowAnchor
    {
        public int SurfaceId; // 0: no receiving surface, never draw a full contact shadow
        public WorldPoint Point;
    }

    public struct BodyView
    {
        public EntityRef Entity;
        public WorldPoint Foot;
        public int SupportId, Height;
        public ShadowAnchor Shadow;
        public bool Sliding;
    }

    public struct ProjectileView
    {
        public EntityRef Entity, Source;
        public int ActivationId;
        public WorldPoint Previous, Position;
        public ShadowAnchor Shadow;
    }

    public enum AimMode : byte { None, Pointer, Forward, SameLane, Adjacent, Counter, Interaction, Melee }

    public struct AimSolution
    {
        public EntityRef Target, BlockedBy;
        public AimMode Mode;
        public WorldPoint Impact;
        public bool Aligned;
        public bool ManualLock;
    }

    // Optional V3 payload. The old Frame and its screen-space ActorView.Y keep
    // their meanings. Join by (RoomInstance, Kind, Id), never by array index.
    public sealed partial class Frame
    {
        public WorldFrame World;
    }

    // Owned by Sim until its next step. Only [0, Count) is current for each array.
    public sealed class WorldFrame
    {
        public int RoomInstance, TopologyVersion;
        public CameraState Camera;
        public BodyView[] Bodies;
        public int BodyCount;
        public SurfaceState[] Surfaces;
        public int SurfaceCount;
        public MechanismView[] Mechanisms;
        public int MechanismCount;
        public Threat[] Threats;
        public int ThreatCount;
        public ProjectileView[] Projectiles;
        public int ProjectileCount;
        public SpawnIntent[] Spawns;
        public int SpawnCount;
        public AimSolution Aim;
        public InteractionCandidate Interaction;
        public ObjectiveState Objective;
        public DefenseFlags Defenses;
        public int Combo, ComboTicks;
        public byte TutorialStep;
        public WorldPoint TutorialTarget;
    }
}
