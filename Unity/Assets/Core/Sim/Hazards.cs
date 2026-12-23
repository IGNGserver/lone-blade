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
        // Sweep each axis against the expanded wood boxes. One fixed-point unit
        // separates the foot from a closed face so sliding never enters the box.
        void Move(Actor actor, float dx, float dy)
        {
            const float step = 1 / 256f;
            float x = Math.Max(25, Math.Min(615, actor.X + dx));
            float y = Math.Max(293, Math.Min(318, actor.Y + dy));
            foreach (var p in props)
            {
                if (p.Kind != PropKind.Wood || !p.Hittable || Math.Abs(actor.Y - p.Y) > 6) continue;
                if (actor.X < p.X - 22) x = Math.Min(x, p.X - 22 - step);
                if (actor.X > p.X + 22) x = Math.Max(x, p.X + 22 + step);
            }
            foreach (var p in props)
            {
                if (p.Kind != PropKind.Wood || !p.Hittable || Math.Abs(x - p.X) > 22) continue;
                if (actor.Y < p.Y - 6) y = Math.Min(y, p.Y - 6 - step);
                if (actor.Y > p.Y + 6) y = Math.Max(y, p.Y + 6 + step);
            }
            actor.X = x;
            actor.Y = y;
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
                    !Clip(y, endY - y, p.Y, movement ? 6 : 4, ref enter, ref leave)) continue;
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
}
