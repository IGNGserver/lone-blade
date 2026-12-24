using System;
using System.Collections.Generic;
using Westward.Contracts;

namespace Westward.Sim
{
    // One instance per visit. M4 supplies the clock and a shared activation
    // allocator. Commands are absolute, ordered and never toggle a target.
    public sealed partial class Mechanisms : IMechanismStep
    {
        const int P = WorldUnits.Pixel;
        public const int MaxHops = 8, MaxLinks = 128, MaxNodes = 64;

        sealed class Node
        {
            public MechanismDef Def;
            public MechanismPhase Phase;
            public MechanismCommand Command;
            public int Until, Start, Progress, ReturnAt, Surface = -1;
            public bool Enabled, Locked, Occupied, Dirty;
            public EntityRef LastOccupant;
            public readonly HashSet<(EntityKind, int)> Pressure = new HashSet<(EntityKind, int)>();
            public readonly Dictionary<(EntityKind, int), int> PressureEdges = new Dictionary<(EntityKind, int), int>();
            public readonly Dictionary<(EntityKind, int), int> Hits = new Dictionary<(EntityKind, int), int>();
        }

        readonly Locomotion motion;
        readonly Func<int> allocate;
        readonly int room;
        readonly Node[] nodes;
        readonly MechanismLink[] links;
        readonly SurfaceState[] states;
        readonly bool[] broken;
        readonly List<MechanismCommand> pending = new List<MechanismCommand>();
        readonly HashSet<(int, int)> delivered = new HashSet<(int, int)>();
        readonly MechanismCommand[] winners;
        readonly Threat[] proposals;
        int tick = -1, firstTick, count, cursor;
        bool exitReady;

        public int TopologyVersion { get; private set; }
        public CollisionSnapshot Snapshot => new CollisionSnapshot(tick, TopologyVersion, states);
        public int PendingCount => pending.Count;
        public MechanismCommand Pending(int index) => pending[index];
        public int Remaining => count - cursor;
        public int Count => nodes.Length;

        public Mechanisms(int roomInstance, RoomBlueprint blueprint, Locomotion motion, Func<int> nextActivation)
        {
            if (roomInstance <= 0 || blueprint == null || blueprint.Mechanisms.Count > MaxNodes ||
                blueprint.Links.Count > MaxLinks) throw new ArgumentException(nameof(blueprint));
            this.motion = motion ?? throw new ArgumentNullException(nameof(motion));
            allocate = nextActivation ?? throw new ArgumentNullException(nameof(nextActivation));
            room = roomInstance;
            states = new SurfaceState[blueprint.Surfaces.Count];
            broken = new bool[states.Length];
            for (int i = 0; i < states.Length; i++)
            {
                var d = blueprint.Surfaces[i];
                if (d.Id <= 0 || d.Bounds.X0 >= d.Bounds.X1 || d.Bounds.Z0 >= d.Bounds.Z1 ||
                    d.Thickness < 0 || d.Kind > SurfaceKind.OneWay ||
                    d.Kind == SurfaceKind.Solid && d.Thickness == 0) throw new ArgumentException("surface");
                for (int j = 0; j < i; j++)
                    if (states[j].Definition.Id == d.Id) throw new ArgumentException("duplicate surface");
                states[i] = new SurfaceState { Enabled = true, Definition = d };
            }
            nodes = new Node[blueprint.Mechanisms.Count];
            winners = new MechanismCommand[nodes.Length];
            proposals = new Threat[nodes.Length];
            for (int i = 0; i < nodes.Length; i++)
            {
                var d = blueprint.Mechanisms[i];
                if (d.Id <= 0 || d.Kind == MechanismKind.None || d.Kind > MechanismKind.Winch ||
                    d.WarningTicks < 0 || d.ActiveTicks < 0 || d.CooldownTicks < 0 || d.PeriodTicks < 0 ||
                    d.Area.X0 > d.Area.X1 || d.Area.Z0 > d.Area.Z1) throw new ArgumentException("mechanism");
                Defaults(ref d);
                var node = nodes[i] = new Node { Def = d, Enabled = d.Enabled, Dirty = true };
                for (int j = 0; j < states.Length; j++)
                    if (states[j].Definition.Id == d.SurfaceId) node.Surface = j;
                if (node.Surface < 0 && (d.SurfaceId != 0 || MovesSurface(d.Kind)))
                    throw new ArgumentException("missing surface");
                for (int j = 0; j < i; j++)
                    if (nodes[j].Def.Id == d.Id || MovesSurface(d.Kind) && MovesSurface(nodes[j].Def.Kind) &&
                        node.Surface == nodes[j].Surface) throw new ArgumentException("duplicate actuator");
            }
            Array.Sort(nodes, (a, b) => a.Def.Id.CompareTo(b.Def.Id));
            links = new MechanismLink[blueprint.Links.Count];
            for (int i = 0; i < links.Length; i++)
            {
                var link = links[i] = blueprint.Links[i];
                if (link.Id <= 0 || Index(link.SensorId) < 0 || Index(link.TargetId) < 0 ||
                    link.DelayTicks < 0 || link.Sensor > SensorKind.Chain || link.Action > MechanismAction.Reset ||
                    link.Priority > CommandPriority.Explicit) throw new ArgumentException("link");
                for (int j = 0; j < i; j++)
                    if (links[j].Id == link.Id) throw new ArgumentException("duplicate link");
            }
            Array.Sort(links, (a, b) => a.Id.CompareTo(b.Id));
        }

        int Index(int id)
        {
            for (int i = 0; i < nodes.Length; i++) if (nodes[i].Def.Id == id) return i;
            return -1;
        }

        EntityRef Entity(int id) => new EntityRef { RoomInstance = room, Kind = EntityKind.Mechanism, Id = id };

        MechanismCommand Command(int target, EntityRef source, EntityRef instigator, int cause,
            MechanismAction action, CommandPriority priority, int delay, int hops)
        {
            int id = allocate();
            if (id <= 0) throw new InvalidOperationException("activation");
            return new MechanismCommand { ActivationId = id, CauseId = cause == 0 ? id : cause,
                EffectiveTick = checked(tick + delay), Hops = hops, Source = source, Target = Entity(target),
                Instigator = instigator, Action = action, Priority = priority };
        }

        int Validate(in MechanismCommand c)
        {
            int i = Index(c.Target.Id);
            if (i < 0 || c.Source.Id <= 0 || c.Instigator.Id <= 0 || c.ActivationId <= 0 || c.CauseId <= 0 || c.Hops < 0 || c.Hops > MaxHops ||
                c.Target.RoomInstance != room || c.Target.Kind != EntityKind.Mechanism ||
                c.Source.RoomInstance != room || c.Instigator.RoomInstance != room ||
                c.Source.Kind == EntityKind.None || c.Instigator.Kind == EntityKind.None ||
                c.Priority > CommandPriority.Explicit || c.Action > MechanismAction.Reset)
                throw new ArgumentException("invalid mechanism command");
            return i;
        }

        void Queue(in MechanismCommand c)
        {
            Validate(c);
            if (delivered.Contains((c.ActivationId, c.Target.Id))) return;
            if (c.EffectiveTick <= tick) throw new ArgumentException("commands must be deferred");
            foreach (var other in pending)
                if (other.ActivationId == c.ActivationId && other.Target.Id == c.Target.Id) return;
            pending.Add(c);
        }

        // Dispatch authored links in ID order. Hit/Interact on an unwired
        // actuator is a direct manual activation. Chain propagates at impact.
        public void Signal(int id, SensorKind sensor, EntityRef source, int cause = 0)
        {
            int i = Index(id);
            if (tick < 0 || i < 0 || source.RoomInstance != room || source.Id <= 0 ||
                source.Kind == EntityKind.None || cause < 0 || sensor >= SensorKind.Chain)
                throw new ArgumentException(nameof(sensor));
            var node = nodes[i];
            if (!node.Enabled && sensor != SensorKind.Hit && sensor != SensorKind.Interact) return;
            if (!Dispatch(node, sensor, source, source, cause, 0) &&
                (sensor == SensorKind.Hit || sensor == SensorKind.Interact))
                Queue(Command(id, source, source, cause, MechanismAction.Activate, CommandPriority.Explicit, 1, 0));
        }

        bool Dispatch(Node n, SensorKind sensor, EntityRef source, EntityRef instigator, int cause, int hops)
        {
            bool wired = false;
            if (hops > MaxHops) return false;
            foreach (var l in links)
            {
                if (l.SensorId != n.Def.Id || l.Sensor != sensor) continue;
                wired = true;
                var c = Command(l.TargetId, source, instigator, cause, l.Action, l.Priority,
                    Math.Max(1, l.DelayTicks), hops);
                cause = c.CauseId;
                Queue(c);
            }
            return wired;
        }

        void Offer(in MechanismCommand c)
        {
            int i = Validate(c);
            if (!delivered.Add((c.ActivationId, c.Target.Id)) || nodes[i].Command.ActivationId == c.ActivationId) return;
            if (c.Priority == CommandPriority.Pressure && nodes[i].Def.Kind == MechanismKind.Bridge &&
                (c.Action == MechanismAction.Hold || c.Action == MechanismAction.Release))
            {
                // Delayed leave and re-entry can coincide. The latest edge from
                // each plate wins regardless of delivery order.
                var n = nodes[i];
                var key = (c.Source.Kind, c.Source.Id);
                if (!n.PressureEdges.TryGetValue(key, out int last) || last < c.ActivationId)
                {
                    n.PressureEdges[key] = c.ActivationId;
                    if (c.Action == MechanismAction.Hold) n.Pressure.Add(key);
                    else n.Pressure.Remove(key);
                }
                else return;
            }
            ref var w = ref winners[i];
            if (w.ActivationId == 0 || c.Priority > w.Priority) w = c;
            else if (c.Priority == w.Priority)
            {
                bool locked = c.Action == MechanismAction.Lock;
                if (locked != (w.Action == MechanismAction.Lock))
                {
                    if (locked) w = c;
                }
                else if (c.Priority == CommandPriority.Pressure ? c.ActivationId > w.ActivationId :
                    c.ActivationId < w.ActivationId) w = c;
            }
        }

        public void BeginTick(int next, ReadOnlySpan<MechanismCommand> due, Span<SurfaceState> surfaces)
        {
            if (surfaces.Length < states.Length) throw new ArgumentException(nameof(surfaces));
            Advance(next, due, passengers.AsSpan(0, passengerCount));
            states.AsSpan().CopyTo(surfaces);
        }

        public void Advance(int next, ReadOnlySpan<MechanismCommand> due, ReadOnlySpan<BodyView> actors)
        {
            if (next < 0 || tick >= 0 && next != tick + 1 || Remaining != 0)
                throw new InvalidOperationException("advance once, after draining proposals");
            foreach (ref readonly var c in due)
            {
                Validate(c);
                if (c.EffectiveTick != next) throw new ArgumentException(nameof(due));
            }
            if (tick < 0) firstTick = next;
            tick = next;
            count = cursor = 0;
            // EffectiveTick is immutable. Old deliveries are refused above,
            // so duplicates only need a set for this step, even in endless rooms.
            delivered.Clear();
            Array.Clear(winners, 0, winners.Length);
            for (int j = 0; j < states.Length; j++)
            {
                states[j].PreviousOffset = states[j].Offset;
                if (!broken[j] || !states[j].Enabled) continue;
                states[j].Enabled = false;
                states[j].TopologyVersion = ++TopologyVersion;
            }
            foreach (ref readonly var c in due) Offer(c);
            int keep = 0;
            for (int j = 0; j < pending.Count; j++)
            {
                var c = pending[j];
                if (c.EffectiveTick == tick) Offer(c);
                else pending[keep++] = c;
            }
            pending.RemoveRange(keep, pending.Count - keep);
            foreach (var n in nodes)
            {
                var d = n.Def;
                if (!n.Enabled || exitReady && Danger(d.Kind) || d.PeriodTicks <= 0 || (tick - firstTick) % d.PeriodTicks != 0) continue;
                var e = Entity(d.Id);
                if (!Dispatch(n, SensorKind.Timer, e, e, 0, 0))
                    Offer(Command(d.Id, e, e, 0, MechanismAction.Activate, CommandPriority.Periodic, 0, 0));
            }
            for (int i = 0; i < nodes.Length; i++)
            {
                var n = nodes[i];
                n.Dirty = tick == firstTick;
                if (!MovesSurface(n.Def.Kind)) FinishPhase(n);
                if (winners[i].ActivationId != 0) Apply(n, winners[i]);
                if (MovesSurface(n.Def.Kind)) UpdateSurface(n, actors);
                else UpdatePhase(n);
            }
            foreach (var n in nodes)
                if (Danger(n.Def.Kind) && (n.Phase == MechanismPhase.Active || n.Phase == MechanismPhase.Warning))
                    PublishDanger(n);
        }

        public int Collect(in CollisionSnapshot world, ReadOnlySpan<MechanismCommand> requests, Span<Threat> output)
        {
            if (tick < 0 || world.Tick != tick || world.TopologyVersion != TopologyVersion)
                throw new ArgumentException(nameof(world));
            foreach (ref readonly var request in requests) Queue(request);
            int written = Math.Min(output.Length, Remaining);
            proposals.AsSpan(cursor, written).CopyTo(output);
            cursor += written;
            return written;
        }

        static void Change(Node n, MechanismPhase phase, int until = 0)
        {
            n.Dirty |= n.Phase != phase;
            n.Phase = phase;
            n.Until = until;
        }

        void Apply(Node n, MechanismCommand c)
        {
            var d = n.Def;
            if (exitReady && (Danger(d.Kind) || d.Kind == MechanismKind.Brick)) return;
            if (d.Kind == MechanismKind.Bridge)
            {
                BridgeCommand(n, c);
                return;
            }
            if (c.Action == MechanismAction.Disable || c.Action == MechanismAction.Release)
            {
                if (d.Kind == MechanismKind.Brick && n.Phase == MechanismPhase.Cooldown) return;
                n.Command = c;
                if (d.PeriodTicks > 0 && c.Action == MechanismAction.Disable)
                    Change(n, MechanismPhase.Cooldown, tick + d.PeriodTicks);
                else
                {
                    n.Enabled = c.Action != MechanismAction.Disable;
                    Change(n, MechanismPhase.Idle);
                }
                return;
            }
            if (c.Action == MechanismAction.Reset)
            {
                n.Enabled = true;
                n.Command = c;
                Change(n, d.Kind == MechanismKind.Brick ? MechanismPhase.Cooldown : MechanismPhase.Idle, tick);
                return;
            }
            if (n.Phase != MechanismPhase.Idle || !n.Enabled && c.Priority == CommandPriority.Periodic) return;
            n.Enabled = true;
            n.Command = c;
            n.Hits.Clear();
            if (!Danger(d.Kind) && (c.Action == MechanismAction.Hold || c.Action == MechanismAction.Lock))
            {
                Change(n, MechanismPhase.Held);
                return;
            }
            n.Start = checked(tick + d.WarningTicks);
            Change(n, MechanismPhase.Warning, n.Start);
        }

        void UpdatePhase(Node n)
        {
            if (n.Phase == MechanismPhase.Warning && tick >= n.Start)
            {
                Change(n, MechanismPhase.Active, checked(tick + n.Def.ActiveTicks));
                var c = n.Command;
                Dispatch(n, SensorKind.Chain, Entity(n.Def.Id), c.Instigator, c.CauseId, c.Hops + 1);
            }
        }

        void FinishPhase(Node n)
        {
            if (n.Phase == MechanismPhase.Cooldown && tick >= n.Until) Change(n, MechanismPhase.Idle);
            if (n.Phase == MechanismPhase.Active && tick >= n.Until)
            {
                if (n.Def.Kind == MechanismKind.Barrel || n.Def.Kind == MechanismKind.Brazier)
                    Change(n, MechanismPhase.Spent);
                else if (n.Def.CooldownTicks > 0)
                    Change(n, MechanismPhase.Cooldown, tick + n.Def.CooldownTicks);
                else Change(n, MechanismPhase.Idle);
            }
        }

        // Call after this tick's settlement. The next snapshot keeps traversal
        // live while blocking all periodic and manual sources of damage.
        public void OpenExit()
        {
            exitReady = true;
            count = cursor = 0;
            foreach (var n in nodes)
            {
                if (Danger(n.Def.Kind)) Change(n, MechanismPhase.Spent);
                if (n.Def.Kind == MechanismKind.Brick)
                {
                    n.Enabled = false;
                    if (states[n.Surface].Enabled) Change(n, MechanismPhase.Idle);
                    else Change(n, MechanismPhase.Cooldown, tick + 1);
                }
                if (n.Def.Kind == MechanismKind.Bridge)
                {
                    n.Locked = true;
                    n.ReturnAt = 0;
                    Change(n, MechanismPhase.Active);
                }
            }
        }

        public MechanismView View(int index, out bool changed)
        {
            var n = nodes[index];
            var d = n.Def;
            changed = n.Dirty;
            var position = d.Origin;
            if (n.Phase == MechanismPhase.Active && Projectile(d.Kind))
                position = Position(d, tick - n.Start + 1);
            if (n.Surface >= 0) position = Translate(position, states[n.Surface].Offset);
            if (n.Phase == MechanismPhase.Active && Projectile(d.Kind))
                for (int i = 0; i < count; i++)
                    if (proposals[i].Source.Id == d.Id && proposals[i].BlockedBy.Kind != EntityKind.None)
                        position = proposals[i].ClipPoint;
            int remaining = Math.Max(0, n.Until - tick);
            if (d.Kind == MechanismKind.Bridge)
                remaining = n.Phase == MechanismPhase.Returning ? n.Progress :
                    n.Phase == MechanismPhase.Active ? d.ActiveTicks - n.Progress : Math.Max(0, n.ReturnAt - tick);
            return new MechanismView { Entity = Entity(d.Id), SurfaceId = d.SurfaceId, Phase = n.Phase,
                Kind = d.Kind, Position = position, ActivationId = n.Command.ActivationId,
                RemainingTicks = remaining, Shadow = motion.Shadow(position, Snapshot) };
        }
    }
}
