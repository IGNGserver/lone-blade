using System;
using Westward.Contracts;

namespace Westward.Sim
{
    public sealed partial class CombatSim
    {
        const int StatusCount = (int)StatusKind.Overheat + 1;
        WeaponSpecV4 weapon;
        WeaponDef gun;
        int heat, chainUntil, farShots;

        public int MagazineCapacity => weapon?.Capacity ?? Capacity;
        public int ActiveBuffs => Mask(true);
        public int ActiveDebuffs => Mask(false);

        void Equip()
        {
            int id = round2.Rewards.WeaponId;
            weapon = Array.Find(rules.Round3.Weapons, w => w.WeaponId == id);
            gun = Array.Find(rules.Weapons, w => w.Id == id);
            if (weapon == null || gun == null) throw new ArgumentException("Missing V4 weapon");
        }

        void ResetWeapon()
        {
            player.Statuses ??= new ActiveStatus[StatusCount];
            meleeReady = heat = chainUntil = 0;
            if (weapon.MoveSpeedPct < 100)
                Apply(player, StatusKind.Heavy, int.MaxValue);
            UpdateMovement();
        }

        static bool Active(Actor actor, StatusKind kind) =>
            actor.Statuses != null && actor.Statuses[(int)kind].Stacks > 0;

        public ActiveStatus Status(int actorId, StatusKind kind)
        {
            var slots = FindActor(actorId)?.Statuses;
            return slots == null || (int)kind >= slots.Length ? default : slots[(int)kind];
        }

        static int Mask(Actor actor, bool buffs)
        {
            int mask = 0;
            if (actor.Statuses == null) return mask;
            foreach (var s in actor.Statuses)
                if (s.Stacks > 0 && StatusBits.IsBuff(s.Kind) == buffs)
                    mask |= 1 << ((int)s.Kind - (buffs ? 1 : (int)StatusKind.ArmorBreak));
            return mask;
        }

        int Mask(bool buffs)
        {
            int result = Mask(player, buffs);
            if (!buffs && Living(view?.Aim.Target ?? default) is Actor target) result |= Mask(target, false);
            return result;
        }

        void Apply(Actor actor, StatusKind kind, int duration, int stacks = 1)
        {
            ref var s = ref actor.Statuses[(int)kind];
            if (duration <= 0) stacks = 0;
            if (s.Stacks == stacks && s.RemainingTicks == duration) return;
            s = stacks == 0 ? default : new ActiveStatus { Kind = kind, Stacks = stacks, RemainingTicks = duration };
            Emit(Round2Events.StatusChanged, actor.Id, (int)kind, stacks, duration, subject: EntityKind.Actor);
        }

        // Optional reward and damage hooks. No current weapon grants these automatically.
        public void AddSharpEdge()
        {
            if (weapon != null && !paused && phase == RunPhase.Combat)
                Apply(player, StatusKind.SharpEdge, int.MaxValue, Math.Min(3, Status(player.Id, StatusKind.SharpEdge).Stacks + 1));
        }

        public void ApplyBleed(EntityRef target)
        {
            if (weapon != null && !paused && phase == RunPhase.Combat && Living(target) is Actor e)
                Apply(e, StatusKind.Bleed, 120);
        }

        void TickActor(Actor actor)
        {
            for (int i = 1; i < StatusCount; i++)
            {
                ref var s = ref actor.Statuses[i];
                if (s.Stacks == 0 || s.RemainingTicks == int.MaxValue) continue;
                if (s.Kind == StatusKind.Bleed && s.RemainingTicks % 30 == 1)
                    Strike(actor, Incoming(actor, 2), player.Entity, Activation());
                if (s.RemainingTicks == 1) Apply(actor, s.Kind, 0);
                else s.RemainingTicks--;
            }
        }

        void TickStatuses()
        {
            TickActor(player);
            foreach (var e in enemies) TickActor(e);
            UpdateMovement();
        }

        void UpdateMovement()
        {
            var stats = round2.Rewards.Stats;
            bool wind = Active(player, StatusKind.WindStep);
            int pct = weapon.MoveSpeedPct + (wind ? 15 : 0);
            player.Spec.WalkPixelsPerSecond = stats.WalkSpeed * pct / 100;
            player.Spec.DepthPixelsPerSecond = stats.DepthSpeed * pct / 100;
            player.Spec.SlideCooldownTicks = Math.Max(0, stats.RollCooldownTicks +
                weapon.SlideCooldownDelta - (wind ? 10 : 0));
        }

        int ReloadDuration(bool empty)
        {
            var stats = round2.Rewards.Stats;
            int ticks = empty ? stats.EmptyReloadTicks : stats.ManualReloadTicks;
            if (gun == null) return ticks;
            ticks += empty ? gun.EmptyReloadTicks - rules.Start.EmptyReloadTicks :
                gun.ManualReloadTicks - rules.Start.ManualReloadTicks;
            return ticks + (Active(player, StatusKind.FarSpreadPenalty) ? 12 : 0);
        }

        void CoolWeapon()
        {
            heat = chainUntil = 0;
            Apply(player, StatusKind.Overheat, 0);
        }

        int AttackInterval(bool melee, bool far)
        {
            int ticks = round2.Rewards.Stats.FireIntervalTicks;
            if (weapon == null) return ticks;
            ticks = melee ? weapon.MeleeIntervalTicks : gun.FireIntervalTicks + ticks - rules.Start.FireIntervalTicks;
            if (weapon.DebuffKind == StatusKind.FarSpreadPenalty)
            {
                farShots = !melee && far ? farShots + 1 : 0;
                if (farShots >= 2)
                {
                    Apply(player, StatusKind.FarSpreadPenalty, weapon.DebuffDurationTicks);
                    farShots = 0;
                }
            }
            if (weapon.OverheatThreshold > 0)
            {
                if (tick > chainUntil) heat = 0;
                if (++heat >= weapon.OverheatThreshold)
                {
                    Apply(player, StatusKind.Overheat, weapon.DebuffDurationTicks);
                    heat = 0;
                }
                if (Active(player, StatusKind.Overheat)) ticks += 6;
                // Allow six ticks of input slack beyond the normal attack cadence.
                chainUntil = tick + ticks + 6;
            }
            return ticks;
        }

        static int Incoming(Actor target, int damage) =>
            Active(target, StatusKind.ArmorBreak) ? (damage * 5 + 2) / 4 : damage;

        void WeaponHit(Actor e, bool melee, bool near)
        {
            if (weapon == null) return;
            if (weapon.BuffKind == StatusKind.WindStep && e.Hp <= 0 && (near || melee))
                Apply(player, StatusKind.WindStep, weapon.BuffDurationTicks);
            if (weapon.BuffKind != StatusKind.ArmorBreak) return;
            if (e.Hp > 0) Apply(e, StatusKind.ArmorBreak, weapon.BuffDurationTicks);
            if (melee)
            {
                RefundAmmo(1);
                player.Body.SlideCooldownTicks = Math.Max(0, CooldownTicks - 8);
                Apply(player, StatusKind.BladeMomentum, weapon.MeleeIntervalTicks);
            }
        }

        void RefundAmmo(int count)
        {
            Ammo = Math.Min(MagazineCapacity, Ammo + count);
            if (Ammo == MagazineCapacity) reloadEnd = 0;
        }
    }
}
