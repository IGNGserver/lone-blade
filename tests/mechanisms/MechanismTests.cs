using System;
using System.IO;
using System.Linq;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.Json.Serialization;
using Westward.Contracts;
using Westward.Sim;
using Westward.Spatial;

static class MechanismTests
{
    const int P = WorldUnits.Pixel;
    static readonly MotionSpec Spec = MotionSpec.Player;
    static readonly Locomotion Move = new Locomotion(new SpatialQueries(), SpatialQueries.Shadow,
        SpatialQueries.Trace, SpatialQueries.CanMove);
    static readonly JsonSerializerOptions Options = new JsonSerializerOptions {
        IncludeFields = true, Converters = { new JsonStringEnumConverter() }
    };
    static int checks;
    static RoomLayout layout;
    static int seq;
    static readonly Threat[] Output = new Threat[Mechanisms.MaxNodes];

    static void Check(bool value, string why)
    {
        if (!value) throw new Exception(why);
        checks++;
    }

    static void Reject(Action operation)
    {
        try { operation(); }
        catch (ArgumentException) { checks++; return; }
        catch (InvalidOperationException) { checks++; return; }
        throw new Exception("accepted invalid operation");
    }

    static WorldPoint Pos(int x, int z = 0, int y = 0) => new WorldPoint { X = x*P, Z = z*P, Y = y*P };
    static EntityRef Actor(int id = 1) => new EntityRef { RoomInstance = 6, Kind = EntityKind.Actor, Id = id };
    static BodyView Body(int id = 1, int x = 300, int y = 0, int surface = 1) =>
        new BodyView { Entity = Actor(id), Foot = Pos(x, 0, y), Height = 42*P, SupportId = surface };
    static MechanismDef Def(int id, MechanismKind kind, int x = 300, int y = 0) =>
        new MechanismDef { Id = id, Enabled = true, Origin = Pos(x, 0, y), Kind = kind, AttackId = 100+id,
            Area = new XZRect { X0 = (x-20)*P, X1 = (x+20)*P, Z0 = -5*P, Z1 = 5*P } };

    static Mechanisms Room(MechanismDef[] defs, MechanismLink[] links = null, SurfaceDef[] surfaces = null)
    {
        var data = ReadLayout();
        data.Mechanisms = defs;
        data.Links = links ?? Array.Empty<MechanismLink>();
        data.Surfaces = surfaces ?? new[] { layout.Surfaces[0] };
        return new Mechanisms(6, new RoomBlueprint(data), Move, () => ++seq);
    }

    static RoomLayout ReadLayout() => new RoomLayout {
        Anchors = layout.Anchors, Targets = layout.Targets, Edges = layout.Edges,
        Spawns = layout.Spawns, SafeRoute = layout.SafeRoute, Objective = layout.Objective,
        RoomId = layout.RoomId, Entry = layout.Entry, Door = layout.Door
    };

    static MechanismCommand Cmd(int id, int tick, MechanismAction action = MechanismAction.Activate,
        CommandPriority priority = CommandPriority.Explicit, int actor = 1)
    {
        int activation = ++seq;
        return new MechanismCommand { ActivationId = activation, CauseId = activation, EffectiveTick = tick,
            Action = action, Priority = priority, Instigator = Actor(actor), Source = Actor(actor),
            Target = new EntityRef { RoomInstance = 6, Kind = EntityKind.Mechanism, Id = id } };
    }

    static int Run(Mechanisms m, int tick, params MechanismCommand[] due)
    {
        IMechanismStep step = m;
        step.BeginTick(tick, due, new SurfaceState[m.Snapshot.Surfaces.Length]);
        return step.Collect(m.Snapshot, default, Output);
    }

    static HitQuery Target(Threat t, int id = 1, int x = 300, int z = 0, int y = 0) =>
        new HitQuery { Target = Actor(id), TargetGroup = id == 1 ? TargetMask.Player : TargetMask.Enemies,
            Foot = Pos(x, z, y), PreviousFoot = Pos(x, z, y), Height = Spec.StandingHeight, Threat = t };

    static void Chain(JsonNode fixture)
    {
        var links = fixture["Links"].Deserialize<MechanismLink[]>(Options);
        var commands = fixture["Commands"].Deserialize<MechanismCommand[]>(Options);
        var deliveries = fixture["Deliveries"].Deserialize<int[]>(Options);
        var expected = fixture["ExpectedActivations"].Deserialize<int[]>(Options);
        var events = fixture["Events"].Deserialize<SimEvent[]>(Options);
        var m = Room(new[] { Def(3, MechanismKind.Barrel, 310), Def(1, MechanismKind.Lever),
            Def(2, MechanismKind.Barrel) }, links);
        int start = (int)fixture["Tick"], fuse = (int)fixture["FuseTicks"];
        Run(m, start);
        seq = commands[0].CauseId;
        m.Signal(1, SensorKind.Hit, Actor(), seq);
        Check(m.PendingCount == 1 && m.Pending(0).Equals(commands[0]), "fixture input link");
        for (int tick = start + 1; tick <= commands[1].EffectiveTick + fuse + 1; tick++)
        {
            var due = deliveries.Select(i => commands[i]).Where(c => c.EffectiveTick == tick).ToArray();
            int written = Run(m, tick, due);
            if (due.Length > 0)
            {
                var e = events.Single(a => a.Tick == tick && a.Kind == Round2Events.MechanismChanged);
                var view = m.View(e.A-1, out bool changed);
                Check(changed && view.ActivationId == expected[e.A-2] && view.ActivationId == e.C &&
                    (int)view.Phase == e.B && view.RemainingTicks == e.Value, "fixture activation " + tick);
            }
            if (tick == commands[0].EffectiveTick + fuse)
                Check(m.PendingCount == 1 && m.Pending(0).Equals(commands[1]), "next tick causal link");
            if (written == 0) continue;
            var t = Output[0];
            Check(t.Instigator.Equals(Actor()) && t.Source.Kind == EntityKind.Mechanism, "owner");
            bool active = tick == t.StartTick;
            Check(m.TryDamage(Target(t), out var self, out _) == active, "self blast timing");
            if (!active) continue;
            Check(self.Amount == 20 && self.Instigator.Equals(Actor()) && self.ActivationId == t.ActivationId, "player damage");
            Check(!m.TryDamage(Target(t), out _, out _), "single hit");
            Check(m.TryDamage(Target(t, t.Source.Id), out var enemy, out _) && enemy.Amount == 50, "typed same ID");
            Check(!m.TryDamage(Target(t, 9, z: 5), out _, out _) &&
                  !m.TryDamage(Target(t, 9, y: 36), out _, out _), "blast bands");
        }
        Check(m.PendingCount == 0 && m.View(2, out _).Phase == MechanismPhase.Spent, "chain terminates");
    }

    static void Fire()
    {
        var fire = Def(1, MechanismKind.Brazier);
        fire.PeriodTicks = 180;
        var m = Room(new[] { fire, Def(2, MechanismKind.Barrel, 310) });
        var explicitHit = Cmd(1, 0, actor: 2);
        int hits = 0;
        for (int tick = 0; tick <= 156; tick++)
        {
            int n = tick == 0 ? Run(m, tick, explicitHit, explicitHit) : Run(m, tick);
            if (tick == 0)
                Check(n == 1 && Output[0].ActivationId == explicitHit.ActivationId && Output[0].StartTick == 36,
                    "manual beats timer");
            if (tick == 36)
                Check(m.PendingCount == 1 && m.Pending(0).EffectiveTick == 37 &&
                    m.Pending(0).Instigator.Id == 2, "fire lights unlinked barrel");
            if (tick == 37) Check(n == 2 && Output[1].StartTick == 70, "second fuse full");
            if (tick == 156) Check(n == 0, "fire expired");
            if (n > 0 && m.TryDamage(Target(Output[0]), out var damage, out _))
            {
                Check(tick == 36 + hits*30 && damage.Amount == 8 && damage.Instigator.Id == 2, "fire throttle");
                hits++;
            }
        }
        Check(hits == 4, "120 tick burn");
        var wall = layout.Surfaces[0];
        wall.Id = 3;
        wall.TopY = wall.Thickness = 42*P;
        wall.Bounds.X0 = 304*P;
        wall.Bounds.X1 = 306*P;
        m = Room(new[] { fire, Def(2, MechanismKind.Barrel, 310) }, surfaces: new[] { wall });
        for (int i = 0; i <= 36; i++) Run(m, i);
        Check(m.PendingCount == 0 && !m.TryDamage(Target(Output[0], x: 310), out _, out var hit) &&
            hit.Reason == HitReason.Blocked, "fire stopped by cover");
    }

    static void Bridge()
    {
        var deck = layout.Surfaces[1];
        deck.TopY = 0;
        var plate = Def(1, MechanismKind.Plate, 100);
        plate.SurfaceId = 1;
        var bridge = Def(2, MechanismKind.Bridge);
        bridge.SurfaceId = 2;
        bridge.Travel = Pos(60);
        var links = new[] {
            new MechanismLink { Id = 1, SensorId = 1, Sensor = SensorKind.Occupied, TargetId = 2,
                Priority = CommandPriority.Pressure, Action = MechanismAction.Hold },
            new MechanismLink { Id = 2, SensorId = 1, Sensor = SensorKind.Leave, TargetId = 2,
                Priority = CommandPriority.Pressure, Action = MechanismAction.Release }
        };
        var floor = layout.Surfaces[0];
        floor.Bounds.X1 = 180*P;
        var m = Room(new[] { bridge, plate }, links, new[] { deck, floor });
        Run(m, 0);
        m.Observe(new[] { Body(2, 100), Body(1, 100) });
        Check(m.PendingCount == 1 && m.Pending(0).Instigator.Id == 1, "stable plate owner");
        var b = new BodyState { Foot = Pos(300), Entity = Actor(3), SupportId = 2 };
        for (int tick = 1; tick <= 60; tick++)
        {
            Run(m, tick);
            var step = Move.Space.StepBody(Spec, b, default, m.Snapshot);
            b = step.Body;
            Check(b.Foot.X == (300 + tick)*P && b.SupportId == 2 && m.TopologyVersion == tick, "carry " + tick);
            m.Observe(new[] { Body(2, 100), Move.View(Spec, b, m.Snapshot) });
            Check(m.PendingCount == 0, "last occupant still present");
        }
        m.Observe(new[] { Move.View(Spec, b, m.Snapshot) });
        Check(m.PendingCount == 1, "last release");
        for (int i = 61; i < 151; i++) Run(m, i);
        Check(m.TopologyVersion == 60, "hold 90");
        Run(m, 151);
        Check(m.Snapshot.Surfaces[0].Offset.X == 59*P, "return");
        Run(m, 152, Cmd(2, 152, MechanismAction.Release, CommandPriority.Pressure),
            Cmd(2, 152, MechanismAction.Lock), Cmd(2, 152, priority: CommandPriority.Periodic));
        for (int i = 153; i <= 250; i++) Run(m, i);
        Check(m.Snapshot.Surfaces[0].Offset.X == 60*P, "explicit lock");
        Run(m, 251, Cmd(2, 251, MechanismAction.Reset));
        m.OpenExit();
        Run(m, 252);
        Check(m.Snapshot.Surfaces[0].Offset.X == 60*P, "exit traversable");

        var roof = layout.Surfaces[0];
        roof.TopY = 50*P;
        bridge.Travel = Pos(0, 0, 60);
        m = Room(new[] { bridge }, surfaces: new[] { deck, roof });
        m.Advance(0, new[] { Cmd(2, 0) }, new[] { Body(surface: 2) });
        Check(m.TopologyVersion == 0 && m.Snapshot.Surfaces[0].Offset.Y == 0, "stop crush");
        m.Advance(1, default, default);
        Check(m.TopologyVersion == 1, "resume safely");
    }

    static void BrickAndSpring()
    {
        var brick = Def(1, MechanismKind.Brick, y: 36);
        brick.SurfaceId = 2;
        var m = Room(new[] { brick }, surfaces: layout.Surfaces);
        Run(m, 0);
        m.Observe(new[] { Body(y: 36, surface: 2) });
        for (int i = 1; i <= 46; i++)
        {
            Run(m, i);
            var phase = m.View(0, out _).Phase;
            Check(phase == (i <= 30 ? MechanismPhase.Warning : i <= 45 ? MechanismPhase.Active :
                MechanismPhase.Cooldown), "cracking stages");
            if (i == 5) m.Signal(1, SensorKind.Hit, Actor(2));
        }
        var b = new BodyState { Entity = Actor(), Foot = Pos(300, 0, 36), SupportId = 2 };
        var drop = Move.Space.StepBody(Spec, b, default, m.Snapshot);
        Check(drop.Body.SupportId == 0 && drop.Contacts.HasFlag(Contacts.LeftSupport), "broken support");
        m.Observe(new[] { Body() });
        for (int i = 47; i <= 226; i++) Run(m, i);
        Check(!m.Snapshot.Surfaces[1].Enabled && m.TopologyVersion == 1, "no respawn in actor");
        m.Observe(Array.Empty<BodyView>());
        Run(m, 227);
        Check(m.Snapshot.Surfaces[1].Enabled && m.TopologyVersion == 2, "safe bridge alternative restored");

        var spring = Def(1, MechanismKind.Spring);
        spring.SurfaceId = 1;
        m = Room(new[] { spring });
        Run(m, 0);
        b = new BodyState { Entity = Actor(), Foot = Pos(300), JumpBufferTicks = 1, SlideBufferTicks = 1 };
        var landed = Move.Space.StepBody(Spec, b, default, m.Snapshot);
        Check(m.Bounce(ref landed) && !m.Bounce(ref landed) && landed.Body.JumpBufferTicks == 0 &&
            landed.Body.SlideBufferTicks == 0 && landed.Body.CoyoteTicks == 0, "spring priority, no double activation");
        var launch = Move.Space.StepBody(Spec, landed.Body, default, m.Snapshot);
        Check(launch.Body.Foot.Y == 1840 && launch.Body.SlideTicks == 0, "spring impulse");
    }

    static void FieldsAndActions()
    {
        var m = Room(new[] { Def(1, MechanismKind.Mud), Def(2, MechanismKind.Smoke) });
        Run(m, 0);
        var b = new BodyState { Foot = Pos(300), SupportId = 1, Entity = Actor() };
        var mem = new MotionMemory();
        Check(m.InMud(b) && m.AssistRange(b, 100) == 50, "fields");
        var moved = Move.Step(Spec, b, new TickInput { X = 1 }, m.Snapshot, ref mem, out _, true);
        Check(moved.Displacement.X == 100*P/60, "mud 80%");
        for (int i = 0; i < 5; i++)
        {
            moved = Move.Step(Spec, moved.Body, default, m.Snapshot, ref mem, out _, true);
            Check((moved.Displacement.X > 0) == (i < 4), "four drift steps");
        }
        moved = Move.Step(Spec, b, new TickInput { X = 1, JumpPressed = true, FireHeld = true },
            m.Snapshot, ref mem, out bool fire, true);
        Check(fire && moved.Displacement.X == 125*P/60 && !m.InMud(moved.Body), "jump out of mud and fire");
        var start = b;
        for (int n = 0; n <= 17; n++)
        {
            moved = Move.Step(Spec, b, new TickInput { SlidePressed = n == 0, FireHeld = n == 10 },
                m.Snapshot, ref mem, out fire);
            b = moved.Body;
            Check(Locomotion.Protected(Spec, b) == (n < 12) && fire == (n == 16), "i-frames / exit fire");
        }
        var anchor = new Anchor { Foot = b.Foot, SurfaceId = 1, Id = 3 };
        Check(!Locomotion.Remember(ref start, anchor) && Locomotion.Remember(ref b, anchor), "stable anchor");
        b = start;
        for (int n = 0; n <= 12; n++)
        {
            moved = Move.Step(Spec, b, new TickInput { SlidePressed = n == 0, FireHeld = n == 10, JumpPressed = n == 11 },
                m.Snapshot, ref mem, out fire);
            b = moved.Body;
            Check(fire == (n == 11), "one shot on cancel");
        }
    }

    static void Projectiles()
    {
        foreach (var (kind, delay) in new[] { (MechanismKind.Log, 42), (MechanismKind.ArrowWall, 48),
            (MechanismKind.FallingBrick, 54), (MechanismKind.FallingFire, 84) })
        {
            bool fall = delay >= 54;
            var d = Def(1, kind, fall ? 300 : 270, fall ? 80 : kind == MechanismKind.Log ? 0 : 25);
            d.Travel = fall ? Pos(0, 0, -80) : Pos(60);
            d.ActiveTicks = 4;
            d.PeriodTicks = 180;
            var m = Room(new[] { d });
            int hits = 0;
            for (int i = 0; i <= delay + 4; i++)
            {
                int n = Run(m, i);
                if (i == delay + 4) { Check(n == 0, "expired"); break; }
                var t = Output[0];
                Check(n == 1 && t.StartTick == delay && t.LockTick == 0, "announced " + kind);
                if (m.TryDamage(Target(t), out _, out _))
                {
                    Check(i >= delay, "no early hit");
                    hits++;
                }
                Check(!m.TryDamage(Target(t, 2, z: 8), out _, out _), "safe lane");
                if (kind == MechanismKind.Log)
                    Check(!m.TryDamage(Target(t, 3, y: 12), out _, out _), "clear log");
            }
            Check(hits == 1, "one hit " + kind);
            if (!fall) continue;
            var roof = layout.Surfaces[1];
            roof.BlocksShots = true;
            roof.TopY = 55*P;
            m = Room(new[] { d }, surfaces: new[] { roof });
            for (int i = 0; i < delay + 4; i++)
            {
                int n = Run(m, i);
                if (i == 0) Check(Output[0].ClipPoint.Y == 55*P, "published roof");
                if (n > 0) Check(!m.TryDamage(Target(Output[0]), out _, out _), "cover");
                if (i >= delay+2) Check(n == 0, "retire blocked flight");
            }
        }
    }

    static void Commands()
    {
        var a = Def(1, MechanismKind.Barrel);
        var b = Def(2, MechanismKind.Barrel);
        var m = Room(new[] { a, b });
        m.Advance(0, new[] { Cmd(2, 0), Cmd(1, 0) }, default);
        Check(m.Collect(m.Snapshot, default, Span<Threat>.Empty) == 0 && m.Remaining == 2, "zero capacity");
        Reject(() => Run(m, 1));
        for (int i = 1; i <= 2; i++)
            Check(m.Collect(m.Snapshot, default, Output.AsSpan(0, 1)) == 1 &&
                Output[0].Source.Id == i, "drain in id order");
        var frozen = m.View(0, out _);
        Reject(() => Run(m, 0));
        Reject(() => Run(m, 2));
        Check(frozen.Equals(m.View(0, out _)), "pause no clock");
        m.OpenExit();
        Check(Run(m, 1, Cmd(1, 1)) == 0, "exit cancels danger");
        m = Room(new[] { a });
        Check(Run(m, 0) == 0 && m.PendingCount == 0, "fresh room");
        var c = Cmd(1, 1);
        c.Hops = 9;
        Reject(() => Run(m, 1, c));
        c.Hops = 0;
        c.Source.RoomInstance = 5;
        Reject(() => Run(m, 1, c));
        Reject(() => Room(new[] { a, a }));
        Reject(() => Room(new[] { Def(2, MechanismKind.Bridge) }));
        Reject(() => Room(new[] { a }, new[] { new MechanismLink { Id = 1, SensorId = 1, TargetId = 2 } }));
        Reject(() => Room(new[] { Def(1, MechanismKind.ArrowWall) }));

        var lever = Def(1, MechanismKind.Lever);
        var winch = Def(2, MechanismKind.Winch);
        var links = new[] {
            new MechanismLink { Id = 1, SensorId = 1, Sensor = SensorKind.Interact, TargetId = 2 },
            new MechanismLink { Id = 2, SensorId = 2, Sensor = SensorKind.Chain, TargetId = 1 },
            new MechanismLink { Id = 3, SensorId = 1, Sensor = SensorKind.Chain, TargetId = 2 }
        };
        m = Room(new[] { winch, lever }, links);
        Run(m, 0);
        m.Signal(1, SensorKind.Interact, Actor(3), 15);
        for (int i = 0; i <= 8; i++)
        {
            Check(m.PendingCount == 1 && m.Pending(0).Hops == i && m.Pending(0).CauseId == 15 &&
                m.Pending(0).Instigator.Id == 3, "bounded cycle");
            Run(m, i+1);
        }
        Check(m.PendingCount == 0, "max hops");
    }

    static void Extended()
    {
        var cover = layout.Surfaces[1];
        cover.BlocksShots = true;
        cover.Kind = SurfaceKind.Solid;
        var scene = Room(Array.Empty<MechanismDef>(), surfaces: new[] { layout.Surfaces[0], cover });
        Run(scene, 0);
        scene.BreakCover(cover.Id);
        scene.BreakCover(cover.Id);
        var from = Pos(225, 0, 34);
        var to = Pos(310, 0, 34);
        Check(Move.Trace(from, to, 6, scene.Snapshot, false).Reason == HitReason.Blocked &&
            scene.TopologyVersion == 0, "immutable during settlement");
        Run(scene, 1);
        Check(Move.Trace(from, to, 6, scene.Snapshot, false).Reason == HitReason.None &&
            scene.TopologyVersion == 1, "cover gone once next tick");
        var timer = Def(1, MechanismKind.Lever);
        timer.PeriodTicks = 1;
        var barrel = Def(2, MechanismKind.Barrel);
        var m = Room(new[] { timer, barrel }, new[] { new MechanismLink {
            Id = 1, SensorId = 1, TargetId = 2, Sensor = SensorKind.Timer, DelayTicks = 2 } });
        Run(m, 0);
        Check(m.PendingCount == 1 && m.Pending(0).EffectiveTick == 2, "timer delay");
        Run(m, 1);
        Check(Run(m, 2) == 1 && Output[0].StartTick == 35, "timer activation");
        var first = Output[0].ActivationId;
        m.Signal(2, SensorKind.Hit, Actor());
        Run(m, 3);
        Check(Output[0].ActivationId == first && Output[0].StartTick == 35, "cannot shorten a fuse");

        var plate = Def(1, MechanismKind.Plate, 100);
        plate.SurfaceId = 1;
        var bridge = Def(2, MechanismKind.Bridge);
        bridge.SurfaceId = 2;
        bridge.Travel = Pos(30);
        m = Room(new[] { plate, bridge }, new[] {
            new MechanismLink { Id = 1, SensorId = 1, TargetId = 2, Sensor = SensorKind.Enter,
                Action = MechanismAction.Hold, Priority = CommandPriority.Pressure },
            new MechanismLink { Id = 2, SensorId = 1, TargetId = 2, Sensor = SensorKind.Leave,
                Action = MechanismAction.Release, Priority = CommandPriority.Pressure }
        }, layout.Surfaces);
        var actors = new[] { Body(x: 100) };
        for (int i = 0; i < 300; i++)
        {
            Run(m, i);
            m.Observe(i % 2 == 0 ? actors : Array.Empty<BodyView>());
            Check(m.PendingCount == 1 && m.Pending(0).EffectiveTick == i+1, "plate re-entry");
        }
        Check(m.View(1, out _).Phase == MechanismPhase.Held, "repeated occupancy cancels return");

        var left = Cmd(2, 0, MechanismAction.Hold, CommandPriority.Pressure);
        var right = Cmd(2, 0, MechanismAction.Release, CommandPriority.Pressure);
        foreach (bool reversed in new[] { true, false })
        {
            m = Room(new[] { bridge }, surfaces: layout.Surfaces);
            Run(m, 0, reversed ? new[] { right, left } : new[] { left, right });
            Check(m.TopologyVersion == 0, "same plate coincident edges");
        }

        m = Room(new[] { timer });
        var surfaces = new SurfaceState[1];
        for (int i = 0; i < 2000; i++) m.BeginTick(i, default, surfaces);
        long before = GC.GetAllocatedBytesForCurrentThread();
        for (int i = 2000; i < 62000; i++) m.BeginTick(i, default, surfaces);
        long allocated = GC.GetAllocatedBytesForCurrentThread() - before;
        Check(allocated < 1024 && m.PendingCount == 0, "timer allocations " + allocated);
        Console.WriteLine($"PASS M3 timer: 60,000 steps, {allocated} managed bytes after warmup");

        var arrows = Def(1, MechanismKind.ArrowWall, 270, 25);
        arrows.Travel = Pos(120);
        arrows.PeriodTicks = 180;
        m = Room(new[] { arrows });
        Check(Run(m, 0, Cmd(1, 0, MechanismAction.Disable)) == 0, "explicit stop this cycle");
        for (int i = 1; i < 180; i++) Check(Run(m, i) == 0, "no early arrow");
        Check(Run(m, 180) == 1 && Output[0].StartTick == 228, "next full warning");
    }

    static void Main(string[] args)
    {
        JsonNode Fixture(string name) => JsonNode.Parse(File.ReadAllText(Path.Combine(args[0], name + ".json")));
        layout = Fixture("platforms")["Layout"].Deserialize<RoomLayout>(Options);
        Chain(Fixture("mechanism-chain"));
        Fire();
        Bridge();
        BrickAndSpring();
        FieldsAndActions();
        Projectiles();
        Commands();
        Extended();
        Console.WriteLine($"PASS M3: {checks} assertions, 14 kinds, fixture chain, ownership, safety, lifecycle");
    }
}
