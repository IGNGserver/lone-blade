using System;
using Westward.Contracts;

namespace Westward.Sim
{
    public sealed partial class CombatSim
    {
        struct Contact
        {
            public int Index;
            public HitQuery Query;
            public HitResult Hit;
        }

        Contact[] contacts;
        int contactCount;

        void BeginContacts() => contacts = new Contact[MaxThreats * (1 + MaxEnemies + goals.Length + devices.Count)];

        static bool Earlier(in Contact a, in Contact b)
        {
            long order = (long)a.Hit.TimeNumerator * b.Hit.TimeDenominator -
                (long)b.Hit.TimeNumerator * a.Hit.TimeDenominator;
            if (order != 0) return order < 0;
            if (a.Query.Threat.ActivationId != b.Query.Threat.ActivationId)
                return a.Query.Threat.ActivationId < b.Query.Threat.ActivationId;
            if (a.Query.Target.Kind != b.Query.Target.Kind) return a.Query.Target.Kind < b.Query.Target.Kind;
            return a.Query.Target.Id < b.Query.Target.Id;
        }

        void Consider(int index, in HitQuery q)
        {
            var hit = locomotion.Space.Query(q, World);
            if (hit.Reason != HitReason.Hit) return;
            var c = new Contact { Index = index, Query = q, Hit = hit };
            int at = contactCount++;
            while (at > 0 && Earlier(c, contacts[at - 1]))
            {
                contacts[at] = contacts[at - 1];
                at--;
            }
            contacts[at] = c;
        }

        static AttackKind CauseOf(in Threat t) => t.Shape switch {
            ShapeKind.GunLine => t.AttackId == 1 ? AttackKind.GunLine : AttackKind.BossGun,
            ShapeKind.ShieldBash => AttackKind.ShieldBash,
            ShapeKind.AxeWedge => AttackKind.AxeWedge,
            ShapeKind.LowCharge => AttackKind.LowCharge,
            ShapeKind.Lob => AttackKind.Lob,
            ShapeKind.Log => AttackKind.RollingLog,
            ShapeKind.Arrow => AttackKind.Arrow,
            ShapeKind.FallingColumn => t.AttackId == 200 + (int)MechanismKind.FallingBrick
                ? AttackKind.FallingBrick : AttackKind.FallingFire,
            ShapeKind.Barrel => AttackKind.BarrelBlast,
            ShapeKind.Brazier or ShapeKind.FireZone => AttackKind.BrazierBurn,
            _ => AttackKind.Bayonet
        };

        bool Cancelled(in Booking b) => b.Owner != null && b.Owner.Hp <= 0 && !b.Released;

        void Settle(in Contact c)
        {
            ref var b = ref books[c.Index];
            if (Cancelled(b)) return;
            var t = b.Now;
            var target = c.Query.Target;
            int amount = t.Damage;
            if (b.Owner == null)
            {
                if (!devices.TryDamage(c.Query, out var request, out _)) return;
                amount = request.Amount;
                if (wedge && Same(request.Instigator, player.Entity) && c.Query.TargetGroup == TargetMask.Enemies &&
                    (t.Shape == ShapeKind.Barrel || t.Shape == ShapeKind.Brazier))
                    amount += round2.Rewards.RelicBonus((int)RewardEffect.FireWedge);
            }
            if (target.Kind == EntityKind.Mechanism)
            {
                devices.Signal(target.Id, SensorKind.Hit, t.Instigator, t.ActivationId);
                return;
            }
            if (t.Shape == ShapeKind.Lob)
            {
                // The first swept contact consumes the projectile. Never
                // enlarge the advertised landing area with a second blast.
                if (b.Completed) return;
                b.Completed = true;
                b.Now.ClipPoint = c.Hit.Impact;
                b.Now.BlockedBy = target;
            }
            if (target.Kind == EntityKind.Prop)
                DamageGoal(target, amount, t.Source.Kind == EntityKind.Mechanism ?
                    TargetMask.Mechanisms : TargetMask.Enemies, t.ActivationId);
            else if (Same(target, player.Entity))
                Wound(amount, t.Source, t.ActivationId, CauseOf(t));
            else
            {
                var e = FindActor(target.Id);
                if (e == null || e.Hp <= 0) return;
                if (e == boss && t.Shape == ShapeKind.FallingColumn && b.Owner == boss) amount = b.Move.B;
                Strike(e, Incoming(e, amount), t.Instigator, t.ActivationId);
            }
        }

        static bool Outside(HitReason r) =>
            r == HitReason.OutsideX || r == HitReason.OutsideY || r == HitReason.OutsideZ;

        int CounterMethod(ref Booking b)
        {
            var t = b.Now;
            if (!t.Counterable || b.Owner == null || tick < t.StartTick - 8 ||
                tick > t.StartTick || tick < graceEnd || b.Owner.Hp <= 0) return -1;
            var at = new CollisionSnapshot(t.StartTick, World.TopologyVersion, World.Surfaces);
            var q = QueryFor(t, player.Entity, TargetMask.Player, carried, carried, player.Spec.StandingHeight);
            var before = locomotion.Space.Query(q, at);
            q.Foot = player.Foot;
            q.Height = slid ? player.Spec.SlidingHeight : player.Spec.StandingHeight;
            var now = locomotion.Space.Query(q, at);
            if (now.Reason == HitReason.Blocked || now.Reason == HitReason.Hit)
                b.Departed = 0;
            if (before.Reason == HitReason.Hit && Outside(now.Reason))
            {
                bool voluntary = now.Reason == HitReason.OutsideY ? jumping && player.Foot.Y > carried.Y : walked;
                if (voluntary && !slid)
                {
                    b.Departed = tick;
                    b.WalkExit = !jumping && walked;
                }
            }
            if (tick != t.StartTick) return -1;
            if (slid && player.Body.SlideTicks > player.Spec.SlideTicks - 8 &&
                before.Reason == HitReason.Hit)
            {
                // A high line may pass over the low posture. Only the first
                // eight slide ticks are gold, even if it stays overhead.
                q.Height = player.Spec.StandingHeight;
                if (locomotion.Space.Query(q, at).Reason == HitReason.Hit) return 1;
            }
            if (b.Departed == 0 || !Outside(now.Reason) ||
                Blocked(t.Path.Start, Lift(player.Foot, 20 * P), out _)) return -1;
            return b.WalkExit ? 0 : 2;
        }

        void PublishThreat(in Threat t)
        {
            view.Threats[view.ThreatCount++] = t;
            if (tick < t.StartTick || !Projectile(t)) return;
            var a = t.Path.Start;
            var b = t.Path.End;
            if (t.Path.Kind == TrajectoryKind.Ballistic)
            {
                a = Arc(t.Path, tick - t.StartTick);
                b = Arc(t.Path, tick - t.StartTick + 1);
            }
            if (t.BlockedBy.Id != 0 && (t.Path.Kind != TrajectoryKind.Ballistic ||
                tick + 1 == t.EndTick)) b = t.ClipPoint;
            view.Projectiles[view.ProjectileCount++] = new ProjectileView {
                Entity = Reference(EntityKind.Projectile, t.ActivationId), Source = t.Source,
                ActivationId = t.ActivationId, Previous = a, Position = b, Shadow = locomotion.Shadow(b, World)
            };
        }

        void ResolveWorld()
        {
            contactCount = view.ThreatCount = view.ProjectileCount = 0;
            for (int i = 0; i < booked; i++)
            {
                ref var b = ref books[i];
                if (Cancelled(b) || tick < b.Now.StartTick) continue;
                var t = b.Now;
                Consider(i, QueryFor(t, player.Entity, TargetMask.Player, player.Before, player.Foot,
                    slid ? player.Spec.SlidingHeight : player.Spec.StandingHeight));
                if ((t.Targets & TargetMask.Enemies) != 0)
                    foreach (var e in enemies)
                        if (e.Hp > 0 && (b.Owner != e || t.Shape == ShapeKind.FallingColumn))
                            Consider(i, QueryFor(t, e.Entity, TargetMask.Enemies, e.Before, e.Foot, e.Spec.StandingHeight));
                if (b.Owner != null && (t.Targets & TargetMask.Mechanisms) != 0)
                    for (int j = 0; j < devices.Count; j++)
                    {
                        var device = currentDevices[j];
                        if (device.Kind == MechanismKind.Winch || !Shootable(device)) continue;
                        Consider(i, QueryFor(t, device.Entity, TargetMask.Mechanisms,
                            device.Position, device.Position, 24 * P));
                    }
                if ((t.Targets & TargetMask.Props) != 0)
                    foreach (var g in goals)
                        if (g.Entity.Kind == EntityKind.Prop && g.Hp > 0)
                            Consider(i, QueryFor(t, g.Entity, TargetMask.Props, g.At.Foot, g.At.Foot, 24 * P));
            }
            for (int i = 0; i < contactCount; i++) Settle(contacts[i]);

            int perfect = 0, method = -1, owner = 0;
            for (int i = 0; i < booked; i++)
            {
                ref var b = ref books[i];
                if (Cancelled(b)) { b.Completed = true; continue; }
                var t = b.Now;
                int dodge = CounterMethod(ref b);
                if (dodge >= 0 && (perfect == 0 || perfect > t.ActivationId))
                {
                    perfect = t.ActivationId;
                    method = dodge;
                    owner = b.Owner.Id;
                }
                if (tick == t.StartTick)
                {
                    lastImpact = tick;
                    if (b.Owner != null) ReleaseMove(ref b);
                }
                if (tick >= t.StartTick && t.Path.Kind == TrajectoryKind.Ballistic)
                {
                    var a = Arc(t.Path, tick - t.StartTick);
                    var end = Arc(t.Path, tick - t.StartTick + 1);
                    var stop = locomotion.Trace(a, end, visit, World, true);
                    if (!b.Completed && stop.Reason == HitReason.Blocked)
                    {
                        b.Completed = true;
                        t.BlockedBy = stop.BlockedBy;
                        t.ClipPoint = stop.Impact;
                    }
                    if (b.Completed) t.EndTick = tick + 1;
                }
                PublishThreat(t);
                if (tick + 1 >= t.EndTick) b.Completed = true;
            }
            if (perfect == 0 || tick < graceEnd || player.Hp <= 0) return;
            counterOwner = owner;
            counterAttack = perfect;
            counterEnd = tick + 48 + bonusWindow;
            if (method == 0 && boots) player.Body.SlideCooldownTicks = Math.Max(0, player.Body.SlideCooldownTicks - 24);
            Emit(SimEventKind.PerfectDodge, owner, perfect, method, CounterTicks, subject: EntityKind.Actor);
        }
    }
}
