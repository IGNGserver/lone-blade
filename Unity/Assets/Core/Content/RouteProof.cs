using System;
using System.Collections.Generic;
using System.Linq;
using Westward.Contracts;
using Westward.Spatial;

namespace Westward.Content
{
    // Bounded template language: ordered, reversible stops. Optional moving surfaces
    // and periodic hazards must be disjoint from the certificate for their entire sweep.
    // Thus a broken brick, a released plate or any bridge phase cannot invalidate it.
    public static class RouteProof
    {
        const int P = WorldUnits.Pixel;
        // A shield at 42 px/s needs 843 ticks to cross the playable width.
        const int Settle = 12, MaxLeg = 900;
        static readonly SpatialQueries Space = new SpatialQueries();

        internal static void Require(bool ok, string path)
        {
            if (!ok) throw new ArgumentException(path);
        }

        static BodyState Start(Anchor a, in MotionSpec spec) => new BodyState {
            Foot = a.Foot, SupportId = a.SurfaceId, Facing = 1, StableTicks = Settle,
            AirJumpsRemaining = spec.MaxAirJumps
        };

        static BodyState Start(Anchor a) => Start(a, MotionSpec.Player);

        internal static bool Stable(WorldPoint p, SurfaceDef s) =>
            s.MechanismId == 0 && p.Y == s.TopY &&
            p.X >= s.Bounds.X0 + 11 * P && p.X <= s.Bounds.X1 - 11 * P &&
            p.Z >= s.Bounds.Z0 + 2 * P && p.Z <= s.Bounds.Z1 - 2 * P;

        static bool At(in BodyState b, Anchor a) =>
            b.SupportId == a.SurfaceId && b.Foot.Y == a.Foot.Y &&
            Math.Abs(b.Foot.X - a.Foot.X) < P / 8 && Math.Abs(b.Foot.Z - a.Foot.Z) < P / 8;

        static float Axis(int delta, int speed) => Math.Max(-1f, Math.Min(1f, delta * 60f / (speed * P)));

        // Resolve the whole swept band conservatively. A certificate never gets to
        // rely on a guessed timer, immunity, a launch pad or a destructible floor.
        static bool Clear(in BodyState b, RoomLayout room)
        {
            foreach (var m in room.Mechanisms)
            {
                if (m.Kind == MechanismKind.Lever || m.Kind == MechanismKind.Winch ||
                    m.Kind == MechanismKind.Plate) continue;
                // Manual ignition is optional. The compiler rejects timer/pressure
                // ignition in rooms with barrels. M3 tests also fire the winch.
                if (m.Kind == MechanismKind.Barrel && m.PeriodTicks == 0) continue;
                var r = m.Area;
                if (b.Foot.X + 5 * P > r.X0 + Math.Min(0, m.Travel.X) &&
                    b.Foot.X - 5 * P < r.X1 + Math.Max(0, m.Travel.X) &&
                    b.Foot.Z + 2 * P > r.Z0 + Math.Min(0, m.Travel.Z) &&
                    b.Foot.Z - 2 * P < r.Z1 + Math.Max(0, m.Travel.Z)) return false;
            }
            return true;
        }

        static bool Tick(RoomLayout room, SurfaceState[] surfaces, in MotionSpec spec,
            ref BodyState body, TickInput input, int tick, List<RouteStep> record)
        {
            if (input.JumpPressed && body.SupportId == 0 && body.CoyoteTicks == 0 && body.AirJumpsRemaining <= 0)
                return false;
            var result = Space.StepBody(spec, body, input, new CollisionSnapshot(tick, 0, surfaces));
            body = result.Body;
            if ((result.Contacts & (Contacts.OutOfBounds | Contacts.Ceiling | Contacts.Side)) != 0 ||
                !Clear(body, room)) return false;
            if ((result.Contacts & Contacts.Landed) != 0)
            {
                foreach (var s in surfaces)
                    if (s.Definition.Id == body.SupportId && !Stable(body.Foot, s.Definition)) return false;
            }
            if (record == null) return true;
            int last = record.Count - 1;
            if (last >= 0 && !input.JumpPressed && !input.UsePressed && !input.FireHeld)
            {
                var previous = record[last];
                var i = previous.Input;
                if (!i.JumpPressed && !i.UsePressed && !i.FireHeld && i.X == input.X && i.Y == input.Y &&
                    i.JumpHeld == input.JumpHeld && previous.EndSurfaceId == body.SupportId)
                {
                    previous.Ticks++;
                    record[last] = previous;
                    return true;
                }
            }
            record.Add(new RouteStep { Input = input, Ticks = 1, EndSurfaceId = body.SupportId });
            return true;
        }

        static bool TryLeg(RoomLayout room, SurfaceState[] surfaces, MotionSpec spec, BodyState start,
            Anchor end, int jump, int jump2, bool hold, List<RouteStep> record, out BodyState body, out int ticks)
        {
            body = start;
            int still = 0;
            int lastJump = Math.Max(jump, jump2);
            for (ticks = 0; ticks < MaxLeg; ticks++)
            {
                int dx = end.Foot.X - body.Foot.X, dz = end.Foot.Z - body.Foot.Z;
                bool press1 = ticks == jump;
                bool press2 = jump2 >= 0 && ticks == jump2;
                bool held = hold && jump >= 0 && ticks >= jump && ticks != jump2 - 1;
                var intent = new TickInput {
                    X = Axis(dx, spec.WalkPixelsPerSecond), Y = Axis(dz, spec.DepthPixelsPerSecond),
                    JumpPressed = press1 || press2, JumpHeld = held
                };
                if (Math.Abs(dx) < P / 8) intent.X = 0;
                if (Math.Abs(dz) < P / 8) intent.Y = 0;
                if (!Tick(room, surfaces, spec, ref body, intent, ticks, record)) return false;
                still = At(body, end) && intent.X == 0 && intent.Y == 0 ? still + 1 : 0;
                if (still == Settle && ticks > lastJump) { ticks++; return true; }
                if (still >= Settle && ticks < lastJump) return false;
                if (ticks >= lastJump && intent.X == 0 && intent.Y == 0 &&
                    body.SupportId != 0 && body.SupportId != end.SurfaceId) return false;
            }
            return false;
        }

        static bool Find(RoomLayout r, SurfaceState[] surfaces, MotionSpec spec, BodyState start,
            Anchor end, bool canJump, List<RouteStep> record, out BodyState body, out int ticks, out TravelKind kind)
        {
            spec.CoyoteTicks = 0;
            kind = end.Foot.Y < start.Foot.Y ? TravelKind.Drop :
                end.Foot.Z != start.Foot.Z ? TravelKind.ChangeDepth : TravelKind.Walk;
            if (TryLeg(r, surfaces, spec, start, end, -1, -1, false, record, out body, out ticks)) return true;
            record?.Clear();
            if (!canJump) return false;
            kind = TravelKind.Jump;
            // Search actual launch ticks, closest to the midpoint first. A single
            // successful launch is insufficient. Require the full [-2,+2] window.
            int run = Math.Min(MaxLeg - 1, Math.Abs(end.Foot.X - start.Foot.X) * 60 / (P * spec.WalkPixelsPerSecond));
            int center = Math.Max(2, run / 2 - 18);
            for (int i = 0; i < 2 * (run + 4); i++)
            {
                int jump = center + (i % 2 == 0 ? i / 2 : -(i + 1) / 2);
                if (jump < 2 || jump > run + 2) continue;
                for (int mode = 0; mode < 2; mode++)
                {
                    bool hold = mode == 0;
                    bool ok = true;
                    for (int dt = -2; dt <= 2; dt++)
                        if (!TryLeg(r, surfaces, spec, start, end, jump + dt, -1, hold, null, out _, out _))
                        { ok = false; break; }
                    if (ok) return TryLeg(r, surfaces, spec, start, end, jump, -1, hold, record, out body, out ticks);
                }
            }
            if (spec.MaxAirJumps <= 0 || spec.DoubleJumpSpeed <= 0) return false;
            kind = TravelKind.DoubleJump;
            int maxStart = Math.Max(30, run + 4);
            int[] gaps = { 18, 16, 20, 14, 22, 12 };
            foreach (bool hold in new[] { true, false })
            {
                foreach (int gap in gaps)
                {
                    for (int i = 0; i < 2 * maxStart; i++)
                    {
                        int jump = center + (i % 2 == 0 ? i / 2 : -(i + 1) / 2);
                        if (jump < 4 || jump > maxStart) continue;
                        bool ok = true;
                        for (int dt = -2; dt <= 2; dt++)
                        {
                            if (!TryLeg(r, surfaces, spec, start, end, jump + dt, jump + dt + gap, hold, null, out _, out _))
                            { ok = false; break; }
                        }
                        if (ok) return TryLeg(r, surfaces, spec, start, end, jump, jump + gap, hold, record, out body, out ticks);
                    }
                }
            }
            return false;
        }

        static SurfaceState[] World(RoomLayout r) => r.Surfaces.Select(s =>
            new SurfaceState { Enabled = true, Definition = s }).ToArray();

        // Callers must re-evaluate changed topology at runtime. A player edge
        // alone is not a path for an axe, a shield or a slower jumping actor.
        public static bool TryTraverse(RoomBlueprint room, NavigationEdge edge, EnemyMotion enemy,
            out RouteStep[] route)
        {
            route = Array.Empty<RouteStep>();
            if (enemy.Motion.StandingHeight > edge.Clearance || edge.RequiredMechanism != 0 ||
                edge.Travel == TravelKind.Jump && !enemy.CanJump ||
                edge.Travel == TravelKind.DoubleJump && enemy.Motion.MaxAirJumps <= 0 ||
                !room.Edges.Contains(edge)) return false;
            var r = new RoomLayout { Surfaces = room.Surfaces.ToArray(), Mechanisms = room.Mechanisms.ToArray() };
            var from = room.Anchors.Single(a => a.Id == edge.FromAnchor);
            var to = room.Anchors.Single(a => a.Id == edge.ToAnchor);
            var steps = new List<RouteStep>();
            if (!Find(r, World(r), enemy.Motion, Start(from, enemy.Motion), to, enemy.CanJump, steps, out _, out _, out _))
                return false;
            route = steps.ToArray();
            return true;
        }

        // For a key, Targets identifies the reachable interception point and
        // DropAnchorId the subsequent pickup. Combat/HP is never simulated here.
        static int Dwell(RoomLayout r, Anchor a)
        {
            var o = r.Objective;
            if (o.Kind == ObjectiveKind.Hold && a.Id == o.DropAnchorId) return o.DurationTicks;
            if (o.Kind == ObjectiveKind.Key && a.Id == o.DropAnchorId) return 1;
            if (a.Id == r.Door.Id) return 1;
            foreach (var t in r.Targets)
                if (t.Kind != EntityKind.Actor && t.AnchorId == a.Id + (t.Kind == EntityKind.Prop ? 1 : 0))
                    return 1;
            return 0;
        }

        static TickInput ActionAt(RoomLayout r, Anchor a, SurfaceState[] surfaces)
        {
            if (Dwell(r, a) != 1) return default;
            if (r.Objective.Kind != ObjectiveKind.Destroy || a.Id == r.Door.Id)
                return new TickInput { UsePressed = true };
            var target = r.Anchors.Single(b => b.Id == a.Id + 1);
            var muzzle = a.Foot;
            var center = target.Foot;
            muzzle.Y += 26 * P;
            center.Y += 20 * P;
            Require(center.X > muzzle.X && center.X - muzzle.X <= 100 * P && center.Z == muzzle.Z &&
                SpatialQueries.Trace(muzzle, center, 1, new CollisionSnapshot(0, 0, surfaces)).Reason != HitReason.Blocked,
                $"Targets[{target.Id}] no clear shot");
            return new TickInput { AimX = 1, FireHeld = true, UseHeld = true };
        }

        internal static void Build(RoomLayout r) => Build(r, MotionSpec.Player);

        internal static void Build(RoomLayout r, MotionSpec spec)
        {
            var surfaces = World(r);
            var edges = new List<NavigationEdge>();
            var steps = new List<RouteStep>();
            var leg = new List<RouteStep>();
            var body = Start(r.Entry, spec);
            for (int i = 1; i < r.Anchors.Length; i++)
            {
                var a = r.Anchors[i - 1];
                var b = r.Anchors[i];
                leg.Clear();
                Require(Find(r, surfaces, spec, body, b, true, leg, out body, out int ticks, out var kind),
                    $"Edges {a.Id}->{b.Id} unreachable");
                steps.AddRange(leg);
                Add(a, b, kind, ticks);
                Require(Find(r, surfaces, spec, Start(b, spec), a, true, null, out _, out ticks, out kind),
                    $"Edges {b.Id}->{a.Id} no return");
                Add(b, a, kind, ticks);
                int dwell = Dwell(r, b);
                var action = ActionAt(r, b, surfaces);
                for (int n = 0; n < dwell; n++)
                    Require(Tick(r, surfaces, spec, ref body, action,
                        n, steps) && At(body, b), $"Anchors[{b.Id}] unsafe wait");
            }
            // Preserve the street underneath each one-way eave. The player
            // visits the upper stop, but a ground actor may walk past the same X.
            for (int i = 1; i < r.Anchors.Length - 1; i++)
            {
                var a = r.Anchors[i - 1];
                var b = r.Anchors[i + 1];
                var high = r.Anchors[i];
                if (a.Foot.Y != b.Foot.Y || high.Foot.Y <= a.Foot.Y ||
                    !r.Surfaces.Any(s => s.Id == high.SurfaceId && s.Kind == SurfaceKind.OneWay)) continue;
                if (Find(r, surfaces, spec, Start(a, spec), b, false, null, out _, out int along, out var kind))
                    Add(a, b, kind, along);
                if (Find(r, surfaces, spec, Start(b, spec), a, false, null, out _, out int back, out kind))
                    Add(b, a, kind, back);
            }
            r.Edges = edges.ToArray();
            r.SafeRoute = steps.ToArray();
            Replay(r, spec);

            void Add(Anchor from, Anchor to, TravelKind travel, int duration) => edges.Add(new NavigationEdge {
                Id = edges.Count + 1, FromAnchor = from.Id, ToAnchor = to.Id, Travel = travel,
                Ticks = duration, Clearance = spec.StandingHeight
            });
        }

        public static int Replay(RoomLayout room) => Replay(room, MotionSpec.Player);

        public static int Replay(RoomLayout room, in MotionSpec spec)
        {
            var b = Start(room.Entry, spec);
            var surfaces = World(room);
            int tick = 0, next = 1, wait = 0;
            foreach (var step in room.SafeRoute)
            {
                Require(step.Ticks > 0 && step.Ticks <= 3600, "SafeRoute.Ticks");
                for (int i = 0; i < step.Ticks; i++)
                {
                    if (++tick > 7200 || !Tick(room, surfaces, spec, ref b, step.Input, tick, null))
                        throw new ArgumentException($"SafeRoute failed at tick {tick}");
                    if (next >= room.Anchors.Length) throw new ArgumentException("SafeRoute after door");
                    var stop = room.Anchors[next];
                    if (!At(b, stop) || b.StableTicks < Settle) { wait = 0; continue; }
                    int dwell = Dwell(room, stop);
                    if (dwell == 1 && !step.Input.UsePressed && !step.Input.FireHeld) continue;
                    if (dwell == 1 && !step.Input.Equals(ActionAt(room, stop, surfaces)))
                        throw new ArgumentException($"SafeRoute wrong action at {stop.Id}");
                    if (++wait >= dwell) { next++; wait = 0; }
                }
                Require(b.SupportId == step.EndSurfaceId, "SafeRoute.EndSurfaceId");
            }
            Require(next == room.Anchors.Length && At(b, room.Door), "SafeRoute incomplete");
            return tick;
        }
    }
}
