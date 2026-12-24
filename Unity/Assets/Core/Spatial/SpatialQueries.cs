using System;
using Westward.Contracts;

namespace Westward.Spatial
{
    // Stateless. All times in a sweep refer to the same pair of snapshots.
    public sealed partial class SpatialQueries : ISpatialQueries
    {
        const int P = WorldUnits.Pixel;

        public ScreenPoint Project(in WorldPoint point, in CameraState camera) => new ScreenPoint {
            X = (point.X - (long)camera.X) / (float)P,
            FootY = WorldUnits.GroundScreenY + (point.Z - (long)point.Y + camera.Lift) / (float)P
        };

        public static ShadowAnchor Shadow(in WorldPoint point, in CollisionSnapshot world)
        {
            var result = new ShadowAnchor { Point = point };
            foreach (ref readonly var surface in world.Surfaces)
            {
                if (!surface.Enabled) continue;
                var d = surface.Definition;
                int top = d.TopY + surface.Offset.Y;
                if (top > point.Y || !Overlaps(point, surface.Offset, d.Bounds, 0, 0)) continue;
                if (result.SurfaceId != 0 && (top < result.Point.Y ||
                    top == result.Point.Y && d.Id >= result.SurfaceId)) continue;
                result.SurfaceId = d.Id;
                result.Point.Y = top;
            }
            return result;
        }

        static bool Overlaps(WorldPoint foot, WorldPoint offset, XZRect r, int hx, int hz)
        {
            int x = foot.X - offset.X, z = foot.Z - offset.Z;
            return (hx == 0 ? x >= r.X0 : x + hx > r.X0) && x - hx < r.X1 &&
                   (hz == 0 ? z >= r.Z0 : z + hz > r.Z0) && z - hz < r.Z1;
        }

        static WorldPoint Minus(WorldPoint a, WorldPoint b) =>
            new WorldPoint { X = a.X - b.X, Z = a.Z - b.Z, Y = a.Y - b.Y };

        static WorldPoint Plus(WorldPoint a, WorldPoint b) =>
            new WorldPoint { X = a.X + b.X, Z = a.Z + b.Z, Y = a.Y + b.Y };

        readonly struct Fraction
        {
            public readonly int N, D;
            public Fraction(int n, int d) { N = n; D = d; }
            public int Compare(Fraction other) => ((long)N * other.D).CompareTo((long)other.N * D);
            public int At(int a, int b) => a + (int)(((long)b - a) * N / D);
            public bool Inside(int a, int b, int lo, int hi)
            {
                long scaled = (long)a * D + ((long)b - a) * N;
                return scaled > (long)lo * D && scaled < (long)hi * D;
            }

            public WorldPoint At(WorldPoint a, WorldPoint b) =>
                new WorldPoint { X = At(a.X, b.X), Z = At(a.Z, b.Z), Y = At(a.Y, b.Y) };
        }

        enum Axis { None, X, Z, Y }

        // Clip a relative segment to a slab, preserving open endpoints. An open
        // entry records the limiting time but a single point of tangency is empty.
        struct Window
        {
            public Fraction Enter;
            Fraction leave;
            public Axis Face;
            bool enterOpen, leaveOpen;

            public static Window Tick => new Window { Enter = new Fraction(0, 1), leave = new Fraction(1, 1) };

            public bool Clip(int a, int b, int lo, int hi, Axis axis, bool openLo = false, bool openHi = false)
            {
                if (lo > hi) return false;
                if (a == b) return (a > lo || a == lo && !openLo) && (a < hi || a == hi && !openHi);
                bool up = b > a;
                int span = Math.Abs(b - a);
                var start = new Fraction(up ? lo - a : a - hi, span);
                var end = new Fraction(up ? hi - a : a - lo, span);
                int first = start.Compare(Enter), last = end.Compare(leave);
                if (first >= 0)
                {
                    if (first > 0) enterOpen = false;
                    enterOpen |= up ? openLo : openHi;
                    Enter = start;
                    Face = axis;
                }
                if (last <= 0)
                {
                    if (last < 0) leaveOpen = false;
                    leaveOpen |= up ? openHi : openLo;
                    leave = end;
                }
                int order = Enter.Compare(leave);
                return order < 0 || order == 0 && !enterOpen && !leaveOpen;
            }
        }

        static bool SweepBox(in SurfaceDef d, WorldPoint a, WorldPoint b, int hx, int hz, int height,
            out Window w)
        {
            var r = d.Bounds;
            w = Window.Tick;
            // Keep a standing foot free to move along a floor and a shot free to
            // skim a face. Moving into a face, including at t=1, counts as contact.
            bool x = a.X == b.X, z = a.Z == b.Z, y = a.Y == b.Y;
            return w.Clip(a.X, b.X, r.X0 - hx, r.X1 + hx, Axis.X, x, x) &&
                   w.Clip(a.Z, b.Z, r.Z0 - hz, r.Z1 + hz, Axis.Z, z, z) &&
                   w.Clip(a.Y, b.Y, d.TopY - d.Thickness - height, d.TopY, Axis.Y, y, y);
        }

        // M3 calls this before committing a translation or restoring a disabled
        // surface. Pass all bodies from the end of the preceding tick.
        public static bool CanMove(in SurfaceState proposed, ReadOnlySpan<BodyView> actors,
            in MotionSpec spec, in CollisionSnapshot world)
        {
            var d = proposed.Definition;
            var delta = Minus(proposed.Offset, proposed.PreviousOffset);
            foreach (ref readonly var actor in actors)
            {
                var a = actor.Foot;
                if (actor.SupportId == d.Id && actor.Foot.Y == d.TopY + proposed.PreviousOffset.Y)
                {
                    var b = Plus(a, delta);
                    if (b.X < WorldUnits.MinX || b.X > WorldUnits.MaxX ||
                        b.Z < WorldUnits.MinZ || b.Z > WorldUnits.MaxZ) return false;
                    foreach (ref readonly var other in world.Surfaces)
                    {
                        if (!other.Enabled || other.Definition.Id == d.Id ||
                            other.Definition.Kind != SurfaceKind.Solid) continue;
                        if (Penetrates(other.Definition, Minus(a, other.PreviousOffset),
                            Minus(b, other.Offset), spec, Math.Max(actor.Height, spec.StandingHeight))) return false;
                    }
                }
                else if (Penetrates(d, Minus(a, proposed.PreviousOffset),
                    Minus(a, proposed.Offset), spec, actor.Height)) return false;
            }
            return true;
        }

        static bool Penetrates(SurfaceDef d, WorldPoint a, WorldPoint b, MotionSpec spec, int height)
        {
            var r = d.Bounds;
            var w = Window.Tick;
            return w.Clip(a.X, b.X, r.X0 - spec.HalfX, r.X1 + spec.HalfX, Axis.X, true, true) &&
                   w.Clip(a.Z, b.Z, r.Z0 - spec.HalfZ, r.Z1 + spec.HalfZ, Axis.Z, true, true) &&
                   w.Clip(a.Y, b.Y, d.TopY - d.Thickness - height, d.TopY, Axis.Y, true, true);
        }
    }
}
