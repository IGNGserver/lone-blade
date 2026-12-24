using System;
using System.Collections.Generic;
using Westward.Contracts;

namespace Westward.Sim
{
    // Contract v0 has prop IDs but no placement rows. An authored layout can
    // supply these values without linking the simulator to a content compiler.
    public readonly struct Placement
    {
        public readonly int Id, X, Y;
        public readonly PropKind Kind;

        public Placement(int id, PropKind kind, int x, int y)
        {
            Id = id;
            Kind = kind;
            X = x;
            Y = y;
        }
    }

    internal sealed class Prop
    {
        public readonly int Id, X, Y;
        public readonly PropKind Kind;
        public PropState State;
        public int Durability, Until, Trigger;
        public bool Enabled = true;
        public bool Hittable => Enabled && Kind != PropKind.Medicine && Kind != PropKind.Ammo &&
            (State == PropState.Idle || State == PropState.Cracked);
        public readonly Dictionary<int, int> LastBurn = new Dictionary<int, int>();

        public Prop(Placement placement)
        {
            Id = placement.Id;
            X = placement.X;
            Y = placement.Y;
            Kind = placement.Kind;
            Durability = Kind == PropKind.Wood ? 3 : 1;
        }

        public PropView View(int tick) => new PropView {
            Id = Id, X = X, Y = Y, Kind = Kind, State = State,
            Durability = Durability, TicksRemaining = Math.Max(0, Until - tick)
        };
    }

    public sealed partial class CombatSim
    {
        // V1/V2 store screen feet. Only this compatibility path uses closed
        // wood boxes, screen rows and float movement. V3 injects Locomotion.
        static float Depth(float row) => row - WorldUnits.GroundScreenY;

        // Sweep each axis against the expanded wood boxes. One fixed-point unit
        // separates the foot from a closed face so sliding never enters the box.
        void Move(Actor actor, float dx, float dy)
        {
            const float step = 1f / WorldUnits.Pixel;
            float x = Math.Max(WorldUnits.MinX * step, Math.Min(WorldUnits.MaxX * step, actor.X + dx));
            float z = Math.Max(WorldUnits.MinZ * step, Math.Min(WorldUnits.MaxZ * step, Depth(actor.Y + dy)));
            foreach (var p in props)
            {
                if (p.Kind != PropKind.Wood || !p.Hittable || Math.Abs(Depth(actor.Y) - Depth(p.Y)) > 6) continue;
                if (actor.X < p.X - 22) x = Math.Min(x, p.X - 22 - step);
                if (actor.X > p.X + 22) x = Math.Max(x, p.X + 22 + step);
            }
            foreach (var p in props)
            {
                if (p.Kind != PropKind.Wood || !p.Hittable || Math.Abs(x - p.X) > 22) continue;
                if (actor.Y < p.Y - 6) z = Math.Min(z, Depth(p.Y) - 6 - step);
                if (actor.Y > p.Y + 6) z = Math.Max(z, Depth(p.Y) + 6 + step);
            }
            actor.X = x;
            actor.Y = WorldUnits.GroundScreenY + z;
        }

        static bool Clip(float origin, float delta, int center, int size, ref float enter, ref float leave)
        {
            if (delta == 0) return Math.Abs(origin - center) <= size;
            float a = (center - size - origin) / delta, b = (center + size - origin) / delta;
            enter = Math.Max(enter, Math.Min(a, b));
            leave = Math.Min(leave, Math.Max(a, b));
            return enter <= leave;
        }

        Prop Cover(float x, float y, float endX, float endY, bool movement = false)
        {
            Prop result = null;
            float first = 1;
            foreach (var p in props)
            {
                if (p.Kind != PropKind.Wood || !p.Hittable) continue;
                float enter = 0, leave = first;
                if (!Clip(x, endX - x, p.X, movement ? 22 : 16, ref enter, ref leave) ||
                    !Clip(Depth(y), endY - y, p.Y - WorldUnits.GroundScreenY, movement ? 6 : 4, ref enter, ref leave)) continue;
                first = enter;
                result = p;
            }
            return result;
        }

        bool ClearLine(Actor e, float x, float y) => Cover(e.X, y, x, y) == null;

        void StrikeScenery(Attack a, bool hitPlayer)
        {
            var e = a.Attacker;
            bool gun = a.Area.Kind == AttackKind.GunLine || a.Area.Kind == AttackKind.BossGun;
            foreach (var p in props)
            {
                if (!p.Hittable || p.Kind == PropKind.Wood || !a.Area.Contains(p.X, p.Y)) continue;
                if (gun && hitPlayer && (p.X - player.X) * e.Facing >= 0) continue;
                StrikeProp(p, e.Id, e.Facing);
            }
        }

        void StrikeProp(Prop p, int source, int facing)
        {
            if (!p.Hittable) return;
            if (p.Kind == PropKind.Wood)
            {
                p.State = --p.Durability == 0 ? PropState.Broken : PropState.Cracked;
                return;
            }
            bool fire = p.Kind == PropKind.Brazier;
            if (!fire && p.Kind != PropKind.Barrel) return;
            var area = fire ? new Footprint(AttackKind.BrazierBurn, p.X, facing, 64) :
                new Footprint(AttackKind.BarrelBlast, p.X - 60, 1, 120);
            int delay = fire ? 36 : 33;
            p.Trigger = source;
            p.State = fire ? PropState.Armed : PropState.Fuse;
            p.Until = tick + delay;
            attacks.Add(new Attack(++nextAttack, tick, delay, area, fire ? 8 : 20, source: p));
            Emit(SimEventKind.PropLit, p.Id, source, nextAttack, delay);
        }

        bool ResolveHazard(Attack a)
        {
            Prop p = a.Source;
            if (a.Impact == tick && p != null)
            {
                p.State = a.Burning ? PropState.Burning : PropState.Spent;
                p.Until = tick + (a.Burning ? 120 : 0);
                p.Durability = 0;
                Emit(SimEventKind.PropBurst, p.Id, p.Trigger, a.Id, p.Until - tick);
            }
            // The source is no longer hittable before any neighbours are
            // visited. Propagate the original trigger for damage ownership.
            int trigger = p?.Trigger ?? a.Owner;
            int bonus = wedge && trigger == player.Id ? 10 : 0;
            if (a.Burning)
            {
                if (tick >= p.Until) { p.State = PropState.Spent; return false; }
                Burn(a, player, 0);
                foreach (var e in enemies) Burn(a, e, bonus);
                if (tick == a.Impact) IgniteBarrels(a, trigger);
                return true;
            }
            bool blast = a.Area.Kind == AttackKind.BarrelBlast;
            if (a.Area.Contains(player.X, player.Y)) Hurt(a.Damage, a);
            foreach (var e in enemies)
                if (a.Area.Contains(e.X, e.Y)) DamageEnemy(e, blast ? 50 + bonus : e == boss ? 25 : 35, trigger);
            IgniteBarrels(a, trigger);
            if (!blast) return false;
            foreach (var other in props)
            {
                if (other.Kind != PropKind.Wood || !other.Hittable || !a.Area.Contains(other.X, other.Y))
                    continue;
                other.Durability = 0;
                other.State = PropState.Broken;
            }
            return false;
        }

        void IgniteBarrels(Attack a, int trigger)
        {
            foreach (var other in props)
                if (other.Kind == PropKind.Barrel && other.Hittable && a.Area.Contains(other.X, other.Y))
                    StrikeProp(other, trigger, 1);
        }

        void Burn(Attack a, Actor actor, int bonus)
        {
            var hits = a.Source.LastBurn;
            if (!a.Area.Contains(actor.X, actor.Y)) { hits.Remove(actor.Id); return; }
            if (hits.TryGetValue(actor.Id, out int last) && tick - last < 30) return;
            hits[actor.Id] = tick;
            if (actor == player) Hurt(a.Damage, a);
            else DamageEnemy(actor, a.Damage + bonus, a.Source.Trigger);
        }
    }

    public sealed partial class Mechanisms
    {
        static bool Projectile(MechanismKind k) => k == MechanismKind.ArrowWall || k == MechanismKind.Log ||
            k == MechanismKind.FallingFire || k == MechanismKind.FallingBrick;

        static bool Danger(MechanismKind k) =>
            Projectile(k) || k == MechanismKind.Barrel || k == MechanismKind.Brazier;

        // Zero durations select the plan defaults. Authored warnings may only
        // lengthen the safety window. Travel is total translation, in subpixels.
        static void Defaults(ref MechanismDef d)
        {
            int warning = 0, active = 1, cooldown = 0;
            switch (d.Kind)
            {
                case MechanismKind.Brick: warning = 30; active = 15; cooldown = 180; break;
                case MechanismKind.Bridge: active = 60; cooldown = 90; break;
                case MechanismKind.Barrel: warning = 33; break;
                case MechanismKind.Brazier: warning = 36; active = 120; break;
                case MechanismKind.Log:
                    warning = 42;
                    active = Math.Max(1, (int)Math.Ceiling(Math.Abs((long)d.Travel.X) * SimTime.Hz / (100d * P)));
                    break;
                case MechanismKind.FallingBrick: warning = 54; active = 24; break;
                case MechanismKind.ArrowWall: warning = 48; active = 30; break;
                case MechanismKind.FallingFire: warning = 84; active = 24; break;
            }
            if (Danger(d.Kind) && (d.Area.X0 >= d.Area.X1 || d.Area.Z0 >= d.Area.Z1))
                throw new ArgumentException("empty danger area");
            if ((d.Kind == MechanismKind.FallingBrick || d.Kind == MechanismKind.FallingFire) && d.Travel.Y >= 0 ||
                (d.Kind == MechanismKind.Log || d.Kind == MechanismKind.ArrowWall) && d.Travel.X == 0)
                throw new ArgumentException("invalid hazard path");
            d.WarningTicks = Math.Max(warning, d.WarningTicks);
            if (d.ActiveTicks == 0) d.ActiveTicks = active;
            if (d.CooldownTicks == 0) d.CooldownTicks = cooldown;
        }

        static WorldPoint Position(MechanismDef d, int age) =>
            Translate(d.Origin, Scale(d.Travel, age, d.ActiveTicks));

        static XZRect Translated(XZRect r, WorldPoint offset) => new XZRect {
            X0 = r.X0 + offset.X, X1 = r.X1 + offset.X, Z0 = r.Z0 + offset.Z, Z1 = r.Z1 + offset.Z
        };

        void PublishDanger(Node n)
        {
            var d = n.Def;
            var c = n.Command;
            bool warning = n.Phase == MechanismPhase.Warning;
            var offset = n.Surface < 0 ? default : states[n.Surface].Offset;
            var origin = Translate(d.Origin, offset);
            var t = new Threat {
                Source = Entity(d.Id), Instigator = c.Instigator, ActivationId = c.ActivationId, AttackId = d.AttackId,
                LockTick = c.EffectiveTick, StartTick = n.Start, EndTick = n.Start + d.ActiveTicks,
                Targets = TargetMask.Player | TargetMask.Enemies, SurfaceId = d.SurfaceId,
                Bounds = Translated(d.Area, offset), Facing = d.Travel.X < 0 ? -1 : 1,
                MinY = origin.Y, Damage = 10
            };
            switch (d.Kind)
            {
                case MechanismKind.Barrel:
                    t.Shape = ShapeKind.Barrel;
                    t.MaxY = t.MinY + 36*P;
                    t.Damage = 20;
                    t.Targets |= TargetMask.Props | TargetMask.Mechanisms;
                    break;
                case MechanismKind.Brazier:
                    t.Shape = ShapeKind.Brazier;
                    t.MaxY = t.MinY + 12*P;
                    t.Damage = 8;
                    t.ThrottleTicks = 30;
                    t.Targets |= TargetMask.Mechanisms;
                    break;
                case MechanismKind.Log:
                    t.Shape = ShapeKind.Log;
                    t.MaxY = t.MinY + 12*P;
                    break;
                case MechanismKind.ArrowWall:
                    t.Shape = ShapeKind.Arrow;
                    t.MinY -= 2*P;
                    t.MaxY = t.MinY + 4*P;
                    break;
                default:
                    t.Shape = ShapeKind.FallingColumn;
                    t.MaxY = t.MinY + 10*P;
                    break;
            }
            if (Projectile(d.Kind))
            {
                int age = warning ? 0 : tick - n.Start;
                var step = Scale(d.Travel, age, d.ActiveTicks);
                t.Bounds = Translated(t.Bounds, step);
                t.MinY += step.Y;
                t.MaxY += step.Y;
                bool falling = t.Shape == ShapeKind.FallingColumn;
                t.Path.Kind = falling ? TrajectoryKind.Falling : TrajectoryKind.Segment;
                if (t.Shape == ShapeKind.Log) origin.Y += 6*P;
                t.Path.Start = Translate(origin, step);
                t.Path.End = Translate(origin, warning ? d.Travel : Scale(d.Travel, age+1, d.ActiveTicks));
                var block = motion.Trace(t.Path.Start, t.Path.End, room, Snapshot, !warning);
                if (block.Reason == HitReason.Blocked)
                {
                    t.BlockedBy = block.BlockedBy;
                    t.ClipPoint = block.Impact;
                    if (!warning) n.Until = tick + 1;
                }
                if (!warning && (t.Path.End.X < WorldUnits.MinX || t.Path.End.X > WorldUnits.MaxX ||
                    t.Path.End.Z < WorldUnits.MinZ || t.Path.End.Z > WorldUnits.MaxZ)) n.Until = tick + 1;
                if (!warning) t.EndTick = n.Until;
            }
            else
            {
                t.Path.Start = origin;
                t.Path.Start.Y += P;
                if (!warning && tick == n.Start) Ignite(n, t);
            }
            proposals[count++] = t;
        }

        void Ignite(Node source, in Threat t)
        {
            var c = source.Command;
            if (c.Hops >= MaxHops) return;
            foreach (var target in nodes)
            {
                if (source == target || !target.Enabled || target.Def.Kind != MechanismKind.Barrel ||
                    target.Phase != MechanismPhase.Idle) continue;
                bool linked = false;
                foreach (var link in links)
                    if (link.SensorId == source.Def.Id && link.Sensor == SensorKind.Chain &&
                        link.TargetId == target.Def.Id) linked = true;
                if (linked) continue;
                var foot = target.Def.Origin;
                if (target.Surface >= 0) foot = Translate(foot, states[target.Surface].Offset);
                var q = new HitQuery { Threat = t, Target = Entity(target.Def.Id), TargetGroup = TargetMask.Mechanisms,
                    Foot = foot, PreviousFoot = foot, Height = 20*P };
                if (motion.Space.Query(q, Snapshot).Reason == HitReason.Hit)
                    Queue(Command(target.Def.Id, t.Source, c.Instigator, c.CauseId, MechanismAction.Activate,
                        CommandPriority.Periodic, 1, c.Hops + 1));
            }
        }

        // M4 calls this in time/activation order once it has selected a target.
        // Querying for prediction never touches the per-activation throttle.
        public bool TryDamage(in HitQuery query, out DamageRequest damage, out HitResult hit)
        {
            damage = default;
            hit = default;
            var target = query.Target;
            var t = query.Threat;
            if (exitReady || target.RoomInstance != room || target.Id <= 0 ||
                t.Source.RoomInstance != room || t.Source.Kind != EntityKind.Mechanism) return false;
            bool legal = target.Kind == EntityKind.Actor &&
                (query.TargetGroup == TargetMask.Player || query.TargetGroup == TargetMask.Enemies) ||
                target.Kind == EntityKind.Prop && query.TargetGroup == TargetMask.Props ||
                target.Kind == EntityKind.Mechanism && query.TargetGroup == TargetMask.Mechanisms &&
                target.Id != t.Source.Id;
            if (!legal) return false;
            int index = Index(t.Source.Id);
            if (index < 0) return false;
            var n = nodes[index];
            if (n.Phase != MechanismPhase.Active || n.Command.ActivationId != t.ActivationId) return false;
            // Bind to the current snapshot even if a consumer retained a warning.
            int i = 0;
            while (i < count && proposals[i].Source.Id != t.Source.Id) i++;
            if (i == count) return false;
            var current = query;
            t = current.Threat = proposals[i];
            hit = motion.Space.Query(current, Snapshot);
            if (hit.Reason != HitReason.Hit) return false;
            var key = (target.Kind, target.Id);
            if (n.Hits.TryGetValue(key, out int last) &&
                (t.ThrottleTicks == 0 || tick - last < t.ThrottleTicks)) return false;
            n.Hits[key] = tick;
            damage = new DamageRequest { Source = t.Source, Target = target, Instigator = t.Instigator,
                ActivationId = t.ActivationId, Impact = hit.Impact,
                Amount = t.Shape == ShapeKind.Barrel && query.TargetGroup == TargetMask.Enemies ? 50 : t.Damage };
            return true;
        }
    }
}
