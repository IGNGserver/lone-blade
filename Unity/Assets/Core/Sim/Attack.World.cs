using System;
using Westward.Contracts;

namespace Westward.Sim
{
    public sealed partial class CombatSim
    {
        AttackVolume Volume(Actor owner, AttackDef attack)
        {
            foreach (var v in rules.Round2.Attacks)
                if (v.OwnerEnemyId == owner.Def.Id && v.AttackId == attack.Id) return v;
            throw new ArgumentException($"Missing volume {owner.Def.Id}/{attack.Id}");
        }

        AttackDef DuelMove()
        {
            var book = rules.Enemies.Boss;
            return BossMove((enraged ? book.BelowHalf : book.AboveHalf)[moveIndex]);
        }

        WorldPoint PredictPlayer()
        {
            var b = player.Body;
            var memory = player.Memory;
            ResetForecast();
            var input = new TickInput { X = b.Velocity.X * 60f / (P * player.Spec.WalkPixelsPerSecond),
                Y = b.Velocity.Z * 60f / (P * player.Spec.DepthPixelsPerSecond), JumpHeld = !b.JumpReleased };
            input.X = Math.Clamp(input.X, -1, 1);
            input.Y = Math.Clamp(input.Y, -1, 1);
            for (int i = 1; i <= 24; i++)
            {
                var result = locomotion.Step(player.Spec, b, input, Forecast(i), ref memory, out _, devices.InMud(b));
                if ((result.Contacts & Contacts.OutOfBounds) != 0) return player.Foot;
                b = result.Body;
            }
            return b.Foot;
        }

        static WorldPoint Arc(in Trajectory path, int t) => new WorldPoint {
            X = path.Start.X + t * path.Velocity.X, Z = path.Start.Z + t * path.Velocity.Z,
            Y = path.Start.Y + t * path.Velocity.Y + path.Gravity * t * (t + 1) / 2
        };

        Threat LockWorld(Actor e, AttackDef def, AttackVolume volume)
        {
            var p = e.Foot;
            int facing = e.Facing;
            int start = tick + def.LockTicks;
            int end = Math.Clamp(p.X + facing * volume.Reach, WorldUnits.MinX, WorldUnits.MaxX);
            var t = new Threat { AttackId = def.Id, Shape = def.Shape, Source = e.Entity, Instigator = e.Entity,
                SurfaceId = e.Body.SupportId, Facing = facing, Counterable = volume.Counterable,
                LockTick = tick, StartTick = start, EndTick = start + 1, Damage = def.Damage,
                Targets = TargetMask.Player, Path = new Trajectory { Kind = volume.Trajectory } };
            if (map.Objective.Kind == ObjectiveKind.Destroy &&
                (map.Objective.AcceptedSources & TargetMask.Enemies) != 0) t.Targets |= TargetMask.Props;
            if (t.Shape == ShapeKind.GunLine || t.Shape == ShapeKind.AxeWedge ||
                t.Shape == ShapeKind.ShieldBash) t.Targets |= TargetMask.Mechanisms;
            int center = p.Z;
            switch (t.Shape)
            {
                case ShapeKind.GunLine:
                    center = player.Foot.Z;
                    t.SurfaceId = player.Body.SupportId;
                    break;
                case ShapeKind.LowCharge:
                    center = PredictPlayer().Z;
                    break;
                case ShapeKind.FallingColumn:
                    var shadow = locomotion.Shadow(player.Foot, World);
                    var landing = shadow.SurfaceId != 0 ? shadow.Point : player.Foot;
                    t.SurfaceId = shadow.SurfaceId;
                    p = Lift(landing, 120 * P);
                    center = p.Z;
                    t.Targets |= TargetMask.Enemies;
                    t.Path.End = Lift(landing, P);
                    break;
                case ShapeKind.Lob:
                    p = Lift(p, 26 * P);
                    var predicted = PredictPlayer();
                    var floor = locomotion.Shadow(predicted, World);
                    var target = floor.SurfaceId != 0 ? floor.Point : predicted;
                    t.SurfaceId = floor.SurfaceId;
                    const int duration = 36, gravity = -72;
                    t.EndTick = start + duration;
                    t.Path.Gravity = gravity;
                    t.Path.Velocity = new WorldPoint { X = Math.Clamp(target.X - p.X, -volume.Reach, volume.Reach) / duration,
                        Y = (target.Y - p.Y) / duration - gravity * (duration + 1) / 2,
                        Z = (target.Z - p.Z) / duration };
                    t.Targets |= TargetMask.Enemies;
                    break;
            }
            int radius = t.Shape == ShapeKind.FallingColumn ? volume.Reach : t.Shape == ShapeKind.Lob ? 12 * P : 0;
            t.Bounds = new XZRect {
                X0 = radius > 0 ? p.X - radius : Math.Min(p.X, end),
                X1 = radius > 0 ? p.X + radius : Math.Max(p.X, end),
                Z0 = center - volume.HalfDepth, Z1 = center + volume.HalfDepth
            };
            t.MinY = p.Y + volume.MinY;
            t.MaxY = p.Y + volume.MaxY;
            t.Path.Start = p;
            if (t.Shape == ShapeKind.Lob)
            {
                t.Path.End = Arc(t.Path, t.EndTick - start);
                for (int n = 0; n < t.EndTick - start; n++)
                    if (Blocked(Arc(t.Path, n), Arc(t.Path, n + 1), out var hit))
                    {
                        t.BlockedBy = hit.BlockedBy;
                        t.ClipPoint = hit.Impact;
                        break;
                    }
                return t;
            }
            if (t.Shape != ShapeKind.FallingColumn)
            {
                t.Path.Start.Z = center;
                t.Path.Start.Y = (t.MinY + t.MaxY) / 2;
                t.Path.End = t.Path.Start;
                t.Path.End.X = end;
                if (t.Shape == ShapeKind.GunLine)
                {
                    int distance = player.Foot.X - p.X;
                    if (Math.Abs(distance) >= 8 * P)
                        t.Path.End.Y += (int)((long)(player.Foot.Y - p.Y) * (end - p.X) / distance);
                }
            }
            if (Blocked(t.Path.Start, t.Path.End, out var block))
            {
                t.BlockedBy = block.BlockedBy;
                t.ClipPoint = block.Impact;
            }
            return t;
        }

        void Decide(Actor e)
        {
            if (e.Hp <= 0 || e.Booking != 0 || e.Body.SupportId == 0 ||
                tick < e.Ready || tick < e.Recovery || tick < director.Rest || e.Navigation.Dash > 0) return;
            if (e == boss && (!enraged && e.Hp <= rules.Enemies.Boss.PhaseHp || tick < restUntil)) return;
            var def = e == boss ? DuelMove() : e.Def.Attacks[0];
            var v = Volume(e, def);
            int dx = player.Foot.X - e.Foot.X;
            int dz = Math.Abs(player.Foot.Z - e.Foot.Z);
            if (e != boss && Math.Abs(dx) > e.Def.PreferRange * P) return;
            if (def.Shape == ShapeKind.Bayonet && Math.Abs(dx) >= v.Reach && closingTicks++ < 60) return;
            if (def.Shape != ShapeKind.FallingColumn && def.Shape != ShapeKind.Lob)
            {
                if (dx * e.Facing < 0 || dz >= v.HalfDepth) return;
                if (def.Shape != ShapeKind.GunLine && e != boss &&
                    (e.Foot.Y + v.MaxY <= player.Foot.Y || e.Foot.Y + v.MinY >= player.Foot.Y + player.Spec.StandingHeight))
                    return;
            }
            if (def.Shape == ShapeKind.FallingColumn && BridgeInMotion()) return;
            var t = LockWorld(e, def, v);
            if (t.Shape == ShapeKind.GunLine && t.BlockedBy.Id != 0 &&
                (player.Foot.X - t.ClipPoint.X) * e.Facing >= 0) return;
            if (t.Shape == ShapeKind.Lob && t.BlockedBy.Id != 0 && t.ClipPoint.Y >= e.Foot.Y + 26 * P) return;
            if (!CanBook(t, t.Shape != ShapeKind.FallingColumn))
            {
                e.Ready = tick + 6;
                e.Rejected++;
                return;
            }
            t.ActivationId = Activation();
            books[booked++] = new Booking { Owner = e, Lock = t, Now = t, Move = def };
            e.Booking = t.ActivationId;
            e.Rejected = 0;
            e.SetPose(t.Shape == ShapeKind.GunLine ? ActorPose.Aim : ActorPose.Windup, tick);
            e.PoseStart = tick;
            if (e == boss)
            {
                closingTicks = 0;
                var cycle = enraged ? rules.Enemies.Boss.BelowHalf : rules.Enemies.Boss.AboveHalf;
                moveIndex = (moveIndex + 1) % cycle.Length;
            }
        }

        bool BridgeInMotion()
        {
            foreach (var d in currentDevices)
                if (d.Kind == MechanismKind.Bridge &&
                    (d.Phase == MechanismPhase.Active || d.Phase == MechanismPhase.Returning)) return true;
            return false;
        }

        void ReleaseMove(ref Booking b)
        {
            var e = b.Owner;
            var t = b.Lock;
            b.Released = true;
            e.Booking = 0;
            int recovery = b.Move.RecoveryTicks;
            if (e != boss) recovery = (recovery * rules.TierRecoveryPct[Tier] + 99) / 100;
            if (t.Shape == ShapeKind.Bayonet || t.Shape == ShapeKind.LowCharge || t.Shape == ShapeKind.ShieldBash)
            {
                e.Navigation.Dash = DashTicks;
                e.Navigation.Distance = t.Shape == ShapeKind.LowCharge ? (t.Bounds.X1 - t.Bounds.X0) / P : b.Move.B;
                e.Navigation.Route = null;
                recovery += DashTicks;
                if (t.Shape == ShapeKind.ShieldBash) e.TurnAt = tick + recovery;
            }
            e.Recovery = tick + recovery;
            e.SetPose(t.Shape switch {
                ShapeKind.GunLine => ActorPose.Fire, ShapeKind.Bayonet => ActorPose.Thrust,
                ShapeKind.ShieldBash => ActorPose.Bash, _ => ActorPose.Strike
            }, tick);
        }

        void AdvanceDuel()
        {
            if (boss == null || boss.Hp <= 0 || boss.Booking != 0 || boss.Navigation.Dash != 0) return;
            if (!enraged && boss.Hp <= rules.Enemies.Boss.PhaseHp)
            {
                CheckBossPhase();
                Breathe(rules.Enemies.Boss.RestTicks);
            }
            // Relock only after the first bullet and the complete damage batch.
            // Rejected second locks stay at the same cursor with all 48 ticks.
            else if (enraged && DuelMove().Id == 8 && tick >= boss.Recovery)
            {
                int before = booked;
                Decide(boss);
                if (booked > before) PublishThreat(books[before].Lock);
            }
        }
    }
}
