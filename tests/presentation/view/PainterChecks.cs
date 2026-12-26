using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.Json;
using System.Text.Json.Serialization;
using Westward;
using Westward.Content;
using Westward.Contracts;
using Westward.Sim;
using Westward.Spatial;

// Share M4's private real-input campaign Pilot and setup in the test assembly.
static partial class Round2Checks
{
    const uint DangerFill = 0xee35145c, Hot = 0xf2371fad, Jade = 0x7cead3ff, Ivory = 0xffedcaff;
    struct Layer
    {
        public string Key;
        public float X, Y, W, H, Angle;
        public uint Color;
        public bool Flip;
        public bool Covers(float x, float y) =>
            x >= X - W / 2 && x < X + W / 2 && y >= Y - H / 2 && y < Y + H / 2;
    }
    static readonly List<Layer> layers = new List<Layer>(512);
    static readonly HashSet<string> art = new HashSet<string> { "-" };
    static readonly JsonSerializerOptions json = new JsonSerializerOptions {
        IncludeFields = true, Converters = { new JsonStringEnumConverter() }
    };
    static PixelPainter painter;
    static string fixtures, captures;
    static HudModel packet;

    static void Draw(string key, float x, float y, float w, float h, bool flip, uint color, float angle)
    {
        if (!art.Contains(key) || !float.IsFinite(x + y + w + h + angle) || w <= 0 || h <= 0)
            throw new Exception($"Invalid draw {key} {x}/{y} {w}x{h}");
        layers.Add(new Layer { Key = key, X = x, Y = y, W = w, H = h, Flip = flip, Color = color, Angle = angle });
    }

    static void Paint(Frame f, IReadOnlyList<SimEvent> events = null, RoomBlueprint blueprint = null)
    {
        layers.Clear();
        painter.Blueprint = blueprint;
        painter.Paint(f, events);
    }

    static void Capture(string name)
    {
        if (captures == null) return;
        File.WriteAllText(Path.Combine(captures, name + ".json"), JsonSerializer.Serialize(layers, json));
        if (packet != null)
            File.WriteAllText(Path.Combine(captures, name + ".hud"),
                JsonSerializer.Serialize(new { slots = packet.Slots, meta = JsonSerializer.Deserialize<JsonElement>(packet.MetaJson) }));
    }

    static JsonElement Sample(string file) =>
        JsonSerializer.Deserialize<JsonElement>(File.ReadAllText(Path.Combine(fixtures, file + ".json")));

    static Frame Platforms()
    {
        var sample = Sample("platforms");
        var layout = sample.GetProperty("Layout").Deserialize<RoomLayout>(json);
        var bodies = sample.GetProperty("Bodies").Deserialize<BodyView[]>(json);
        var surfaces = layout.Surfaces.Select(d => new SurfaceState { Definition = d, Enabled = true }).ToArray();
        // Actor views and bodies are deliberately out of order. Ignore spare capacity.
        var f = new Frame {
            Tick = 45, Room = 6, Phase = RunPhase.Combat, ActorCount = 3,
            Actors = new[] {
                new ActorView { Id = 3, Kind = ActorKind.Gunner }, new ActorView { Id = 1, Kind = ActorKind.Player },
                new ActorView { Id = 2, Kind = ActorKind.Axe }, new ActorView { Id = 4, Kind = ActorKind.Boss }
            },
            World = new WorldFrame { RoomInstance = 6, Bodies = bodies, BodyCount = bodies.Length,
                SurfaceCount = surfaces.Length, Surfaces = surfaces }
        };
        painter.BeginRun();
        Paint(f);
        var shadows = layers.Where(l => l.Key == "dp_shadow_contact").ToArray();
        Check(shadows.Select(l => (int)l.Y).SequenceEqual(sample.GetProperty("ExpectedShadowY").Deserialize<int[]>()),
            "projected shadows");
        Check(shadows[0].W == 52 && shadows[1].W == 70 && shadows[2].W == 52 && shadows[2].Color < uint.MaxValue,
            "full on support, airborne shrinks by distance to roof");
        var people = layers.Where(l => l.Key == "soldier_idle" || l.Key == "en_brk_walk" || l.Key == "en_gun_idle_0");
        Check(people.Select(l => (int)(l.Y + l.H / 2)).SequenceEqual(sample.GetProperty("ExpectedFootY").Deserialize<int[]>()),
            "body ID join and same Z stable order");
        bodies[0].Foot.Z = 5 * P;
        bodies[0].Foot.Y = 80 * P;
        bodies[0].SupportId = 0;
        bodies[0].Shadow.SurfaceId = 0;
        f.World.Camera = new CameraState { X = 10 * P, Lift = 8 * P };
        Paint(f);
        Check(layers.Count(l => l.Key == "dp_shadow_contact") == 2 &&
            layers.FindIndex(l => l.Key == "soldier_step" && l.X == 290 && l.Y + l.H / 2 == 239) >
            layers.FindIndex(l => l.Key == "en_gun_idle_0"), "depth beats jump, no false contact over gap");
        f.World.Camera = default;
        f.World.BodyCount = f.ActorCount = 0;
        return f;
    }

    static void Geometry(Frame f)
    {
        var sample = Sample("locked-geometry");
        var w = f.World;
        w.ThreatCount = 1;
        w.Threats = new Threat[2];
        var space = new SpatialQueries();
        int tests = 0;
        foreach (var row in sample.GetProperty("Cases").EnumerateArray())
        {
            var t = sample.GetProperty(row[0].GetString()).Deserialize<Threat>(json);
            w.Threats[0] = t;
            f.Tick = t.LockTick;
            Paint(f);
            var p = new WorldPoint { X = row[1].GetInt32(), Z = row[2].GetInt32(), Y = row[3].GetInt32() };
            var q = new HitQuery { Threat = t, Foot = p, PreviousFoot = p, TargetGroup = TargetMask.Player,
                Height = MotionSpec.Player.StandingHeight };
            var world = new CollisionSnapshot(t.StartTick, 0, w.Surfaces);
            bool hit = space.Query(q, world).Reason == HitReason.Hit;
            Check(hit == (row[4].GetString() == "Hit"), "M1 boundary");
            if (p.Y != 0 && p.Y != 36 * P) continue;
            var at = space.Project(p, w.Camera);
            Check(layers.Any(l => l.Color == DangerFill && l.Covers(at.X, at.FootY)) == hit, "floor tell." + row);
            tests++;
        }
        Check(tests == 10, "foot samples");
        var gun = sample.GetProperty("Gun").Deserialize<Threat>(json);
        gun.Path.Start = new WorldPoint { X = 200 * P, Y = 27 * P };
        gun.Path.End = new WorldPoint { X = 440 * P, Y = 63 * P };
        w.Threats[0] = gun;
        f.Tick = 90;
        Paint(f);
        Check(layers.Any(l => l.Color == DangerFill && l.Covers(375, 270)) &&
            !layers.Any(l => l.Color == DangerFill && l.Covers(375, 306)), "high section of rising line");
        gun.BlockedBy = new EntityRef { RoomInstance = 6, Kind = EntityKind.Surface, Id = 8 };
        gun.ClipPoint = new WorldPoint { X = 297 * P, Y = 41 * P };
        w.Threats[0] = gun;
        Paint(f);
        Check(layers.Where(l => l.Color == DangerFill).All(l => l.X + l.W / 2 <= 297) &&
            layers.Any(l => l.X == 297 && l.Y == 265 && l.Angle == 45), "clip before cover");
        f.Tick = gun.EndTick;
        Paint(f);
        Check(!layers.Any(l => l.Color == Hot || l.Color == DangerFill), "end exclusive");
        Console.WriteLine("PASS M1 projected layers, shadow anchor, gap, camera, Z order, 10 floor + 3 air samples, slope and clip");
    }

    static void Feedback(Frame f)
    {
        var w = f.World;
        w.ThreatCount = 0;
        w.Aim = new AimSolution { Mode = AimMode.Adjacent, Impact = new WorldPoint { X = 200 * P, Y = 30 * P },
            BlockedBy = new EntityRef { RoomInstance = 6, Id = 2, Kind = EntityKind.Surface } };
        w.BodyCount = 1;
        f.ActorCount = 3;
        var shot = new SimEvent { Seq = 1, Tick = f.Tick, RoomInstance = 6, Kind = SimEventKind.Shot, A = 1 };
        var events = new[] { shot, shot };
        painter.BeginRun();
        Paint(f, events);
        Check(layers.Count(l => l.Key == "hit_spark_0" && l.X == 200 && l.Y == 276) == 1 &&
            layers.Count(l => l.X == 200 && l.Y == 276 && Math.Abs(l.Angle) == 45) == 2, "one spark on blocker");
        int count = layers.Count;
        Paint(f, events);
        Check(layers.Count == count, "repeat batch exactly once");
        painter.ReducedFlash = true;
        Paint(f, events);
        Check(!layers.Any(l => l.Key is "hit_spark_0" or "muzzle_0"), "reduced flash");
        painter.ReducedFlash = false;
        f.Tick += 7;
        Paint(f, events);
        Check(!layers.Any(l => l.Key == "hit_spark_0"), "expired batch never replayed");
        painter.BeginRun();
        f.Tick = shot.Tick;
        Paint(f, events);
        Check(layers.Count(l => l.Key == "hit_spark_0") == 1, "retry sequence");
        w.RoomInstance++;
        Paint(f, events);
        Check(!layers.Any(l => l.Key == "hit_spark_0" || l.Key == "soldier_step"), "stale room excluded");
        Console.WriteLine("PASS aim impact, duplicate, retry, reduced flash and stale room");
    }

    static void Round3Feedback()
    {
        var f = Platforms();
        var w = f.World;
        f.ActorCount = w.BodyCount = 3;
        w.Aim = new AimSolution { Mode = AimMode.Melee, ManualLock = true,
            Target = new EntityRef { RoomInstance = 6, Kind = EntityKind.Actor, Id = 2 } };
        w.TutorialStep = 2;
        w.TutorialTarget = new WorldPoint { X = 288 * P };
        var events = new[] {
            new SimEvent { Seq = 1, Tick = f.Tick, RoomInstance = 6, Kind = SimEventKind.ShotHit, A = 2, C = 4 },
            new SimEvent { Seq = 2, Tick = f.Tick, RoomInstance = 6, Kind = SimEventKind.ShotHit, A = 3, C = 4 },
            new SimEvent { Seq = 3, Tick = f.Tick, RoomInstance = 6, Kind = Round2Events.MeleeSlash, A = 1, B = -1, C = 4, Value = 2 },
            new SimEvent { Seq = 4, Tick = f.Tick, RoomInstance = 6, Kind = Round2Events.DoubleJumped, A = 1 }
        };
        painter.BeginRun();
        Paint(f, events);
        Check(layers.Count(l => l.Key == "hit_spark_0") == 2 &&
            layers.Count(l => l.Color == 0xffd079ff && l.W == 9 && l.H == 3) == 4 &&
            layers.Any(l => l.X == 304 && l.Y == 266), "cleave, manual brackets, jump arc");
        int count = layers.Count;
        Paint(f, events);
        Check(count == layers.Count, "no duplicate V4 pulses");
        painter.ReducedFlash = true;
        Paint(f, events);
        Check(!layers.Any(l => l.Key == "hit_spark_0"), "reduced cleave");
        painter.ReducedFlash = false;
        f.Tick += 6;
        Paint(f, events);
        Check(!layers.Any(l => l.Key == "hit_spark_0"), "six-tick slash");
        w.Aim.ManualLock = false;
        w.Interaction = new InteractionCandidate { Kind = InteractionKind.LockedDoor };
        f.Exit = new ExitView { Id = 1, X = 550, Y = 306, State = ExitState.Locked };
        painter.NoShake = true;
        Paint(f, events);
        Check(layers.Count(l => l.Color == Jade && l.W == 2 && l.H == 12) >= 2 &&
            layers.Any(l => l.X == 550 && l.Y == 238 && l.W >= 23) &&
            layers.Any(l => l.X == 288 && l.Angle == 45 && l.Color == Jade), "auto brackets and gate to target");
        painter.NoShake = false;
        Console.WriteLine("PASS V4 cleave, brackets, jump arc, gate marker and pulse lifetime");
    }

    static void ChainAndBridge()
    {
        var s = Arena(6);
        painter.BeginRun();
        var winch = s.Blueprint.Mechanisms.Single(m => m.Id == 34);
        bool linked = false, blasted = false;
        for (int tick = 1; tick <= 75; tick++)
        {
            s.Step(tick == 1 ? new TickInput { FireHeld = true, Point = true,
                AimX = winch.Origin.X / (float)P, AimY = 306 + winch.Origin.Z / (float)P - 12 } : default);
            Paint(s.Frame, s.Events, s.Blueprint);
            if (layers.Any(l => l.Color == 0xf9a042be))
            {
                if (!linked) Capture("barrel-chain");
                linked = true;
            }
            blasted |= layers.Any(l => l.Key == "debris_0");
            s.ClearEvents();
        }
        Check(linked && blasted && s.Frame.Props[0].Durability == 10, "winch to barrel chain");
        Check(layers.Any(l => l.Color == Jade && l.W == 44 && l.H == 2), "bridge solid line");
        Capture("bridge-ready");
        Console.WriteLine("PASS M2/M3/M4 winch shot, barrel propagation and held deck");
    }

    static void Overlap()
    {
        painter.BeginRun();
        var sim = Arena(12);
        sim.Stand(600, 4, 0, 99);
        sim.Add(EnemyKind.Boss, 615, 9, 0, 99, true);
        Paint(sim.Frame, sim.Events, sim.Blueprint);
        int player = layers.FindIndex(l => l.Key == "soldier_idle");
        int boss = layers.FindIndex(l => l.Key.StartsWith("en_ldr_") && (l.Color & 255) < 128);
        int foot = layers.FindIndex(l => l.X == 600 && l.Y == 310 && l.W == 5 && l.H == 1 && l.Color == Ivory);
        Check(player > 0 && player < boss && boss < foot, "retain Z order and keep foot visible at west gate");
        Check(layers.Any(l => l.W == 86 && l.X + l.W / 2 <= 640 && l.X - l.W / 2 >= 0),
            "boss health bar stays inside the right edge");

        // Synthetic simultaneous counter and slide behind a closer actor.
        ref var hero = ref sim.Frame.Actors[0];
        ref var body = ref sim.Frame.World.Bodies[0];
        hero.Flags = 3;
        body.Sliding = true;
        body.Height = MotionSpec.Player.SlidingHeight;
        Paint(sim.Frame, sim.Events, sim.Blueprint);
        const uint gold = 0xffd079ff;
        Check(layers.Any(l => l.Key == "soldier_roll" && l.H == 20 && l.Y == 300) &&
            layers.Count(l => l.Color == gold && l.H == 8 && l.W == 2 && l.Y == 292) == 2 &&
            layers.Any(l => l.Color == gold && l.Y == 310 && l.W == 5), "20px sliding pose and gold corners");
        Capture("slide-overlap");
        Console.WriteLine("PASS west gate overlap, sliding silhouette, foot marker and gold edges");
    }

    static void ReleasedProjectile()
    {
        painter.BeginRun();
        var s = Arena(5);
        s.Stand(360);
        var enemy = s.Add(EnemyKind.Thrower, 500);
        enemy.Hp = 1;
        s.Force(enemy, 3, 0, 14);
        var w = s.Frame.World;
        s.Step(default);
        Paint(s.Frame, s.Events, s.Blueprint);
        Check(w.ThreatCount == 1 && w.ProjectileCount == 0 &&
            layers.Any(l => l.Color == DangerFill && l.Covers(360, 302)), "projected lob before release");
        s.ClearEvents();
        Steps(s, 2);
        s.Step(Shoot);
        for (int i = 0; i < 12; i++)
        {
            Check(w.ProjectileCount == 1 && s.Frame.RemainingEnemies == 0, "lob remains after kill");
            var shot = w.Projectiles[0];
            Paint(s.Frame, s.Events, s.Blueprint);
            var position = new SpatialQueries().Project(shot.Position, w.Camera);
            var shadow = new SpatialQueries().Project(shot.Shadow.Point, w.Camera);
            Check(layers.Any(l => l.Angle == 45 && l.W == 9 && l.X == Math.Round(position.X) &&
                    l.Y == Math.Round(position.FootY)) &&
                layers.Any(l => l.Key == "dp_shadow_contact" && l.X == Math.Round(shadow.X) &&
                    l.Y == Math.Round(shadow.FootY) && l.W <= 22), "live projectile and separate receiving plane");
            if (i == 9) Capture("released-lob");
            s.ClearEvents();
            s.Step(default);
        }
        Console.WriteLine("PASS ballistic tell and released projectile with shadow after thrower death");
    }

    static void FallingAndCancellation()
    {
        painter.BeginRun();
        var sim = Arena(10);
        var f = sim.Frame;
        var w = f.World;
        var source = new EntityRef { RoomInstance = w.RoomInstance, Kind = EntityKind.Mechanism, Id = 42 };
        var route = new Trajectory { Kind = TrajectoryKind.Falling,
            Start = new WorldPoint { X = 320 * P, Y = 120 * P },
            End = new WorldPoint { X = 320 * P, Y = -6 * P } };
        w.ThreatCount = 1;
        w.Threats[0] = new Threat { ActivationId = 24, Source = source, Shape = ShapeKind.FallingColumn,
            MinY = 120 * P, MaxY = 130 * P, Path = route, LockTick = 0, StartTick = 54, EndTick = 78,
            Bounds = new XZRect { X0 = 296 * P, X1 = 344 * P, Z0 = -5 * P, Z1 = 6 * P },
            Targets = TargetMask.Player };
        bool Landing() => layers.Any(l => l.Color == DangerFill && l.Covers(320, 306));
        f.Tick = 50;
        Paint(f);
        Check(Landing(), "falling zone");
        f.Tick = 54;
        w.Threats[0].Path.End.Y = 115 * P;
        Paint(f);
        Check(Landing() && !layers.Any(l => l.Color == Hot), "falling marker remains while high");
        w.ThreatCount = 0;
        Paint(f);
        Check(!Landing(), "cancelled marker removed");
        w.ThreatCount = 1;
        Paint(f);
        Check(!Landing(), "no old marker after cancellation");
        Console.WriteLine("PASS falling warning route, moving early segment and cancellation");
    }

    static void PressureView()
    {
        painter.BeginRun();
        var s = Arena(10, false);
        s.Stand(238);
        s.SuppressDamage();
        long first = 0, last = 0;
        int peak = 0, threats = 0, actors = 0, projectiles = 0, events = 0;
        var watch = System.Diagnostics.Stopwatch.StartNew();
        for (int i = 1; i <= 37800; i++)
        {
            var f = s.Step(default);
            Paint(f, s.Events, s.Blueprint);
            if (layers.Count > peak)
            {
                peak = layers.Count;
                if (i < 1800) Capture("pressure");
            }
            threats = Math.Max(threats, f.World.ThreatCount);
            actors = Math.Max(actors, f.RemainingEnemies);
            projectiles = Math.Max(projectiles, f.World.ProjectileCount);
            events = Math.Max(events, s.Events.Count);
            s.ClearEvents();
            if (i == 1800) first = GC.GetAllocatedBytesForCurrentThread();
            if (i == 19800) last = GC.GetAllocatedBytesForCurrentThread();
        }
        long end = GC.GetAllocatedBytesForCurrentThread();
        Check(s.Frame.Phase == RunPhase.Combat && actors == 4 && threats >= 3 && projectiles > 0 && events > 0 &&
            peak < 1024, "10 min pressure");
        Console.WriteLine($"PASS 36000 pressure frames after warm-up, {actors} enemies, {threats} threats, " +
            $"{projectiles} projectiles, {events} events, {peak} peak layers, " +
            $"thread allocations by half={last - first}/{end - last} bytes elapsed={watch.ElapsedMilliseconds}ms");
    }

    static void VisualCampaign()
    {
        var s = New();
        painter.BeginRun();
        int doors = 0, packets = 0, peak = 0, threats = 0, projectiles = 0, rage = 0, markers = 0;
        var shown = new bool[13];
        int cues = 0;
        var hud = new Round2Hud();
        var audio = new CueRouter((key, gain) => cues++, _ => true);
        var data = new WatchMetaV3 { run = 1, rev = 1, weapon = 1, settings = new WatchMetaV3.Options(),
            ranks = new int[5], best = new int[3], relics = Array.Empty<int>(), unlocked = new[] { 1 } };
        foreach (var input in Pilot(s))
        {
            var f = s.Step(input);
            var w = f.World;
            ulong before = Summary(s);
            Paint(f, s.Events, s.Blueprint);
            audio.Flush(f, s.Events, false);
            packet = hud.Build(s, data, s.Seals);
            Check(packet.Slots[HudSlots.Room] == f.Room && packet.Slots[HudSlotsV3.Done] == w.Objective.Done &&
                packet.Slots[HudSlotsV3.RemainingTicks] == w.Objective.RemainingTicks,
                "same-frame HUD objective mismatch");
            Check(Summary(s) == before, "presentation changed the simulation");
            Check(layers[0].Key == (f.Room <= 4 ? "tower" : f.Room <= 8 ? "street" : "gate"), "district");
            if (f.Phase == RunPhase.Combat && s.RoomTicks > 112 && !shown[f.Room])
            {
                Capture("room-" + f.Room.ToString("00"));
                shown[f.Room] = true;
            }
            if (f.Exit.CanUse)
                Check(layers.Any(l => l.Color == Jade && l.W == 44 && l.H == 4 && l.X == f.Exit.X), "ready gate");
            if (f.Phase == RunPhase.ExitReady)
                Check(!layers.Any(l => l.Color == DangerFill || l.Color == Hot), "retired dangers");
            if (w.Objective.CompletedThisTick)
            {
                if (f.Room == 1) Capture("door-open");
                doors++;
            }
            if (f.Phase == RunPhase.Draft && f.Room == 1) Capture("draft");
            if (f.Room == 10 && f.Phase == RunPhase.Combat && s.RoomTicks == 600) Capture("hold");
            if (f.Phase == RunPhase.Won) Capture("won");
            if (w.SpawnCount > 0) markers++;
            if (f.ActorCount > 1 && (f.Actors[1].Flags & 8) != 0)
            {
                Check(layers.Any(l => l.Key.StartsWith("flame_")), "persistent phase two");
                if (++rage == 70) Capture("phase-two");
            }
            if (w.ThreatCount > threats) Capture("threats-" + w.ThreatCount);
            threats = Math.Max(threats, w.ThreatCount);
            projectiles = Math.Max(projectiles, w.ProjectileCount);
            if (layers.Count > peak)
            {
                peak = layers.Count;
                Capture("peak");
            }
            packets++;
            s.ClearEvents();
        }
        Check(s.Frame.Phase == RunPhase.Won && s.Seals == 5 && rage > 60 && doors == 12 &&
            cues > 0 && markers > 0 && threats > 0 && projectiles > 0, "rendered V3 campaign");
        Console.WriteLine($"PASS M4 Pilot {s.Frame.Tick} ticks, {packets} frames, {doors} exits, {rage} phase-two frames, {cues} cues, " +
            $"peaks {peak} layers / {threats} threats / {projectiles} projectiles");
    }

    public static void Main(string[] args)
    {
        fixtures = Path.Combine(args[0], "tests/contracts/fixtures/v3");
        if (args.Length > 1) captures = args[1];
        foreach (var row in File.ReadLines(Path.Combine(args[0], "Unity/Assets/Resources/frames.txt")))
            art.Add(row.Split(' ')[1]);
        painter = new PixelPainter(Draw, art.Contains);
        rules = new RulesCompiler().Compile(CampaignRules.CreateRound2());
        var frame = Platforms();
        Geometry(frame);
        Feedback(frame);
        Round3Feedback();
        ChainAndBridge();
        Overlap();
        ReleasedProjectile();
        FallingAndCancellation();
        VisualCampaign();
        packet = null;
        PressureView();
    }
}
