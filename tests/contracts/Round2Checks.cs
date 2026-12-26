using System;
using System.IO;
using System.Linq;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.Json.Serialization;
using Westward.Contracts;
using H = Westward.Contracts.HudSlotsV3;
using I = Westward.Contracts.WatchReadV3;

// Gate A checks fixture consistency and contracts, not a second gameplay implementation.
static class Round2Checks
{
    static readonly JsonSerializerOptions Json = new JsonSerializerOptions {
        IncludeFields = true, UnmappedMemberHandling = JsonUnmappedMemberHandling.Disallow,
        Converters = { new JsonStringEnumConverter() }
    };

    static void Check(bool ok, string detail)
    {
        if (!ok) throw new InvalidDataException("Gate A: " + detail);
    }

    static T Read<T>(JsonNode value) => value.Deserialize<T>(Json);

    public static void Run(string folder)
    {
        JsonNode Sample(string name)
        {
            var data = JsonNode.Parse(File.ReadAllText(Path.Combine(folder, name + ".json")));
            Check((int)data["Revision"] == 3 && (int)data["Seed"] > 0 &&
                (int)data["Tier"] is >= 0 and <= 2 && (int)data["Room"] is >= 1 and <= 12, name);
            return data;
        }
        Versions();
        Inputs(Sample("input-jump-slide"));
        Platforms(Sample("platforms"));
        Geometry(Sample("locked-geometry"));
        Chain(Sample("mechanism-chain"));
        var exit = Sample("live-exit");
        Exit(exit);
        Hud(Sample("hud-zh"), exit);
        Console.WriteLine("PASS Gate A: V1 10/7, V2 13/20, V3 15/32, six fixtures and six event IDs");
    }

    static void Versions()
    {
        Check(GameEntry.Select(true, 3) == CampaignMode.Legacy &&
            GameEntry.Select(false, 1) == CampaignMode.TwoRoomFixture &&
            GameEntry.Select(false, 2) == CampaignMode.Campaign &&
            GameEntry.Select(false, 3) == CampaignMode.Round2 &&
            GameEntry.Select(false, 4) == CampaignMode.Round3, "entry selection");
        try { GameEntry.Select(false, 5); throw new Exception("accepted unknown rules"); }
        catch (ArgumentOutOfRangeException) { }
        Check(Enum.GetValues<CampaignMode>().Select(GameEntry.Bridge).SequenceEqual(new[] { 1, 2, 2, 3, 4 }),
            "fixture uses V2, not V1");
        var hud = new HudModel(3);
        Array.Fill(hud.Slots, 45);
        hud.Clear();
        Check(hud.Slots.Length == 32 && hud.Slots.Select((v, i) =>
            v == (i == 0 ? 3 : i == 14 ? -1 : 0)).All(b => b), "V3 clear");
        var inputs = new[] { 10, 13, 15 };
        var packets = new[] { new int[7], new HudModel().Slots, hud.Slots };
        foreach (int v in new[] { 1, 2, 3, 4 })
            for (int i = 0; i < 3; i++)
                for (int j = 0; j < 3; j++)
                    Check(GameEntry.Matches(v, inputs[i], packets[j]) == (v == i + 1 && i == j), "mixed bridge");
        hud.Slots[0] = 2;
        Check(!GameEntry.Matches(3, 15, hud.Slots) && !GameEntry.Matches(3, 15, null), "wrong HUD tag");
        Check((int)SimEventKind.ProfileAward == 17 && (int)EnemyKind.Boss == 4 && (int)ActorKind.Boss == 5 &&
            AttackVolume.FirstNewAttackId == 100 && (int)ShapeKind.Barrel == 6, "stable ID domains");
        Check(Enum.GetValues<RoomStream>().Select(v => (int)v).SequenceEqual(Enumerable.Range(1, 5)), "streams");
        try { _ = new CompiledRules(new GameRules { Revision = 3 }); throw new Exception("V3 without book"); }
        catch (ArgumentException) { }
    }

    static void Inputs(JsonNode sample)
    {
        int[] slots = { I.X, I.Y, I.AimX, I.AimY, I.Point, I.Fire, I.Use, I.SlidePressed, I.Pause,
            I.Interrupt, I.UseHeld, I.NavEdge, I.Pick, I.JumpPressed, I.JumpHeld };
        Check(slots.SequenceEqual(Enumerable.Range(0, 15)) && (int)sample["Version"] == I.Version, "V3 slots");
        int tick = 0;
        foreach (var row in sample["Samples"].AsArray())
        {
            float[] wire = Read<float[]>(row["Raw"]);
            var t = Read<TickInput>(row["Expected"]);
            Check(I.Valid(wire) && (int)row["Tick"] == ++tick && !t.RollPressed &&
                t.X == wire[I.X] && t.Y == wire[I.Y] && t.AimX == wire[I.AimX] && t.AimY == wire[I.AimY] &&
                t.Point == (wire[I.Point] == 1) && t.FireHeld == (wire[I.Fire] == 1) &&
                t.JumpPressed == (wire[I.JumpPressed] == 1) && t.JumpHeld == (wire[I.JumpHeld] == 1) &&
                t.SlidePressed == (wire[I.SlidePressed] == 1), (string)row["Name"]);
        }
        Check(tick == 6 && !I.Valid(null) && !I.Valid(new float[13]) && !I.Valid(new float[16]), "V3 length");
        foreach (var (index, value) in new[] { (0, 1.1f), (1, float.NaN), (2, -2f), (3, float.PositiveInfinity),
            (7, -1f), (11, 2f), (12, 4f), (13, .5f), (14, 2f) })
        {
            var bad = new float[15];
            bad[index] = value;
            Check(!I.Valid(bad), "invalid input " + index);
        }
    }

    sealed class RoomStub : IRoomSource
    {
        readonly RoomBlueprint room;
        public RoomStub(RoomLayout layout) { room = new RoomBlueprint(layout); }
        public RoomBlueprint Open(int id) => room.RoomId == id ? room : throw new ArgumentOutOfRangeException(nameof(id));
    }

    static void Platforms(JsonNode data)
    {
        var layout = Read<RoomLayout>(data["Layout"]);
        var rules = new GameRulesV3 { Round2 = new Round2Book { Rooms = new[] { layout } } };
        var compiled = new CompiledRules(rules);
        IRoomSource source = new RoomStub(compiled.Round2.Rooms.Single());
        var room = source.Open((int)data["Room"]);
        layout.Surfaces[1].TopY = 0;
        layout.Targets[0].Id = 99;
        Check(room.Surfaces[1].TopY == 36 * WorldUnits.Pixel && room.Targets[0].Id == 11 &&
            room.Surfaces[1].Kind == SurfaceKind.OneWay && room.Entry.SurfaceId == room.Door.SurfaceId &&
            room.Director.MarkerTicks == 45, "immutable blueprint");
        layout.Edges = null;
        try { _ = new RoomBlueprint(layout); throw new Exception("missing navigation array"); }
        catch (ArgumentException e) when (e.Message.Contains("Room 6.Edges")) { }

        var bodies = Read<BodyView[]>(data["Bodies"]);
        var frame = new Frame { Room = room.RoomId, World = new WorldFrame {
            RoomInstance = (int)data["RoomInstance"], Bodies = bodies, BodyCount = bodies.Length,
            Surfaces = room.Surfaces.Select(s => new SurfaceState { Definition = s, Enabled = true }).ToArray(),
            SurfaceCount = room.Surfaces.Count
        } };
        var w = frame.World;
        var world = new CollisionSnapshot(1, 0, w.Surfaces.AsSpan(0, w.SurfaceCount));
        Check(world.Surfaces.Length == 2 && (int)data["Pixel"] == WorldUnits.Pixel && w.BodyCount == 3,
            "world snapshot");
        int ProjectY(WorldPoint p) => WorldUnits.GroundScreenY + (p.Z - p.Y) / WorldUnits.Pixel;
        for (int i = 0; i < w.BodyCount; i++)
        {
            var body = w.Bodies[i];
            var floor = room.Surfaces.Single(s => s.Id == body.Shadow.SurfaceId);
            Check(body.Entity.RoomInstance == w.RoomInstance && body.Foot.X == bodies[0].Foot.X &&
                floor.TopY == body.Shadow.Point.Y && body.Foot.Y >= floor.TopY &&
                ProjectY(body.Foot) == (int)data["ExpectedFootY"][i] &&
                ProjectY(body.Shadow.Point) == (int)data["ExpectedShadowY"][i], "body " + i);
        }
        Check(bodies[2].SupportId == 0 && bodies[2].Shadow.SurfaceId == 2, "shadow vs support");
        var spec = MotionSpec.Player;
        Check(spec.JumpSpeed == 1536 && spec.Gravity == -80 && spec.JumpBufferTicks == 7 &&
            spec.SlideTicks == 16 && spec.SlideCooldownTicks == 81, "motion units");
    }

    static void Geometry(JsonNode data)
    {
        var gun = Read<Threat>(data["Gun"]);
        var log = Read<Threat>(data["Log"]);
        Check(gun.StartTick - gun.LockTick == 66 && log.StartTick - log.LockTick == 42 &&
            gun.ActivationId != log.ActivationId && gun.Source.Id == log.Source.Id &&
            !gun.Source.Equals(log.Source) && gun.Counterable && !log.Counterable, "typed source");
        Check((int)data["Pixel"] == WorldUnits.Pixel && (int)data["Height"] == MotionSpec.Player.StandingHeight &&
            data["Cases"].AsArray().Count == 13, "geometry samples");
        foreach (var row in data["Cases"].AsArray())
        {
            var shape = (string)row[0] == "Gun" ? gun : log;
            int x = (int)row[1], z = (int)row[2], y = (int)row[3];
            // Check the hand-computed half-open examples only. Swept queries belong to M1.
            var r = shape.Bounds;
            HitReason reason = x < r.X0 || x >= r.X1 ? HitReason.OutsideX :
                z < r.Z0 || z >= r.Z1 ? HitReason.OutsideZ :
                y >= shape.MaxY || y + (int)data["Height"] <= shape.MinY ? HitReason.OutsideY : HitReason.Hit;
            Check(reason == Read<HitReason>(row[4]), "boundary " + row);
        }
        var arrow = Read<Trajectory>(data["Arrow"]);
        foreach (var row in data["Sweep"].AsArray())
        {
            int target = (int)row["TargetX"], impact = (int)row["ImpactX"];
            Check(arrow.Start.X < impact && impact <= target && target < arrow.End.X &&
                impact == ((int?)row["BlockX"] ?? target) &&
                Read<HitReason>(row["Expected"]) == (impact < target ? HitReason.Blocked : HitReason.Hit), "arrow");
        }
    }

    static SimEvent[] Events(JsonNode data, params SimEventKind[] kinds)
    {
        var events = Read<SimEvent[]>(data["Events"]);
        Check(events.Select(e => e.Kind).SequenceEqual(kinds) && events.All(e => e.RoomInstance == (int)data["Room"]) &&
            events.Zip(events.Skip(1), (a, b) => a.Seq + 1 == b.Seq && a.Tick <= b.Tick).All(v => v), "ordered events");
        return events;
    }

    static void Chain(JsonNode data)
    {
        var links = Read<MechanismLink[]>(data["Links"]);
        var cmds = Read<MechanismCommand[]>(data["Commands"]);
        var a = cmds[0];
        var b = cmds[1];
        Check(a.EffectiveTick == (int)data["Tick"] + 1 && b.EffectiveTick == a.EffectiveTick + (int)data["FuseTicks"] + 1 &&
            b.Source.Equals(a.Target) && b.CauseId == a.CauseId && b.Instigator.Equals(a.Instigator) &&
            b.Hops == a.Hops + 1 && links.Zip(cmds, (l, c) => l.TargetId == c.Target.Id &&
            l.Priority == c.Priority && l.Action == c.Action).All(x => x), "delayed chain");
        var deliveries = Read<int[]>(data["Deliveries"]).Select(i => cmds[i]);
        Check(deliveries.DistinctBy(c => (c.ActivationId, c.Target)).Select(c => c.ActivationId)
            .SequenceEqual(Read<int[]>(data["ExpectedActivations"])), "activation uniqueness");
        var events = Events(data, Round2Events.Landed, Round2Events.DefenseSpent, Round2Events.PrecisionHit,
            Round2Events.MechanismChanged, Round2Events.MechanismChanged);
        Check(events[0].TargetKind == EntityKind.Surface && events[0].B == 2 && events[0].Value == 320 &&
            events[1].B == (int)DefenseFlags.Mirror && events[1].Value == 8 &&
            events[2].Value == 1 && events[2].TargetKind == EntityKind.Actor &&
            events.Skip(3).Zip(cmds, (e, c) => e.C == c.ActivationId && e.Tick == c.EffectiveTick &&
                e.A == c.Target.Id && e.B == (int)MechanismPhase.Warning && e.Value == 33).All(x => x), "event payloads");
    }

    static void Exit(JsonNode data)
    {
        var spawn = Read<SpawnIntent>(data["Spawn"]);
        var objective = Read<ObjectiveState>(data["Objective"]);
        var events = Events(data, Round2Events.ObjectiveAdvanced, Round2Events.ObjectiveDone,
            SimEventKind.RoomCleared, SimEventKind.ExitReady);
        var steps = data["Steps"].AsArray();
        Check(spawn.DueTick - spawn.WarningTick == 45 && events[1].Tick < spawn.DueTick &&
            objective.Done == objective.Required && objective.CompletedThisTick &&
            objective.Phase == ObjectivePhase.ExitReady && events[0].C == events[1].C &&
            events[0].Value == objective.Done && events[1].B == (int)objective.Kind &&
            events[2].Flags == 4 && events[3].A == 1 && events[3].B == 0, "complete before spawn");
        Check(steps.All(s => (int)s["Alive"] > 0 && (int)s["Kills"] == 1) &&
            steps.Skip(1).All(s => (int)s["Pending"] == 0) && !((bool)steps[2]["CanUse"]) &&
            (bool)steps[2]["AboveDoor"] && (bool)steps[3]["CanUse"] && (bool)steps[4]["UsePressed"] &&
            steps.Select(s => Read<RunPhase>(s["Phase"])).SequenceEqual(new[] {
                RunPhase.Combat, RunPhase.ExitReady, RunPhase.ExitReady, RunPhase.ExitReady, RunPhase.Draft
            }), "live enemies, fresh confirmation");
    }

    static void Hud(JsonNode data, JsonNode exit)
    {
        int[] indices = { H.Objective, H.Done, H.Required, H.RemainingTicks, H.ObjectiveFlags, H.Interaction,
            H.Defenses, H.Combo, H.ComboTicks, H.FeedbackSeq, H.Feedback, H.Run };
        Check(indices.SequenceEqual(Enumerable.Range(20, 12)) && H.SlideCooldown == 10, "HUD offsets");
        var meta = Read<WatchMetaV3>(data["Meta"]);
        Check(JsonNode.DeepEquals(data["Meta"], JsonSerializer.SerializeToNode(meta, Json)) &&
            meta.roomKey == "room.1" && meta.rev == 7, "V3 metadata round trip");
        var rows = data["Samples"].AsArray().ToDictionary(r => (string)r["Name"]);
        int[] Slots(string name) => Read<int[]>(rows[name]["Slots"]);
        foreach (var name in rows.Keys)
        {
            var slots = Slots(name);
            Check(GameEntry.Matches((int)data["Version"], 15, slots) && slots[H.Run] == meta.run
                && meta.rev != H.Version, "HUD " + name);
        }
        var beacon = Slots("beacon");
        Check(beacon[H.Objective] == (int)ObjectiveKind.Destroy &&
            (string)rows["beacon"]["Text"] == $"毁掉烽火台 {beacon[H.Done]}/{beacon[H.Required]}" &&
            (string)rows["beacon"]["Hint"] == "机关区" && beacon[H.Defenses] == (int)(DefenseFlags.Mirror | DefenseFlags.Ward)
            && beacon[H.Feedback] == (int)(FeedbackFlags.DefenseSpent | FeedbackFlags.AmmoSpent), "zh beacon");
        int seconds = (Slots("hold")[H.RemainingTicks] + SimTime.Hz - 1) / SimTime.Hz;
        Check((string)rows["hold"]["Text"] == $"守住城门 {seconds} 秒", "hold rounding");
        var done = Slots("done");
        var door = Slots("door");
        var o = Read<ObjectiveState>(exit["Objective"]);
        Check(done[HudSlots.Enemies] == (int)exit["Steps"][1]["Alive"] && done[H.Objective] == (int)o.Kind &&
            done[H.Done] == o.Done && done[H.Required] == o.Required && done[H.ObjectiveFlags] == (int)o.Flags &&
            done[H.FeedbackSeq] == (int)exit["Events"][1]["Seq"] && done[H.Feedback] == (int)FeedbackFlags.ObjectiveDone &&
            door[H.FeedbackSeq] == done[H.FeedbackSeq] && door[H.Feedback] == 0 &&
            door[H.Interaction] == (int)InteractionKind.Exit && door[HudSlots.Flags] == (int)HudFlags.NearExit,
            "state persists without replaying feedback");
    }
}
