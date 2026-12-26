using System;
using Westward.Contracts;

namespace Westward.Sim
{
    public sealed partial class CombatSim
    {
        int combo, comboEnd;
        bool jumping, walked, slid, taughtFall;
        WorldPoint carried;

        void MovePlayer(in TickInput input, out bool fire)
        {
            if (reloadEnd == tick)
            {
                Ammo = MagazineCapacity;
                Emit(SimEventKind.ReloadDone, player.Id, value: Ammo, subject: EntityKind.Actor);
            }
            var old = player.Body;
            player.Before = carried = old.Foot;
            foreach (ref readonly var surface in World.Surfaces)
            {
                if (surface.Definition.Id != old.SupportId) continue;
                carried.X += surface.Offset.X - surface.PreviousOffset.X;
                carried.Z += surface.Offset.Z - surface.PreviousOffset.Z;
                carried.Y += surface.Offset.Y - surface.PreviousOffset.Y;
            }
            var result = locomotion.Step(player.Spec, old, input, World, ref player.Memory, out fire, devices.InMud(old));
            bool spring = devices.Bounce(ref result);
            if ((result.Contacts & Contacts.Launched) != 0) jumping = !spring;
            player.Body = result.Body;
            if ((result.Contacts & Contacts.AirJumped) != 0)
                Emit(Round2Events.DoubleJumped, player.Id, player.Body.AirJumpsRemaining, player.Foot.Y,
                    subject: EntityKind.Actor);
            if (weapon != null && old.SlideTicks == 0 && player.Body.SlideTicks > 0) CoolWeapon();
            Board(player);
            if (player.Body.SupportId != 0) jumping = false;
            slid = player.Body.SlideTicks > 0;
            walked = !slid && (input.X != 0 && carried.X != player.Foot.X ||
                input.Y != 0 && carried.Z != player.Foot.Z);
            if (slid && input.FireHeld && player.Body.SlideTicks <= SimTime.RollExitBufferTicks) fireTap = input;
            if ((result.Contacts & Contacts.OutOfBounds) != 0)
            {
                int cooldown = player.Body.SlideCooldownTicks;
                Place(player, Supported(old.SafeAnchor) ? old.SafeAnchor : map.Entry);
                player.Body.SlideCooldownTicks = cooldown;
                jumping = walked = slid = fire = false;
                carried = player.Foot;
                pressed = default;
                if (phase == RunPhase.Combat)
                {
                    Wound(10, default, Activation(), AttackKind.Pit);
                    taughtFall = true;
                }
                graceEnd = tick + 45;
                return;
            }
            if (player.Body.StableTicks >= 12)
                for (int i = 0; i < map.Anchors.Count; i++)
                {
                    var a = map.Anchors[i];
                    if (Near(a, 12) && Supported(a) && !DangerAt(a.Foot, 45))
                    { Locomotion.Remember(ref player.Body, a); break; }
                }
            Project(player);
            Landed(player, result);
            player.SetPose(slid ? ActorPose.Roll : walked ? ActorPose.Walk :
                input.Point ? ActorPose.Aim : ActorPose.Idle, tick);
        }

        void Landed(Actor a, in MotionResult result)
        {
            if ((result.Contacts & Contacts.Landed) != 0)
                Emit(Round2Events.Landed, a.Id, result.ContactSurfaceId, value: result.LandingSpeed,
                    subject: EntityKind.Actor, target: EntityKind.Surface);
        }

        void Wound(int amount, EntityRef source, int activation, AttackKind cause)
        {
            if (Protected || player.Hp <= 0) return;
            if (Active(player, StatusKind.Overheat)) amount = (amount * 115 + 50) / 100;
            if (cause == AttackKind.Pit && room.Id == 1 && !taughtFall)
            {
                amount = Math.Min(amount, player.Hp - 1);
                if (amount <= 0) return;
            }
            int original = amount;
            if (mirrorReady) Absorb(DefenseFlags.Mirror, 8);
            if (ward) Absorb(DefenseFlags.Ward, 5);
            mirrorReady = ward = false;
            player.Hp = Math.Max(0, player.Hp - amount);
            if (player.Hp == 0) Cause = cause;
            if (original >= 15 && !map.Director.Duel) Breathe(75);
            graceEnd = tick + 33;
            comboEnd = 0;
            player.SetPose(ActorPose.Hit, tick);
            Emit(SimEventKind.Damage, player.Id, source.Id, activation, amount,
                (byte)(player.Hp == 0 ? 2 : 0), EntityKind.Actor, source.Kind);

            void Absorb(DefenseFlags bit, int cap)
            {
                int spent = Math.Min(amount - 1, cap);
                amount -= spent;
                Emit(Round2Events.DefenseSpent, player.Id, (int)bit, activation, spent, subject: EntityKind.Actor);
            }
        }

        void Strike(Actor e, int amount, EntityRef source, int activation)
        {
            if (e.Hp <= 0) return;
            e.Hp = Math.Max(0, e.Hp - amount);
            if (e.Hp > 0) return;
            kills++;
            combo = tick < comboEnd ? combo + 1 : 1;
            comboEnd = tick + 150;
            DeathSignal(e, activation);
            Emit(SimEventKind.EnemyDied, e.Id, source.Id, activation, flags: 2,
                subject: EntityKind.Actor, target: source.Kind);
        }

        void AimAndFire(in TickInput input, bool fire)
        {
            var intent = fire && !input.FireHeld ? fireTap : input;
            // A slide can buffer a shot, never replay a target-navigation edge.
            intent.TargetNavX = input.TargetNavX;
            intent.TargetNavY = input.TargetNavY;
            bool gold = counterEnd >= tick;
            int facing = AimDirection(intent);
            if (!slid && (intent.Point || Math.Abs(intent.AimX) > .2f))
                player.Body.Facing = player.Facing = facing;
            SetAim(weapon == null ? SolveAim(intent, facing, gold) : CombatAim(intent, facing, gold, true));
            if (view.Aim.Mode == AimMode.Melee)
            {
                if (fire && player.Hp > 0)
                {
                    var primary = Living(view.Aim.Target);
                    ExecuteMeleeSlash(view.Aim.ManualLock ? MeleeTarget(primary) : primary, gold);
                }
                return;
            }
            if (player.Hp <= 0 || !fire || !gold && (tick < shotReady || tick < reloadEnd || Ammo == 0)) return;
            var aim = view.Aim;
            if (weapon != null && Living(aim.Target) is Actor locked && locked.Foot.X != player.Foot.X)
                facing = Math.Sign(locked.Foot.X - player.Foot.X);
            player.Body.Facing = player.Facing = facing;
            player.SetPose(ActorPose.Fire, tick);
            var rewards = round2.Rewards;
            bool far = gun != null && Math.Abs(aim.Impact.X - player.Foot.X) > gun.NearX * P;
            shotReady = tick + AttackInterval(false, far);
            int id = Activation();
            if (gold) counterEnd = 0;
            else Ammo--;
            Emit(SimEventKind.Shot, player.Id, rewards.WeaponId, id, Ammo, (byte)(gold ? 1 : 0), EntityKind.Actor);
            if (!gold && Ammo == 0) Reload(true);
            if (aim.BlockedBy.Id != 0 || aim.Target.Id == 0) return;
            float distance = (aim.Impact.X - player.Foot.X) / (float)P;
            int damage = rewards.ShotDamage(distance) * (gold ? 2 : 1);
            if (aim.Target.Kind == EntityKind.Mechanism)
            {
                devices.Signal(aim.Target.Id, SensorKind.Hit, player.Entity, id);
                return;
            }
            if (aim.Target.Kind == EntityKind.Prop)
            {
                DamageGoal(aim.Target, damage, TargetMask.Player, id);
                return;
            }
            var target = FindActor(aim.Target.Id);
            if (target == null || target.Hp <= 0) return;
            if (!gold)
            {
                if (aim.Aligned && (weapon == null || weapon.WeaponId == 1))
                {
                    damage++;
                    Emit(Round2Events.PrecisionHit, player.Id, target.Id, id, 1,
                        subject: EntityKind.Actor, target: EntityKind.Actor);
                }
                if (ShieldUp(target) && (player.Foot.X - target.Foot.X) * target.Facing > 0 &&
                    Math.Abs(player.Foot.Z - target.Foot.Z) <= 5 * P)
                    damage = weapon?.BuffKind == StatusKind.ArmorBreak ? (damage * 3 + 2) / 4 : (damage + 1) / 2;
            }
            if (gold)
            {
                Counters++;
                if (belt) RefundAmmo(2);
            }
            HitActor(target, damage, id, gold, false, !far);
            if (gold && echo) Echo(target, aim.Impact, id);
        }
    }
}
