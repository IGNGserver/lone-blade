using System;
using Westward.Contracts;

namespace Westward.Sim
{
    // The view and the resolver share this immutable footprint. X is measured
    // from the near edge in travel direction, even for a left-facing strike.
    public readonly struct Footprint
    {
        public readonly AttackKind Kind;
        public readonly FootRect Bounds;
        public readonly int Facing;
        readonly float depthCenter, depthRadius;

        public Footprint(AttackKind kind, float origin, int facing, float reach,
            float y = 306, float halfDepth = 0)
        {
            if (facing != 1 && facing != -1) throw new ArgumentOutOfRangeException(nameof(facing));
            Kind = kind;
            Facing = facing;
            depthCenter = y;
            depthRadius = halfDepth;
            float end = origin + facing * reach;
            Bounds = new FootRect {
                X0 = Math.Min(origin, end), X1 = Math.Max(origin, end),
                Y0 = halfDepth == 0 ? 293 : Math.Max(293, y - halfDepth),
                Y1 = halfDepth == 0 ? 319 : Math.Min(319, y + halfDepth)
            };
        }

        public bool Contains(float x, float y)
        {
            if (y < 293 || y > 318 || (depthRadius > 0 && Math.Abs(y - depthCenter) >= depthRadius))
                return false;
            // A line that reaches the street boundary also threatens feet on
            // that boundary. Walking into the wall is not an escape lane.
            if ((Kind == AttackKind.GunLine || Kind == AttackKind.BossGun) &&
                ((x == 25 && Bounds.X0 == 25) || (x == 615 && Bounds.X1 == 615))) return true;
            return Facing > 0 ? x >= Bounds.X0 && x < Bounds.X1 : x <= Bounds.X1 && x > Bounds.X0;
        }
    }

    internal sealed class Attack
    {
        public readonly int Id, Owner, Start, Impact, Damage;
        public readonly Footprint Area;
        public readonly Prop Source, Blocker;
        public readonly Actor Attacker;
        public int Departure = int.MinValue;
        public bool RolledOut, Done, InsideBeforeMove;
        public bool Direct => Attacker != null && Area.Kind != AttackKind.FallingFire;
        public bool Burning => Area.Kind == AttackKind.BrazierBurn;

        public Attack(int id, int start, int delay, Footprint area, int damage,
            Actor attacker = null, Prop source = null, Prop blocker = null)
        {
            Id = id;
            Start = start;
            Impact = start + delay;
            Area = area;
            Damage = damage;
            Attacker = attacker;
            Source = source;
            Blocker = blocker;
            Owner = attacker?.Id ?? source?.Id ?? 0;
        }

        public AttackView View(int tick) => new AttackView {
            Id = Id, OwnerId = Owner, Kind = Area.Kind, Bounds = Area.Bounds,
            LockTicks = Impact - Start, TicksToResolve = Math.Max(0, Impact - tick),
            Stage = (byte)(tick < Impact ? 0 : 1), Flags = (byte)(Direct ? 3 : 6)
        };
    }

    internal sealed class Actor
    {
        public int Id, Hp, MaxHp, Facing, Ready, Recovery, Blocked, Rejected, Reposition;
        public float X, Y;
        public int RemainderX, RemainderY;
        public EnemyDef Def;
        public BodyState Body;
        public WorldPoint Before;
        public MotionMemory Memory;
        public ActiveStatus[] Statuses;
        public MotionSpec Spec;
        public EnemyMotion Ability;
        public NavigationState Navigation;
        public int Booking, TurnAt;
        public bool Critical;
        public WorldPoint Foot => Body.Foot;
        public EntityRef Entity => Body.Entity;
        public Attack Locked;
        public ActorPose Pose;
        public int PoseStart;

        public void SetPose(ActorPose pose, int tick)
        {
            if (Pose == pose) return;
            Pose = pose;
            PoseStart = tick;
        }

        public ActorView View(int tick, int flags) => new ActorView {
            Id = Id, Kind = Def == null ? ActorKind.Player : Ability.EnemyId != 0 ? Ability.Actor : (ActorKind)((int)Def.Kind + 1),
            X = X, Y = Y, Hp = Hp, MaxHp = MaxHp, Pose = Pose,
            Facing = Facing, PoseAgeTicks = tick - PoseStart, Flags = (byte)flags
        };
    }
}
