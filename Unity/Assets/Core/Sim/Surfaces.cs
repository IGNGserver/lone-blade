using System;
using Westward.Contracts;

namespace Westward.Sim
{
    public sealed partial class Mechanisms
    {
        BodyView[] passengers = Array.Empty<BodyView>();
        int passengerCount;

        static bool MovesSurface(MechanismKind kind) =>
            kind == MechanismKind.Bridge || kind == MechanismKind.Brick;

        static WorldPoint Translate(WorldPoint a, WorldPoint b) =>
            new WorldPoint { X = a.X + b.X, Z = a.Z + b.Z, Y = a.Y + b.Y };

        static WorldPoint Scale(WorldPoint travel, int steps, int duration) => new WorldPoint {
            X = (int)((long)travel.X * steps / duration),
            Z = (int)((long)travel.Z * steps / duration),
            Y = (int)((long)travel.Y * steps / duration)
        };

        // M4 calls this after settling a destructible prop. Existing shots
        // continue to see the old cover until the next BeginTick.
        public void BreakCover(int surfaceId)
        {
            foreach (var n in nodes)
                if (MovesSurface(n.Def.Kind) && n.Def.SurfaceId == surfaceId)
                    throw new ArgumentException("use a mechanism command for an actuator");
            for (int i = 0; i < states.Length; i++)
            {
                if (states[i].Definition.Id != surfaceId || !states[i].Definition.BlocksShots) continue;
                broken[i] = true;
                return;
            }
            throw new ArgumentException(nameof(surfaceId));
        }

        bool On(Node n, int support, WorldPoint p)
        {
            if (support == 0 || n.Def.SurfaceId != 0 && n.Def.SurfaceId != support) return false;
            var r = n.Def.Area;
            if (n.Surface >= 0)
            {
                var s = states[n.Surface];
                if (!s.Enabled || s.Definition.TopY + s.Offset.Y != p.Y) return false;
                p.X -= s.Offset.X;
                p.Z -= s.Offset.Z;
                if (r.X0 == r.X1 && r.Z0 == r.Z1) r = s.Definition.Bounds;
            }
            return p.X >= r.X0 && p.X < r.X1 && p.Z >= r.Z0 && p.Z < r.Z1;
        }

        // Snapshot the complete live set once, not a series of per-body toggles.
        // A passenger that dies later must be omitted from Advance's actor span.
        public void Observe(ReadOnlySpan<BodyView> actors)
        {
            if (tick < 0) throw new InvalidOperationException();
            if (passengers.Length < actors.Length) passengers = new BodyView[actors.Length];
            actors.CopyTo(passengers);
            passengerCount = actors.Length;
            foreach (var n in nodes)
            {
                if (!n.Enabled) continue;
                EntityRef first = default;
                foreach (ref readonly var a in actors)
                {
                    if (a.Entity.RoomInstance != room || a.Entity.Kind != EntityKind.Actor ||
                        !On(n, a.SupportId, a.Foot)) continue;
                    if (first.Id == 0 || a.Entity.Id < first.Id) first = a.Entity;
                }
                bool occupied = first.Id != 0;
                if (occupied) n.LastOccupant = first;
                if (occupied == n.Occupied) continue;
                n.Occupied = occupied;
                var e = Entity(n.Def.Id);
                Dispatch(n, occupied ? SensorKind.Enter : SensorKind.Leave, e, n.LastOccupant, 0, 0);
                if (occupied)
                {
                    Dispatch(n, SensorKind.Occupied, e, first, 0, 0);
                    if (n.Def.Kind == MechanismKind.Brick && n.Phase == MechanismPhase.Idle)
                        Queue(Command(n.Def.Id, e, first, 0, MechanismAction.Activate, CommandPriority.Pressure, 1, 0));
                }
                if (n.Def.Kind == MechanismKind.Plate)
                    Change(n, occupied ? MechanismPhase.Held : MechanismPhase.Idle);
            }
        }

        public bool InMud(in BodyState body)
        {
            foreach (var n in nodes)
                if (n.Def.Kind == MechanismKind.Mud && FieldActive(n) && On(n, body.SupportId, body.Foot)) return true;
            return false;
        }

        static bool FieldActive(Node n) => n.Enabled && (n.Phase == MechanismPhase.Active ||
            n.Phase == MechanismPhase.Held || n.Phase == MechanismPhase.Idle && n.Def.PeriodTicks == 0);

        public int AssistRange(in BodyState body, int normal)
        {
            foreach (var n in nodes)
                if (n.Def.Kind == MechanismKind.Smoke && FieldActive(n) && On(n, body.SupportId, body.Foot))
                    return normal / 2;
            return normal;
        }

        // Apply only to the landing result, before M4 reads action state.
        // The spring supplies next tick's velocity. It cannot grant a second jump.
        public bool Bounce(ref MotionResult result)
        {
            if ((result.Contacts & Contacts.Landed) == 0 || result.Body.SupportId == 0) return false;
            foreach (var n in nodes)
            {
                if (n.Def.Kind != MechanismKind.Spring || !FieldActive(n) ||
                    !On(n, result.Body.SupportId, result.Body.Foot)) continue;
                ref var b = ref result.Body;
                b.SupportId = b.StableTicks = b.SlideTicks = b.SlideBufferTicks = b.JumpBufferTicks = b.CoyoteTicks = 0;
                b.JumpReleased = true;
                b.Velocity.Y = n.Def.Travel.Y > 0 ? n.Def.Travel.Y : 1920;
                result.Contacts |= Contacts.Launched | Contacts.LeftSupport;
                Dispatch(n, SensorKind.Enter, Entity(n.Def.Id), b.Entity, 0, 0);
                return true;
            }
            return false;
        }

        void BridgeCommand(Node n, MechanismCommand c)
        {
            if (exitReady || n.Locked && c.Priority != CommandPriority.Explicit) return;
            if (c.Priority != CommandPriority.Explicit && n.Pressure.Count > 0)
                c.Action = MechanismAction.Hold;
            else if (c.Priority == CommandPriority.Pressure && c.Action == MechanismAction.Hold)
                c.Action = MechanismAction.Release;
            n.Command = c;
            switch (c.Action)
            {
                case MechanismAction.Disable:
                case MechanismAction.Reset:
                    n.Locked = false;
                    n.ReturnAt = 0;
                    Change(n, MechanismPhase.Returning);
                    break;
                case MechanismAction.Release:
                    n.Locked = false;
                    n.ReturnAt = tick + n.Def.CooldownTicks;
                    break;
                default:
                    n.Enabled = true;
                    n.Locked = c.Action == MechanismAction.Lock;
                    n.ReturnAt = 0;
                    if (n.Progress < n.Def.ActiveTicks) Change(n, MechanismPhase.Active);
                    else Change(n, MechanismPhase.Held);
                    break;
            }
        }

        void Commit(Node n, SurfaceState next)
        {
            next.TopologyVersion = ++TopologyVersion;
            states[n.Surface] = next;
        }

        void UpdateSurface(Node n, ReadOnlySpan<BodyView> actors)
        {
            var next = states[n.Surface];
            var d = n.Def;
            if (d.Kind == MechanismKind.Brick)
            {
                if (n.Phase == MechanismPhase.Warning && tick >= n.Start)
                    Change(n, MechanismPhase.Active, tick + d.ActiveTicks);
                if (n.Phase == MechanismPhase.Active && tick >= n.Until)
                {
                    next.Enabled = false;
                    Commit(n, next);
                    Change(n, MechanismPhase.Cooldown, tick + d.CooldownTicks);
                    var c = n.Command;
                    Dispatch(n, SensorKind.Chain, Entity(d.Id), c.Instigator, c.CauseId, c.Hops + 1);
                }
                if (n.Phase == MechanismPhase.Cooldown && tick >= n.Until)
                {
                    if (next.Enabled) { Change(n, MechanismPhase.Idle); return; }
                    next.Enabled = true;
                    if (!motion.CanMove(next, actors, MotionSpec.Player, Snapshot)) return;
                    Commit(n, next);
                    Change(n, MechanismPhase.Idle);
                }
                return;
            }

            if (n.ReturnAt != 0 && tick >= n.ReturnAt && !n.Locked)
            {
                n.ReturnAt = 0;
                Change(n, MechanismPhase.Returning);
            }
            bool forward = n.Phase == MechanismPhase.Active;
            if (!forward && n.Phase != MechanismPhase.Returning) return;
            int progress = Math.Max(0, Math.Min(d.ActiveTicks, n.Progress + (forward ? 1 : -1)));
            next.Offset = Scale(d.Travel, progress, d.ActiveTicks);
            if (progress != n.Progress)
            {
                if (!motion.CanMove(next, actors, MotionSpec.Player, Snapshot)) return;
                n.Progress = progress;
                Commit(n, next);
            }
            if (progress == 0) Change(n, MechanismPhase.Idle);
            else if (progress == d.ActiveTicks)
            {
                Change(n, MechanismPhase.Held);
                var c = n.Command;
                if (c.Action == MechanismAction.Activate && !n.Locked) n.ReturnAt = tick + d.CooldownTicks;
                if (c.ActivationId != 0 && !exitReady)
                    Dispatch(n, SensorKind.Chain, Entity(d.Id), c.Instigator, c.CauseId, c.Hops + 1);
            }
        }
    }
}
