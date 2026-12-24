using System;
using System.Collections.Generic;
using Westward.Contracts;

namespace Westward
{
    public sealed partial class PixelPainter
    {
        struct Band
        {
            public int Index;
            public bool Forecast;
            public float L, T, R, B;
        }
        readonly List<Band> bands = new List<Band>(32);
        readonly List<Threat> fallingLocks = new List<Threat>(8);
        int fallingTopology;

        // A falling prop switches from a full warning route to a single live
        // segment. Keep its original destination marked until contact. Drop it
        // on cancellation, changed cover, arrival or a new room visit.
        void FallingLocks(WorldFrame w, int tick)
        {
            if (fallingTopology != w.TopologyVersion)
            {
                fallingTopology = w.TopologyVersion;
                fallingLocks.Clear();
            }
            for (int i = fallingLocks.Count - 1; i >= 0; i--)
            {
                var old = fallingLocks[i];
                bool keep = false;
                for (int j = 0; j < w.ThreatCount; j++)
                {
                    var current = w.Threats[j];
                    if (current.ActivationId != old.ActivationId || !Same(current.Source, old.Source)) continue;
                    keep = tick >= current.StartTick && tick < current.EndTick && !Blocked(current);
                    break;
                }
                if (!keep) fallingLocks.RemoveAt(i);
            }
        }
        static bool Blocked(in Threat t) => t.BlockedBy.Kind != EntityKind.None;
        static WorldPoint Arc(in Trajectory path, int age) => new WorldPoint {
            X = path.Start.X + age * path.Velocity.X,
            Z = path.Start.Z + age * path.Velocity.Z,
            Y = path.Start.Y + age * path.Velocity.Y + path.Gravity * age * (age + 1) / 2
        };

        // Locate the published cutoff on the parabola. The final segment ends at
        // ClipPoint, never beyond the first piece of cover.
        static int ArcSteps(in Threat t)
        {
            int steps = t.EndTick - t.StartTick;
            if (!Blocked(t)) return steps;
            for (int i = 1; i <= steps; i++)
            {
                var a = Arc(t.Path, i - 1);
                var b = Arc(t.Path, i);
                var p = t.ClipPoint;
                if (p.X >= Math.Min(a.X, b.X) && p.X <= Math.Max(a.X, b.X) &&
                    p.Z >= Math.Min(a.Z, b.Z) && p.Z <= Math.Max(a.Z, b.Z) &&
                    p.Y >= Math.Min(a.Y, b.Y) && p.Y <= Math.Max(a.Y, b.Y)) return i;
            }
            return steps;
        }

        // Draw at logical-pixel resolution. Test the actual M1 swept height
        // and cover rules for a standing player on each receiving surface.
        // This is a read-only projection of the volume, never hit settlement.
        void CollectBands(Frame f, int index, in Threat t, bool forecast = false)
        {
            var w = f.World;
            int age = forecast ? 0 : Math.Max(0, f.Tick - t.StartTick);
            var route = t.Path;
            var a = route.Start;
            var b = Blocked(t) ? t.ClipPoint : route.End;
            int x0 = t.Bounds.X0, x1 = t.Bounds.X1, z0 = t.Bounds.Z0, z1 = t.Bounds.Z1;
            if (route.Kind == TrajectoryKind.Stationary)
            {
                if (Blocked(t))
                {
                    if (t.Facing < 0) x0 = Math.Max(x0, b.X);
                    else x1 = Math.Min(x1, b.X);
                }
            }
            else
            {
                if (route.Kind == TrajectoryKind.Ballistic)
                {
                    int count = ArcSteps(t);
                    // Before launch show the impact patch. In flight follow
                    // the live step and keep the remaining landing cue visible.
                    if (forecast || f.Tick < t.StartTick) age = Math.Max(0, count - 1);
                    a = Arc(route, age);
                    b = Blocked(t) && age + 1 >= count ? t.ClipPoint : Arc(route, age + 1);
                }
                bool width = t.Shape is ShapeKind.Log or ShapeKind.FallingColumn or ShapeKind.Lob or ShapeKind.FireZone;
                x0 = Math.Min(a.X, b.X) + (width ? x0 - route.Start.X : 0);
                x1 = Math.Max(a.X, b.X) + (width ? x1 - route.Start.X : 0);
                z0 += Math.Min(a.Z, b.Z) - route.Start.Z;
                z1 += Math.Max(a.Z, b.Z) - route.Start.Z;
            }
            var snapshot = new CollisionSnapshot(t.StartTick + age, w.TopologyVersion,
                w.Surfaces.AsSpan(0, w.SurfaceCount));
            var query = new HitQuery { Threat = t, TargetGroup = TargetMask.Player,
                Height = MotionSpec.Player.StandingHeight };
            foreach (var s in floors)
            {
                var r = Area(s);
                int l = Math.Max(x0, r.X0), right = Math.Min(x1, r.X1);
                int far = Math.Max(z0, r.Z0), near = Math.Min(z1, r.Z1);
                if (right <= l || near <= far) continue;
                int top = Top(s);
                // Split at depth edges of partial cover. Heights and arc
                // intersections can still change with X inside each strip.
                for (int z = far; z < near;)
                {
                    int next = near;
                    foreach (var other in floors)
                    {
                        if (!other.Definition.BlocksShots) continue;
                        var cover = Area(other);
                        if (cover.X1 <= l || cover.X0 >= right) continue;
                        if (cover.Z0 > z) next = Math.Min(next, cover.Z0);
                        if (cover.Z1 > z) next = Math.Min(next, cover.Z1);
                    }
                    int start = l;
                    bool open = false;
                    for (int x = l; x < right; x += Unit)
                    {
                        query.PreviousFoot = query.Foot = Point((x + Math.Min(right, x + Unit)) / 2,
                            (z + next) / 2, top);
                        bool hit = space.Query(query, snapshot).Reason == HitReason.Hit;
                        if (hit && !open) start = x;
                        if (open && !hit) BandAt(index, start, x, z, next, top, forecast);
                        open = hit;
                    }
                    if (open) BandAt(index, start, right, z, next, top, forecast);
                    z = next;
                }
            }
        }

        void BandAt(int index, int l, int right, int far, int near, int top, bool forecast)
        {
            var p = Screen(Point(l, far, top));
            var q = Screen(Point(right, near, top));
            if (q.X <= p.X || q.FootY <= p.FootY) return;
            // Do not restart the timer at a seam between two adjacent floors.
            for (int i = bands.Count - 1; i >= 0 && bands[i].Index == index; i--)
            {
                var band = bands[i];
                if (band.Forecast != forecast || band.T != p.FootY || band.B != q.FootY || band.R != p.X && band.L != q.X) continue;
                band.L = Math.Min(band.L, p.X);
                band.R = Math.Max(band.R, q.X);
                bands[i] = band;
                return;
            }
            bands.Add(new Band { Index = index, Forecast = forecast, L = p.X, R = q.X, T = p.FootY, B = q.FootY });
        }

        void Warnings(Frame f, bool edge)
        {
            var w = f.World;
            if (!edge)
            {
                bands.Clear();
                FallingLocks(w, f.Tick);
            }
            for (int i = 0; i < w.ThreatCount; i++)
            {
                ref readonly var t = ref w.Threats[i];
                if (t.Source.RoomInstance != 0 && t.Source.RoomInstance != visit ||
                    f.Tick < t.LockTick || f.Tick >= t.EndTick || (t.Targets & TargetMask.Player) == 0) continue;
                if (edge) { TrajectoryMarks(t, f.Tick); continue; }
                int before = bands.Count;
                CollectBands(f, i, t);
                if (t.Path.Kind == TrajectoryKind.Falling && f.Tick < t.StartTick)
                    fallingLocks.Add(t);
                if (f.Tick < t.StartTick || bands.Count != before || Blocked(t)) continue;
                if (t.Path.Kind == TrajectoryKind.Falling)
                {
                    foreach (var locked in fallingLocks)
                        if (t.ActivationId == locked.ActivationId && Same(t.Source, locked.Source))
                            CollectBands(f, i, locked, true);
                }
                else if (t.Path.Kind == TrajectoryKind.Ballistic)
                    CollectBands(f, i, t, true);
            }
            foreach (var band in bands)
            {
                var t = w.Threats[band.Index];
                bool hot = !band.Forecast && f.Tick >= t.StartTick;
                float l = band.L, r = band.R, top = band.T, b = band.B;
                float width = r - l, h = b - top, mid = (l + r) / 2;
                if (!edge)
                {
                    Box(l, top, r, b, hot ? 0xf2371fad : 0xee35145c);
                    if (t.Shape == ShapeKind.Brazier && hot)
                    {
                        draw("dp_scorch_zone", mid, (b + top) / 2, width, h);
                        draw(Flames[f.Tick / 6 % 4], mid, b - 17, 26, 34);
                    }
                    continue;
                }
                float time = hot ? 1 : Fraction((f.Tick - t.LockTick) / (float)Math.Max(1, t.StartTick - t.LockTick));
                float line = Math.Min(h, 2);
                Box(l, top, r, top + 1, Red);
                Box(l, b - line, r, b, Red);
                bool low = t.Shape is ShapeKind.LowCharge or ShapeKind.Log or ShapeKind.Bayonet;
                bool area = t.Shape is ShapeKind.Barrel or ShapeKind.Brazier or ShapeKind.FireZone or
                    ShapeKind.FallingColumn or ShapeKind.Lob;
                if (low && h >= 5)
                {
                    for (float x = l + 5; x < r - 4; x += 18)
                    {
                        Line(x - 3, b - 2, x, b - 5, Ivory);
                        Line(x, b - 5, x + 3, b - 2, Ivory);
                    }
                }
                else if (area)
                {
                    Box(l, top, l + 1, b, Red);
                    Box(r - 1, top, r, b, Red);
                    for (float x = l + 3; x < r - 5; x += 11)
                        Line(x, b - 1, x + 4, top + 1, 0xffaaa7bd);
                }
                else if (t.Shape == ShapeKind.AxeWedge)
                {
                    for (int i = 0; i < 5; i++)
                        draw("-", l + width * (i + .5f) / 5, top + h / 4, width / 10, h / 2, false, Ivory);
                }
                else
                {
                    float step = t.Shape == ShapeKind.ShieldBash ? 9 : 18;
                    for (float x = l; x < r; x += step)
                        Box(x, (top + b - line) / 2, Math.Min(r, x + step / 2), (top + b + line) / 2, 0xffada3cc);
                }
                float cap = Math.Min(3, width / 2), inset = (width / 2 - cap) * time;
                uint color = t.Counterable && t.StartTick - f.Tick <= 8 ? Gold : Ivory;
                Box(l + inset, top, l + inset + cap, b, color);
                Box(r - inset - cap, top, r - inset, b, color);
            }
        }

        void TrajectoryMarks(in Threat t, int tick)
        {
            var path = t.Path;
            var end = Blocked(t) ? t.ClipPoint : path.End;
            var q = Screen(end);
            if (path.Kind == TrajectoryKind.Ballistic)
            {
                int count = ArcSteps(t);
                for (int i = Math.Max(0, tick - t.StartTick); i < count; i += 3)
                {
                    var p = Screen(Arc(path, i));
                    draw("-", p.X, p.FootY, 3, 2, false, Red);
                }
                draw("-", q.X, q.FootY, 7, 7, false, Red, 45);
                draw("-", q.X, q.FootY, 4, 4, false, Ink, 45);
            }
            else if (t.Shape == ShapeKind.GunLine || t.Shape == ShapeKind.Arrow ||
                t.Shape == ShapeKind.FallingColumn || t.Shape == ShapeKind.Bayonet)
            {
                var p = Screen(path.Start);
                if (path.Start.X == 0 && path.End.X == 0 && path.Start.Y == 0)
                {
                    // The M0 stationary geometry samples omit Path.
                    int z = (t.Bounds.Z0 + t.Bounds.Z1) / 2, y = (t.MinY + t.MaxY) / 2;
                    p = Screen(Point(t.Facing < 0 ? t.Bounds.X1 : t.Bounds.X0, z, y));
                    if (!Blocked(t)) q = Screen(Point(t.Facing < 0 ? t.Bounds.X0 : t.Bounds.X1, z, y));
                }
                float dx = q.X - p.X, dy = q.FootY - p.FootY;
                float len = Math.Max(Math.Abs(dx), Math.Abs(dy));
                if (tick >= t.StartTick)
                    Line(p.X, p.FootY, q.X, q.FootY, Ivory, 2);
                else
                    for (float i = 0; i < len; i += 14)
                    {
                        float a = i / len, b = Math.Min(1, (i + 6) / len);
                        Line(p.X + dx * a, p.FootY + dy * a, p.X + dx * b, p.FootY + dy * b, 0xff8569de);
                    }
                draw("-", p.X, p.FootY, 2, Math.Max(3, (t.MaxY - t.MinY) / (float)Unit), false, Red);
                draw("-", q.X, q.FootY, 2, 6, false, Red);
            }
            if (Blocked(t)) draw("-", q.X, q.FootY, 4, 4, false, Ivory, 45);
        }

        void Missile(WorldFrame w, ProjectileView item, ScreenPoint p, int tick)
        {
            float x = p.X, y = p.FootY;
            var prev = Screen(item.Previous);
            for (int i = 0; i < w.ThreatCount; i++)
            {
                var t = w.Threats[i];
                if (t.ActivationId != item.ActivationId || !Same(t.Source, item.Source)) continue;
                switch (t.Shape)
                {
                    case ShapeKind.Log:
                        draw("-", x, y, 18, 12, false, Ink);
                        draw("-", x, y, 14, 10, false, 0xca7951ff);
                        draw("-", x, y, 7, 3, false, 0x633221ff, 12 * (tick % 30));
                        break;
                    case ShapeKind.Arrow:
                    case ShapeKind.LowCharge:
                        Line(prev.X, prev.FootY, x, y, Ivory, 2);
                        draw("-", x, y, 5, 5, false, Red, 45);
                        break;
                    case ShapeKind.FallingColumn:
                        if (t.Source.Kind == EntityKind.Mechanism &&
                            Mechanism(w, t.Source.Id).Kind == MechanismKind.FallingBrick)
                        {
                            draw("-", x, y - 5, 19, 10, false, 0x958074ff);
                            draw("-", x, y - 3, 13, 2, false, Ink);
                        }
                        else draw(Flames[tick / 6 % 4], x, y - 10, 19, 28);
                        break;
                    case ShapeKind.Lob:
                        draw("-", x, y, 9, 9, false, Red, 45);
                        draw("-", x, y, 4, 4, false, Ivory, 45);
                        break;
                }
                return;
            }
            draw("-", x, y, 4, 4, false, Ivory);
        }
    }
}
