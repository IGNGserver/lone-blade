using System;
using Westward.Contracts;

namespace Westward.Sim
{
    public sealed partial class CombatSim
    {
        int meleeReady;
        public int MeleeCooldownTicks => Math.Max(0, meleeReady - tick);

        bool InMeleeRange(Actor e)
        {
            if (e.Hp <= 0 || Math.Abs(e.Foot.X - player.Foot.X) > weapon.MeleeRange * P ||
                Math.Abs(e.Foot.Z - player.Foot.Z) > 11 * P ||
                Math.Abs(e.Foot.Y - player.Foot.Y) > 44 * P ||
                e.Foot.Y + e.Spec.StandingHeight < player.Foot.Y - 6 * P) return false;
            return !Blocked(Lift(player.Foot, 20 * P), Lift(e.Foot, 20 * P), out _);
        }

        Actor MeleeTarget(Actor preferred)
        {
            Actor result = null;
            long best = long.MaxValue;
            foreach (var e in enemies)
            {
                if (!InMeleeRange(e)) continue;
                if (e == preferred) return e;
                long distance = DistanceSquared(e.Foot, player.Foot);
                if (distance > best || distance == best && e.Id >= result.Id) continue;
                best = distance;
                result = e;
            }
            return result;
        }

        void ExecuteMeleeSlash(Actor primary, bool gold)
        {
            if (tick < meleeReady || primary == null) return;
            int facing = Math.Sign(primary.Foot.X - player.Foot.X);
            if (facing == 0) facing = player.Facing;
            player.Body.Facing = player.Facing = facing;
            player.SetPose(ActorPose.Strike, tick);
            meleeReady = tick + AttackInterval(true, false);
            int id = Activation(), count = 0;
            int power = weapon.MeleeDamage + round2.Rewards.Stats.Damage - rules.Start.Damage +
                2 * Status(player.Id, StatusKind.SharpEdge).Stacks;
            if (gold)
            {
                counterEnd = 0;
                Counters++;
                if (belt) RefundAmmo(2);
                power *= 2;
            }
            foreach (var e in enemies)
            {
                if ((e.Foot.X - player.Foot.X) * facing < -10 * P || !InMeleeRange(e)) continue;
                count++;
                int damage = power;
                if (ShieldUp(e) && (player.Foot.X - e.Foot.X) * e.Facing > 0)
                {
                    damage = (damage * 3 + 2) / 4;
                    e.Recovery = tick + 6;
                }
                HitActor(e, damage, id, gold, true, true);
            }
            Emit(Round2Events.MeleeSlash, player.Id, facing, id, count, (byte)(gold ? 1 : 0), EntityKind.Actor);
            if (gold && echo) Echo(primary, Lift(primary.Foot, 20 * P), id);
        }

        void HitActor(Actor target, int damage, int id, bool gold, bool melee, bool near)
        {
            damage = Incoming(target, damage);
            byte fatal = (byte)(damage >= target.Hp ? 2 : 0);
            if (gold)
                Emit(SimEventKind.CounterHit, player.Id, target.Id, counterAttack, damage, (byte)(fatal | 1),
                    EntityKind.Actor, EntityKind.Actor);
            else Emit(SimEventKind.ShotHit, target.Id, round2.Rewards.WeaponId, id, damage, fatal, EntityKind.Actor);
            Strike(target, damage, player.Entity, id);
            WeaponHit(target, melee, near);
        }

        void Echo(Actor target, WorldPoint impact, int id)
        {
            foreach (var other in enemies)
            {
                if (other == target || other.Hp <= 0 || Math.Abs(other.Foot.X - target.Foot.X) > 90 * P ||
                    Blocked(impact, Lift(other.Foot, 20 * P), out _)) continue;
                Strike(other, Incoming(other, round2.Rewards.EchoDamage), player.Entity, id);
                break;
            }
        }
    }
}
