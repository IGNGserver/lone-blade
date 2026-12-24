using System;
using Westward.Contracts;

namespace Westward.Sim
{
    public sealed partial class CombatSim
    {
        int stickyActor, stickyUntil;

        void ResetAim()
        {
            stickyActor = stickyUntil = combo = comboEnd = 0;
            jumping = walked = slid = false;
        }

        int AimDirection(in TickInput input)
        {
            if (input.Point) return input.AimX == player.X ? player.Facing : Math.Sign(input.AimX - player.X);
            if (Math.Abs(input.AimX) > .2f) return Math.Sign(input.AimX);
            return input.X == 0 ? player.Facing : Math.Sign(input.X);
        }

        bool Blocked(WorldPoint start, WorldPoint end, out HitResult hit)
        {
            hit = locomotion.Trace(start, end, visit, World, false);
            return hit.Reason == HitReason.Blocked;
        }

        bool ShotBlocked(WorldPoint muzzle, WorldPoint end, EntityRef intended, out HitResult hit)
        {
            bool blocked = Blocked(muzzle, end, out hit);
            int length = Math.Abs(end.X - muzzle.X);
            if (length == 0) return blocked;
            foreach (var guard in enemies)
            {
                if (guard.Hp <= 0 || !ShieldUp(guard) || Same(guard.Entity, intended)) continue;
                int face = guard.Foot.X + guard.Facing * 4 * P;
                int distance = guard.Facing * (muzzle.X - face);
                if (distance <= 0 || distance >= length || guard.Facing * (end.X - face) >= 0) continue;
                var p = Along(muzzle, end, distance, length);
                if (Math.Abs(p.Z - guard.Foot.Z) > 5 * P || p.Y < guard.Foot.Y || p.Y >= guard.Foot.Y + 34 * P)
                    continue;
                if (blocked && Math.Abs(hit.Impact.X - muzzle.X) <= distance) continue;
                hit = new HitResult { Reason = HitReason.Blocked, BlockedBy = guard.Entity, Impact = p };
                blocked = true;
            }
            return blocked;
        }

        bool Shootable(MechanismView d)
        {
            if (d.Phase == MechanismPhase.Spent || d.Phase == MechanismPhase.Cooldown) return false;
            if (d.Kind == MechanismKind.Winch) return true;
            if (d.Kind != MechanismKind.Barrel && d.Kind != MechanismKind.Brazier &&
                d.Kind != MechanismKind.Brick) return false;
            for (int i = 0; i < map.Mechanisms.Count; i++)
            {
                var def = map.Mechanisms[i];
                if (def.Id == d.Entity.Id) return d.Phase == MechanismPhase.Idle &&
                    (def.Enabled || def.Kind == MechanismKind.Brazier && objective.Done > 0);
            }
            return false;
        }

        // Lexicographic rank. A blocked candidate cannot displace a visible
        // one. Only the first physical obstruction is exposed on a miss.
        AimSolution SolveAim(TickInput input, int facing, bool gold)
        {
            bool prop = input.UseHeld || input.UsePressed;
            var muzzle = Lift(player.Foot, 26 * P);
            var mode = input.Point ? AimMode.Pointer : prop ? AimMode.Interaction : AimMode.Forward;
            var solution = new AimSolution { Mode = mode };
            (int, int, int, int, int, int, int) best = (int.MaxValue, 0, 0, 0, 0, 0, 0);
            int range = devices.AssistRange(player.Body, 640 * P);

            void Candidate(EntityRef entity, WorldPoint foot, int height, int maxRange)
            {
                bool actor = entity.Kind == EntityKind.Actor;
                int dx = (foot.X - player.Foot.X) * facing;
                int dz = Math.Abs(foot.Z - player.Foot.Z);
                int tier = 0, depth = 0, distance = 0, rise = 0;
                var point = Lift(foot, Math.Min(height / 2, 20 * P));
                var how = mode;
                if (input.Point)
                {
                    var screen = locomotion.Space.Project(foot, view.Camera);
                    float x = screen.X - input.AimX, y = screen.FootY - input.AimY;
                    if (Math.Abs(x) > (actor ? 16 : 12) || y < -2 || y > height / (float)P + 2) return;
                    depth = -foot.Z;
                    distance = (int)(P * (Math.Abs(x) + Math.Abs(y - height / (2f * P))));
                    point.Y = foot.Y + Math.Max(1, Math.Min(height - 1, (int)(y * P)));
                }
                else
                {
                    if (dx < 0 || dx > maxRange) return;
                    if (actor)
                    {
                        if (dz > 13 * P || dz * 100 > 500 * P + 12 * dx) return;
                        tier = dz <= 4 * P ? 1 : 2;
                        if (gold && entity.Id == counterOwner) tier = 0;
                        how = tier == 0 ? AimMode.Counter : tier == 1 ? AimMode.SameLane : AimMode.Adjacent;
                    }
                    else
                    {
                        if (dz > 13 * P) return;
                        tier = Same(view.Interaction.Target, entity) ? 0 : entity.Kind == EntityKind.Prop ? 1 : 2;
                    }
                    depth = dz;
                    distance = dx;
                    rise = Math.Abs(point.Y - muzzle.Y);
                }
                bool blocked = ShotBlocked(muzzle, point, entity, out var stop);
                bool sticky = !input.Point && actor && entity.Id == stickyActor && tick <= stickyUntil;
                var rank = (blocked ? 1 : 0, tier, sticky ? 0 : 1, depth, distance, rise,
                    entity.Id * 16 + (int)entity.Kind);
                if (rank.CompareTo(best) >= 0) return;
                best = rank;
                solution = new AimSolution { Mode = how, Target = blocked ? default : entity,
                    Impact = blocked ? stop.Impact : point, BlockedBy = stop.BlockedBy,
                    Aligned = !blocked && actor && !gold && dz <= 2 * P };
            }

            if (!prop)
                foreach (var e in enemies)
                    if (e.Hp > 0) Candidate(e.Entity, e.Foot, e.Spec.StandingHeight, devices.AssistRange(e.Body, range));
            if (prop || input.Point)
            {
                foreach (var g in goals)
                    if (g.Entity.Kind == EntityKind.Prop && g.Hp > 0) Candidate(g.Entity, g.At.Foot, 40 * P, range);
                for (int i = 0; i < devices.Count; i++)
                {
                    var d = devices.View(i, out _);
                    if (Shootable(d)) Candidate(d.Entity, d.Position, 24 * P, range);
                }
            }
            if (best.Item1 == int.MaxValue)
            {
                var end = muzzle;
                end.X = facing > 0 ? WorldUnits.MaxX : WorldUnits.MinX;
                if (input.Point)
                {
                    end.X = (int)(input.AimX * P) + view.Camera.X;
                    end.Y = WorldUnits.GroundScreenY * P + end.Z + view.Camera.Lift - (int)(input.AimY * P);
                }
                solution.Impact = ShotBlocked(muzzle, end, default, out var stop) ? stop.Impact : end;
                solution.BlockedBy = stop.BlockedBy;
            }
            int selected = !input.Point && solution.Target.Kind == EntityKind.Actor ? solution.Target.Id : 0;
            if (selected != stickyActor)
            {
                stickyActor = selected;
                stickyUntil = tick + 6;
            }
            return solution;
        }
    }
}
