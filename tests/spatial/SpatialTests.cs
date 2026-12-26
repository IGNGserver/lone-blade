using System;
using System.IO;
using System.Linq;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.Json.Serialization;
using Westward.Contracts;
using Westward.Spatial;

static class SpatialTests
{
    const int P = WorldUnits.Pixel;
    static readonly MotionSpec Spec = MotionSpec.Player;
    static readonly ISpatialQueries Spatial = new SpatialQueries();
    static readonly JsonSerializerOptions Options = new JsonSerializerOptions {
        IncludeFields = true, Converters = { new JsonStringEnumConverter() }
    };
    static int checks;
    static T Read<T>(JsonNode node) => node.Deserialize<T>(Options);
    static void Check(bool ok, string why)
    {
        if (!ok) throw new Exception(why);
        checks++;
    }

    static WorldPoint Pos(int x, int z = 0, int y = 0) => new WorldPoint { X = x*P, Z = z*P, Y = y*P };
    static BodyState Ground(int x = 300) => new BodyState { Foot = Pos(x), SupportId = 1, Facing = 1 };
    static SurfaceState Floor(int id = 1, int top = 0, int from = 0, int to = 640) =>
        new SurfaceState { Enabled = true, Definition = new SurfaceDef {
            Id = id, TopY = top*P, Thickness = 8*P, BlocksShots = true,
            Bounds = new XZRect { X0 = from*P, X1 = to*P, Z0 = -16*P, Z1 = 16*P }
        }};
    static readonly SurfaceState[] Flat = { Floor() };
    static MotionResult Step(BodyState b, TickInput input = default, SurfaceState[] surfaces = null) =>
        Spatial.StepBody(Spec, b, input, new CollisionSnapshot(1, 0, surfaces ?? Flat));

    static MotionResult StepR3(BodyState b, TickInput input = default, SurfaceState[] surfaces = null) =>
        Spatial.StepBody(MotionSpec.PlayerRound3, b, input, new CollisionSnapshot(1, 0, surfaces ?? Flat));

    static void Actions(JsonNode inputs)
    {
        var samples = inputs["Samples"].AsArray().Select(a => Read<TickInput>(a["Expected"])).ToArray();
        foreach (bool full in new[] { false, true })
        {
            var b = Ground();
            int peak = 0, n = 0;
            do
            {
                var i = n == 0 ? samples[full ? 1 : 0] : new TickInput { JumpHeld = full, X = full ? -1 : 1 };
                var m = Step(b, i);
                b = m.Body;
                peak = Math.Max(peak, b.Foot.Y);
                if (++n == 1) Check(b.Foot.Y == 1456 && b.CoyoteTicks == 0 && m.Contacts.HasFlag(Contacts.Launched), "launch");
                if (b.SupportId != 0) Check(m.LandingSpeed > 0 && m.Contacts.HasFlag(Contacts.Landed), "landing");
            } while (n < 50 && b.SupportId == 0);
            Check(n == (full ? 38 : 22) && peak == (full ? 13984 : 4768), $"jump {full}: {peak} / {n}");
            Check(!full || b.Foot.X == 300*P - 125*P*38/60, "travel remainder");
            Check(Step(b, samples[2]).Body.SupportId == 1, "held never repeats");
        }
        var both = Step(Ground(), samples[4]);
        Check(both.Body.SlideBufferTicks == 0 && both.Body.SlideCooldownTicks == 0 && both.Body.Foot.Y > 0, "jump wins");
        var slide = Step(Ground(), samples[3]).Body;
        for (int n = 2; n <= 6; n++)
            slide = Step(slide, new TickInput { X = -1, Y = 1, JumpPressed = n == 6 }).Body;
        Check(slide.SlideTicks == 11 && slide.Foot.X == 300*P + 6*1472 && slide.Foot.Z > 0, "lock and steer");
        var cancel = Step(slide, new TickInput { X = -1 });
        Check(cancel.Body.Facing == -1 && cancel.Body.SlideTicks == 0 && cancel.Body.SlideCooldownTicks == 75 &&
            cancel.Displacement.X == -533 && cancel.Displacement.Y == 1456, "cancel after six");
        var b2 = Ground();
        for (int n = 0; n <= 81; n++)
        {
            b2 = Step(b2, n == 0 || n >= 80 ? samples[3] : default).Body;
            Check(b2.SlideTicks == (n == 81 ? 16 : Math.Max(0, 16-n)), "slide / cooldown " + n);
        }
        var edge = new[] { Floor(to: 300) };
        var off = Step(Ground(304), new TickInput { X = 1 }, edge);
        Check(off.Contacts.HasFlag(Contacts.LeftSupport) && off.Body.CoyoteTicks == 6, "edge");
        Check(Step(Ground(304), samples[3], edge).Body.SlideTicks == 0, "no air protection");
        var fall = off.Body;
        for (int n = 1; n <= 7; n++)
        {
            var m = Step(fall, samples[0], edge);
            Check(m.Contacts.HasFlag(Contacts.Launched) == (n <= 6), "coyote " + n);
            fall = Step(fall, default, edge).Body;
        }
        for (int n = 0; n < 30; n++) fall = Step(fall, default, edge).Body;
        Check(Step(fall, default, edge).Contacts.HasFlag(Contacts.OutOfBounds), "no invisible floor");
        for (int before = 5; before <= 7; before++)
        foreach (bool jump in new[] { true, false })
        {
            var b = new BodyState { Foot = Pos(300) };
            b.Foot.Y = 40*(before+1)*(before+2);
            for (int i = 0; i <= before; i++) b = Step(b, i == 0 ? samples[jump ? 0 : 3] : default).Body;
            Check(b.SupportId == 1 && b.Foot.Y == 0, "accept without moving on landing");
            var next = Step(b);
            Check((jump ? next.Body.Foot.Y > 0 : next.Body.SlideTicks > 0) == (before < (jump ? 7 : 6)), "buffer " + before);
        }
        var pause = Step(slide, new TickInput { Interrupt = true }).Body;
        Check(pause.JumpBufferTicks == 0 && pause.SlideTicks == slide.SlideTicks, "interrupt freeze");
        var diagonal = Step(Ground(), new TickInput { X = 1, Y = 1 });
        Check(diagonal.Displacement.X == 125*181/60 && diagonal.Displacement.Z == 58*181/60, "diagonal");
        bool invalid = false;
        try { Step(Ground(), new TickInput { X = float.NaN }); }
        catch (ArgumentOutOfRangeException) { invalid = true; }
        Check(invalid, "invalid axis");
    }

    static void Platforms(JsonNode fixture)
    {
        var surfaces = Read<SurfaceDef[]>(fixture["Layout"]["Surfaces"])
            .Select(d => new SurfaceState { Definition = d, Enabled = true }).ToArray();
        var world = new CollisionSnapshot(1, 0, surfaces);
        var bodies = Read<BodyView[]>(fixture["Bodies"]);
        for (int i = 0; i < bodies.Length; i++)
        {
            var shadow = SpatialQueries.Shadow(bodies[i].Foot, world);
            Check(shadow.SurfaceId == bodies[i].Shadow.SurfaceId &&
                Spatial.Project(bodies[i].Foot, default).FootY == (int)fixture["ExpectedFootY"][i] &&
                Spatial.Project(shadow.Point, default).FootY == (int)fixture["ExpectedShadowY"][i], "shadow " + i);
        }
        var camera = Spatial.Project(Pos(300, -5, 36), new CameraState { X = 10*P, Lift = 3*P });
        Check(camera.X == 290 && camera.FootY == 268, "camera signs");
        Check(SpatialQueries.Shadow(Pos(300), default).SurfaceId == 0, "no phantom shadow");

        var b = Ground();
        for (int i = 0; i < 38; i++)
            b = Step(b, new TickInput { JumpPressed = i == 0, JumpHeld = true }, surfaces).Body;
        Check(b.SupportId == 2 && b.Foot.Y == 36*P, "jump through and land");
        for (int i = 0; i < 80; i++) b = Step(b, new TickInput { X = 1 }, surfaces).Body;
        Check(b.SupportId == 1 && b.Foot.Y == 0, "walk down");
        var roof = new[] { Floor(), Floor(2, 54) };
        var m = Step(Ground(), new TickInput { JumpPressed = true, JumpHeld = true }, roof);
        Check(m.Contacts.HasFlag(Contacts.Ceiling) && m.Body.Foot.Y == 4*P && m.Body.Velocity.Y == 0, "head bump");
        var box = new[] { Floor(), Floor(2, 24, 306, 340) };
        m = Step(Ground(), new TickInput { SlidePressed = true }, box);
        Check(m.Contacts.HasFlag(Contacts.Side) && m.Body.Foot.X == 301*P, "solid wall");

        var bridge = Floor(3, 10);
        bridge.Offset = Pos(2, 1, -2);
        b = new BodyState { Foot = Pos(300, 0, 10), SupportId = 3 };
        m = Step(b, default, new[] { bridge });
        Check(m.Body.Foot.Equals(Pos(302, 1, 8)) && m.Body.SupportId == 3, "ride XYZ");
        bridge.Offset = Pos(0, 0, 5);
        b = new BodyState { Foot = Pos(300, 0, 13) };
        m = Step(b, default, new[] { bridge });
        Check(m.Body.Foot.Y == 15*P && m.LandingSpeed == 5*P+80 && m.Body.SupportId == 3, "relative landing");
        b = new BodyState { Foot = Pos(300, 0, 30), Velocity = Pos(0, 0, -40) };
        var stack = new[] { Floor(2, 15), Floor(4, 20), Floor(3, 20) };
        Check(Step(b, default, stack).Body.SupportId == 3 &&
            Step(b, default, stack.Reverse().ToArray()).Body.SupportId == 3, "first top then id");
    }

    static void Geometry(JsonNode fixture)
    {
        var gun = Read<Threat>(fixture["Gun"]);
        var log = Read<Threat>(fixture["Log"]);
        HitResult Query(Threat t, WorldPoint p, SurfaceState[] surfaces = null, WorldPoint? previous = null, int tick = 96) =>
            Spatial.Query(new HitQuery { Threat = t, PreviousFoot = previous ?? p, Foot = p,
                TargetGroup = TargetMask.Player, Height = (int)fixture["Height"] },
                new CollisionSnapshot(tick, 0, surfaces ?? Flat));
        foreach (var row in fixture["Cases"].AsArray())
        {
            var p = new WorldPoint { X = (int)row[1], Z = (int)row[2], Y = (int)row[3] };
            var result = Query((string)row[0] == "Gun" ? gun : log, p);
            Check(result.Reason == Read<HitReason>(row[4]), "locked " + row + " got " + result.Reason);
        }
        Check(Query(gun, Pos(300), tick: 97).Reason == HitReason.Inactive, "end exclusive");
        var mirror = gun;
        mirror.Facing = -1;
        Check(Query(mirror, Pos(440)).Reason == HitReason.Hit &&
            Query(mirror, Pos(200)).Reason == HitReason.OutsideX, "local reach");
        mirror.Bounds.X0 = WorldUnits.MinX;
        mirror.Bounds.Z1 = WorldUnits.MaxZ;
        Check(Query(mirror, Pos(25, 12)).Reason == HitReason.Hit, "closed edge");
        var b = Ground();
        for (int i = 0; i < 6; i++) b = Step(b, new TickInput { Y = 1 }).Body;
        Check(Query(gun, b.Foot).ExitDirection.Z == 1, "walk out in Z");
        b = Ground();
        for (int i = 0; i < 3; i++) b = Step(b, new TickInput { JumpPressed = i == 0, JumpHeld = true }).Body;
        Check(Query(log, b.Foot).ExitDirection.Y == 1, "jump over log");
        var arrow = gun;
        arrow.Shape = ShapeKind.Arrow;
        arrow.Path = Read<Trajectory>(fixture["Arrow"]);
        foreach (var row in fixture["Sweep"].AsArray())
        {
            int? block = (int?)row["BlockX"];
            var walls = block.HasValue ? new[] { Floor(3, 30, block.Value/P, 301) } : Flat;
            var hit = Query(arrow, Pos((int)row["TargetX"]/P), walls);
            Check(hit.Reason == Read<HitReason>(row["Expected"]) && hit.Impact.X == (int)row["ImpactX"], "sweep");
        }
        var same = Query(arrow, Pos(300), new[] { Floor(6, 30, 300), Floor(4, 30, 300) });
        Check(same.Reason == HitReason.Blocked && same.BlockedBy.Id == 4, "cover wins ties");
        var moving = Query(arrow, Pos(290), previous: Pos(310));
        Check(moving.Reason == HitReason.Hit && 2*moving.TimeNumerator == moving.TimeDenominator &&
            moving.Impact.X == 300*P, "relative arrow");
        var slope = gun;
        slope.Path.Start = Pos(200, 0, 27);
        slope.Path.End = Pos(440, 0, 99);
        Check(Query(slope, Pos(320)).Reason == HitReason.OutsideY &&
            Query(slope, Pos(320, 0, 36)).Reason == HitReason.Hit, "slanted gun");
        var lob = arrow;
        lob.Shape = ShapeKind.Lob;
        lob.Path = new Trajectory { Start = Pos(290, 0, 50), Velocity = Pos(10, 0, -6),
            Gravity = -4*P, Kind = TrajectoryKind.Ballistic };
        lob.Bounds = default;
        lob.MinY = lob.MaxY = 0;
        Check(Query(lob, Pos(300)).Impact.Equals(Pos(300, 0, 40)), "ballistic gravity first");
    }

    static void MovingCover()
    {
        var wall = Floor(5, 30, 310, 311);
        wall.Offset.X = -20*P;
        var world = new CollisionSnapshot(1, 0, new[] { wall });
        var result = SpatialQueries.Trace(Pos(290, 0, 25), Pos(310, 0, 25), 6, world, true);
        Check(result.Reason == HitReason.Blocked && result.Impact.X == 300*P &&
            result.BlockedBy.Id == 5 && result.TimeNumerator*2 == result.TimeDenominator, "moving cover");
        wall.Definition.Kind = SurfaceKind.OneWay;
        wall.Definition.BlocksShots = false;
        world = new CollisionSnapshot(1, 0, new[] { wall });
        Check(SpatialQueries.Trace(Pos(290, 0, 25), Pos(310, 0, 25), 6, world, true).Reason == HitReason.None,
            "non-blocking one-way");
        var log = new Threat {
            StartTick = 0, EndTick = 2, Shape = ShapeKind.Log, Targets = TargetMask.Player,
            Bounds = new XZRect { X0 = 280*P, X1 = 320*P, Z0 = -5*P, Z1 = 5*P },
            MinY = 0, MaxY = 12*P, Path = new Trajectory { Kind = TrajectoryKind.Segment,
                Start = Pos(300, 0, 6), End = Pos(302, 0, 6) }
        };
        var q = new HitQuery { Threat = log, PreviousFoot = Pos(310), Foot = Pos(310),
            TargetGroup = TargetMask.Player, Height = 42*P };
        world = new CollisionSnapshot(1, 0, new[] { Floor(2, 10, 304, 306) });
        Check(Spatial.Query(q, world).Reason == HitReason.Blocked, "wide log cannot reach through a wall");
    }

    static void Route()
    {
        // Start on solid ground, cross a 42 px clear gap and stop without
        // coyote, slide, upgrades or a reset. Test a five-tick takeoff window.
        var surfaces = new[] { Floor(to: 300), Floor(2, 0, 342) };
        for (int delay = 0; delay < 5; delay++)
        {
            var b = Ground(283);
            for (int tick = 0; tick < delay + 38 + 12; tick++)
            {
                if (tick == delay) Check(b.SupportId == 1 && b.Foot.X + Spec.HalfX <= 300*P, "ground takeoff");
                var m = Step(b, new TickInput { JumpPressed = tick == delay,
                    JumpHeld = tick >= delay, X = tick < delay + 38 ? 1 : 0 }, surfaces);
                b = m.Body;
            }
            Check(b.SupportId == 2 && b.Foot.X - Spec.HalfX >= 348*P && b.StableTicks >= 12,
                "safe landing " + delay);
        }
        surfaces[1] = Floor(2, 0, 410);
        var fail = Ground(290);
        for (int i = 0; i < 80; i++)
            fail = Step(fail, new TickInput { JumpPressed = i == 0, JumpHeld = true, X = 1 }, surfaces).Body;
        Check(fail.SupportId == 0 && fail.Foot.Y < SpatialQueries.FallLimit, "unreachable gap");
    }

    static void Replay()
    {
        var ledge = Floor(3, 36, 265, 335);
        ledge.Definition.Kind = SurfaceKind.OneWay;
        var surfaces = new[] { Floor(), Floor(2, 24, 350, 420), ledge };
        var reversed = surfaces.Reverse().ToArray();
        for (int seed = 1; seed <= 1000; seed++)
        {
            uint state = (uint)seed;
            var a = Ground(200 + seed % 140);
            var b = a;
            for (int tick = 0; tick < 120; tick++)
            {
                state = unchecked(state * 1664525u + 1013904223u);
                var input = new TickInput { X = ((int)(state >> 24) - 128)/128f,
                    Y = ((int)((state >> 16) & 255) - 128)/128f,
                    JumpPressed = (state & 31) == 1, JumpHeld = (state & 128) != 0, SlidePressed = (state & 63) == 0 };
                var one = Spatial.StepBody(Spec, a, input, new CollisionSnapshot(tick, 0, surfaces));
                var two = Spatial.StepBody(Spec, b, input, new CollisionSnapshot(tick, 0, reversed));
                if (!one.Equals(two) || one.Body.Foot.Y < 0 || one.Body.Foot.Z < WorldUnits.MinZ ||
                    one.Body.Foot.Z > WorldUnits.MaxZ || one.Body.Foot.X < WorldUnits.MinX || one.Body.Foot.X > WorldUnits.MaxX)
                    throw new Exception($"replay seed={seed}, tick={tick}");
                a = one.Body;
                b = two.Body;
            }
        }
        Console.WriteLine("PASS M1 replay: seeds 1..1000 x 120 ticks, reversed surface order");
    }

    static void DoubleJump()
    {
        var aerial = new[] { Floor(), Floor(2, 76, 260, 360) };
        aerial[1].Definition.Kind = SurfaceKind.OneWay;

        // 1. Holding jump from ground never auto-triggers air jump; fresh JumpPressed at apex reaches Y=76.
        var b = Ground();
        int peak = 0;
        bool sawAirJump = false;
        for (int t = 0; t < 55; t++)
        {
            var input = new TickInput {
                JumpPressed = t == 0 || t == 18,
                JumpHeld = t < 17 || t >= 18
            };
            var m = StepR3(b, input, aerial);
            b = m.Body;
            peak = Math.Max(peak, b.Foot.Y);
            if (t < 18) Check(!m.Contacts.HasFlag(Contacts.AirJumped) && b.AirJumpsRemaining == 1, "hold never auto-fires");
            if (t == 18)
            {
                sawAirJump = true;
                Check(m.Contacts.HasFlag(Contacts.Launched | Contacts.AirJumped) && b.AirJumpsRemaining == 0, "air jump");
            }
            if (t > 18 && t < 36 && m.Body.SupportId == 0)
            {
                // Attempting a 3rd jump in mid-air fails while AirJumpsRemaining == 0.
                var third = StepR3(b, new TickInput { JumpPressed = true, JumpHeld = true }, aerial);
                Check(!third.Contacts.HasFlag(Contacts.AirJumped), "no triple jump");
            }
            if (b.SupportId == 2) break;
        }
        Check(sawAirJump && peak > 95 * P && b.SupportId == 2 && b.Foot.Y == 76 * P && b.AirJumpsRemaining == 1,
            $"aerial landing peak={peak} support={b.SupportId} air={b.AirJumpsRemaining}");

        // 2. Coyote jump preserves the 1 air jump, then mid-air JumpPressed consumes it.
        var edge = new[] { Floor(to: 300) };
        var coyoteBody = StepR3(Ground(304), new TickInput { X = 1 }, edge).Body;
        Check(coyoteBody.CoyoteTicks == 6 && coyoteBody.AirJumpsRemaining == 1, "coyote setup");
        var coyoteJump = StepR3(coyoteBody, new TickInput { JumpPressed = true, JumpHeld = true }, edge);
        Check(coyoteJump.Contacts.HasFlag(Contacts.Launched) && !coyoteJump.Contacts.HasFlag(Contacts.AirJumped) &&
            coyoteJump.Body.AirJumpsRemaining == 1, "coyote preserves air jump");
        var mid = coyoteJump.Body;
        for (int t = 0; t < 10; t++) mid = StepR3(mid, new TickInput { JumpHeld = true }, edge).Body;
        var second = StepR3(mid, new TickInput { JumpPressed = true, JumpHeld = true }, edge);
        Check(second.Contacts.HasFlag(Contacts.AirJumped) && second.Body.AirJumpsRemaining == 0, "post-coyote air jump");

        // 3. Tapped air jump clamps to ReleaseSpeed.
        var airTap = StepR3(mid, new TickInput { JumpPressed = true, JumpHeld = false }, edge);
        Check(airTap.Contacts.HasFlag(Contacts.AirJumped) &&
            airTap.Body.Velocity.Y == MotionSpec.PlayerRound3.ReleaseSpeed, "tapped air jump release");
    }

    static void Main(string[] args)
    {
        JsonNode Fixture(string name) => JsonNode.Parse(File.ReadAllText(Path.Combine(args[0], name + ".json")));
        Actions(Fixture("input-jump-slide"));
        Platforms(Fixture("platforms"));
        Geometry(Fixture("locked-geometry"));
        MovingCover();
        Route();
        Replay();
        DoubleJump();
        Console.WriteLine($"PASS M1: {checks} action, platform, projection, hit and sweep assertions");
    }
}
