using System;
using Westward.Contracts;

namespace Westward.Spatial
{
    public sealed partial class SpatialQueries
    {
        static HitResult Miss(HitReason reason, int direction = 0)
        {
            var result = new HitResult { Reason = reason };
            if (reason == HitReason.OutsideX) result.ExitDirection.X = direction;
            if (reason == HitReason.OutsideZ) result.ExitDirection.Z = direction;
            if (reason == HitReason.OutsideY) result.ExitDirection.Y = direction;
            return result;
        }

        static HitResult Contact(Fraction time, WorldPoint impact, EntityRef blocker = default) =>
            new HitResult {
                Reason = blocker.Kind == EntityKind.None ? HitReason.Hit : HitReason.Blocked,
                TimeNumerator = time.N, TimeDenominator = time.D, Impact = impact, BlockedBy = blocker
            };

        // A ray uses the published pose. A projectile travels during the tick,
        // so cover must also sweep relative to its previous pose.
        public static HitResult Trace(in WorldPoint start, in WorldPoint end, int room,
            in CollisionSnapshot world, bool moving = false)
        {
            var earliest = new Fraction(1, 1);
            int id = 0;
            foreach (ref readonly var s in world.Surfaces)
            {
                if (!s.Enabled || !s.Definition.BlocksShots) continue;
                var a = Minus(start, moving ? s.PreviousOffset : s.Offset);
                var b = Minus(end, s.Offset);
                if (!SweepBox(s.Definition, a, b, 0, 0, 0, out var w)) continue;
                int cmp = w.Enter.Compare(earliest);
                if (cmp > 0 || cmp == 0 && id != 0 && id <= s.Definition.Id) continue;
                // Starting on a face and flying away is not an impact.
                var d = s.Definition;
                if (w.Enter.N == 0 && (a.Y == d.TopY && b.Y > a.Y ||
                    a.Y == d.TopY - d.Thickness && b.Y < a.Y ||
                    a.X == d.Bounds.X0 && b.X < a.X || a.X == d.Bounds.X1 && b.X > a.X ||
                    a.Z == d.Bounds.Z0 && b.Z < a.Z || a.Z == d.Bounds.Z1 && b.Z > a.Z)) continue;
                earliest = w.Enter;
                id = s.Definition.Id;
            }
            return id == 0 ? default : Contact(earliest, earliest.At(start, end),
                new EntityRef { RoomInstance = room, Kind = EntityKind.Surface, Id = id });
        }

        public HitResult Query(in HitQuery query, in CollisionSnapshot world)
        {
            var t = query.Threat;
            if (world.Tick < t.StartTick || world.Tick >= t.EndTick || query.Height <= 0 ||
                (t.Targets & query.TargetGroup) == 0 ||
                t.Source.RoomInstance != 0 && query.Target.RoomInstance != 0 &&
                t.Source.RoomInstance != query.Target.RoomInstance)
                return Miss(HitReason.Inactive);
            if (t.Path.Kind != TrajectoryKind.Stationary) return SweepThreat(query, world);
            var p = query.Foot;
            var r = t.Bounds;
            bool left = t.Facing < 0;
            if (r.X0 >= r.X1 || p.X < r.X0 || p.X > r.X1 ||
                left && p.X == r.X0 && p.X != WorldUnits.MinX ||
                !left && p.X == r.X1 && p.X != WorldUnits.MaxX)
                return Miss(HitReason.OutsideX, p.X <= r.X0 ? -1 : 1);
            if (r.Z0 >= r.Z1 || p.Z < r.Z0 || p.Z > r.Z1 ||
                p.Z == r.Z1 && p.Z != WorldUnits.MaxZ)
                return Miss(HitReason.OutsideZ, p.Z < r.Z0 ? -1 : 1);

            int lo = t.MinY, hi = t.MaxY;
            var start = t.Path.Start;
            var end = t.Path.End;
            if (start.X != end.X && end.X != 0 && start.X != 0)
            {
                int rise = (int)(((long)p.X - start.X) * (end.Y - start.Y) / (end.X - start.X));
                lo += rise;
                hi += rise;
            }
            if (hi <= lo || p.Y >= hi || p.Y + (long)query.Height <= lo)
                return Miss(HitReason.OutsideY, p.Y >= hi ? 1 : -1);

            bool area = t.Shape == ShapeKind.Barrel || t.Shape == ShapeKind.Brazier || t.Shape == ShapeKind.FireZone;
            if (start.X == 0 && start.Y == 0 && start.Z == 0)
                start = new WorldPoint {
                    X = area ? (r.X0 + r.X1) / 2 : left ? r.X1 : r.X0,
                    Z = (r.Z0 + r.Z1) / 2, Y = (lo + hi) / 2
                };
            var impact = p;
            impact.Y = Math.Max(p.Y, Math.Min(p.Y + query.Height - 1, (lo + hi) / 2));
            if (t.BlockedBy.Kind != EntityKind.None &&
                (left ? p.X <= t.ClipPoint.X : p.X >= t.ClipPoint.X))
                return Contact(new Fraction(0, 1), t.ClipPoint, t.BlockedBy);
            var block = Trace(start, impact, t.Source.RoomInstance, world);
            return block.Reason == HitReason.Blocked ? Contact(new Fraction(0, 1), block.Impact, block.BlockedBy)
                : Contact(new Fraction(0, 1), impact);
        }

        static WorldPoint AtTick(Trajectory path, int n)
        {
            long steps = n;
            return new WorldPoint {
                X = checked((int)(path.Start.X + path.Velocity.X * steps)),
                Z = checked((int)(path.Start.Z + path.Velocity.Z * steps)),
                Y = checked((int)(path.Start.Y + path.Velocity.Y * steps + path.Gravity * steps * (steps + 1) / 2))
            };
        }

        // Segment/Falling are the endpoints of this tick. Ballistic carries its
        // original release state. Bounds and height bands refer to Path.Start.
        static HitResult SweepThreat(in HitQuery q, in CollisionSnapshot world)
        {
            var t = q.Threat;
            WorldPoint start = t.Path.Start, end = t.Path.End;
            if (t.Path.Kind == TrajectoryKind.Ballistic)
            {
                int n = world.Tick - t.StartTick;
                start = AtTick(t.Path, n);
                end = AtTick(t.Path, n + 1);
            }
            var a = Minus(q.PreviousFoot, Minus(start, t.Path.Start));
            var b = Minus(q.Foot, Minus(end, t.Path.Start));
            var w = Window.Tick;
            var r = t.Bounds;
            bool volume = t.Shape == ShapeKind.Log || t.Shape == ShapeKind.FallingColumn ||
                          t.Shape == ShapeKind.FireZone || t.Shape == ShapeKind.Lob;
            bool wide = volume && r.X1 > r.X0;
            bool deep = r.Z1 > r.Z0;
            bool tall = t.MinY < t.MaxY;
            int x0 = wide ? r.X0 : t.Path.Start.X, x1 = wide ? r.X1 : t.Path.Start.X;
            int z0 = deep ? r.Z0 : t.Path.Start.Z, z1 = deep ? r.Z1 : t.Path.Start.Z;
            int y0 = tall ? t.MinY : t.Path.Start.Y, y1 = tall ? t.MaxY : t.Path.Start.Y;
            if (!w.Clip(a.X, b.X, x0, x1, Axis.X, wide && t.Facing < 0 && x0 != WorldUnits.MinX,
                wide && t.Facing >= 0 && x1 != WorldUnits.MaxX))
                return Miss(HitReason.OutsideX, b.X < x0 ? -1 : 1);
            if (!w.Clip(a.Z, b.Z, z0, z1, Axis.Z, false, deep && r.Z1 != WorldUnits.MaxZ))
                return Miss(HitReason.OutsideZ, b.Z < z0 ? -1 : 1);
            if (!w.Clip(a.Y, b.Y, y0 - q.Height, y1, Axis.Y, true, tall))
                return Miss(HitReason.OutsideY, b.Y < y1 ? -1 : 1);

            var impact = w.Enter.At(start, end);
            var block = Trace(start, end, t.Source.RoomInstance, world, true);
            if (block.Reason == HitReason.Blocked &&
                new Fraction(block.TimeNumerator, block.TimeDenominator).Compare(w.Enter) <= 0) return block;
            if (t.BlockedBy.Kind != EntityKind.None)
            {
                var clip = t.ClipPoint;
                int length = Math.Max(Math.Abs(end.X - start.X),
                    Math.Max(Math.Abs(end.Z - start.Z), Math.Abs(end.Y - start.Y)));
                int distance = Math.Max(Math.Abs(clip.X - start.X),
                    Math.Max(Math.Abs(clip.Z - start.Z), Math.Abs(clip.Y - start.Y)));
                var time = new Fraction(distance, Math.Max(1, length));
                if (time.Compare(w.Enter) <= 0) return Contact(time, clip, t.BlockedBy);
            }
            if (volume)
            {
                // A wide moving volume can straddle a wall before its centre
                // reaches it. Check the actual contact point as well.
                var foot = w.Enter.At(q.PreviousFoot, q.Foot);
                foot.Y = Math.Max(foot.Y, Math.Min(foot.Y + q.Height - 1, impact.Y));
                var side = Trace(impact, foot, t.Source.RoomInstance, world);
                if (side.Reason == HitReason.Blocked) return Contact(w.Enter, side.Impact, side.BlockedBy);
                impact = foot;
            }
            return Contact(w.Enter, impact);
        }
    }
}
