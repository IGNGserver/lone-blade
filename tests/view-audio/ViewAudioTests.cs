using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.Json;
using System.Text.Json.Serialization;
using Westward;
using Westward.Contracts;

static class ViewAudioTests
{
    const uint Gold = 0xffd079ff;
    static readonly JsonSerializerOptions Json = new JsonSerializerOptions {
        IncludeFields = true, Converters = { new JsonStringEnumConverter() }
    };
    static string root;
    static T Read<T>(string name) => JsonSerializer.Deserialize<T>(
        File.ReadAllText(Path.Combine(root, "tests/contracts/fixtures", name + ".json")), Json);
    static Frame Lock() => Read<Frame>("frame-gunner-lock");
    static SimEvent[] Exchange() => Read<SimEvent[]>("events-perfect-counter");
    static void Check(bool ok, string detail)
    {
        if (!ok) throw new Exception(detail);
    }

    static void Missing(Action action, string key)
    {
        try { action(); }
        catch (KeyNotFoundException e) when (e.Message.Contains(key)) { return; }
        throw new Exception("Expected named missing key " + key);
    }

    record Quad(string Key, float X, float Y, float W, float H, bool Left, uint Color);
    static readonly List<Quad> quads = new List<Quad>();
    static HashSet<string> sprites, clips;
    static void Draw(string key, float x, float y, float w, float h, bool flip, uint tint, float angle)
    {
        Check(sprites.Contains(key) && !key.StartsWith("child_"), "unexpected key " + key);
        Check(float.IsFinite(x + y + w + h + angle) && w > 0 && h > 0, "invalid quad " + key);
        quads.Add(new Quad(key, x, y, w, h, flip, tint));
    }

    static void Mapping()
    {
        string file = "Unity/Assets/Resources/frames.txt";
        sprites = File.ReadLines(Path.Combine(root, file)).Select(line => line.Split(' ')[1]).ToHashSet();
        sprites.Add("-");
        foreach (var missing in sprites)
            Missing(() => new PixelPainter(Draw, key => key != missing && sprites.Contains(key)), missing);
        var painter = new PixelPainter(Draw, sprites.Contains);
        Check(painter.PoseKey(ActorKind.Player, ActorPose.Walk, 6) == "soldier_step" &&
              painter.PoseKey(ActorKind.Axe, ActorPose.Peak, 1) == "en_brk_windup_peak" &&
              painter.PoseKey(ActorKind.Shield, ActorPose.Bash, 0) == "en_shd_bash" &&
              painter.PoseKey(ActorKind.Boss, ActorPose.Thrust, 0) == "en_ldr_walk",
              "pose selection");
        Frame f = Lock();
        var before = JsonSerializer.Serialize(f, Json);
        quads.Clear();
        painter.Paint(f);
        Check(before == JsonSerializer.Serialize(f, Json), "paint mutated frame");
        Check(quads[0].Key == "street" && quads[0].W == 640 && quads[0].H == 360, "background");
        var gun = quads.Single(q => q.Key == "en_gun_aim");
        Check(gun.Left && gun.X == 315 && gun.Y + gun.H / 2 == 306, "gunner anchor");
        Check(quads.Count(q => q.Key == "soldier_idle" && q.Color == Gold) == 4, "armed outline");
        var stripe = quads.Single(q => q.Color == 0xee351450);
        Check(stripe.X == 170 && stripe.Y == 306 && stripe.W == 290 && stripe.H == 16, "exact footprint");
        int wood = quads.FindIndex(q => q.Key == "cover_wood");
        Check(quads.FindLastIndex(q => q.Key == "dp_shadow_contact") < quads.IndexOf(stripe) &&
              quads.IndexOf(stripe) < wood && wood < quads.IndexOf(gun) &&
              quads[wood + 1].Color == 0x170f13ee && quads[wood + 2].Color == 0x170f13ee, "layering and cracks");
        float gap = quads[^1].X - quads[^2].X;
        Check(gap > 3 && gap < 287 && quads[^1].Color == Gold, "moving end caps");
        f.Attacks[0].Stage = 1;
        f.Attacks[0].TicksToResolve = 0;
        quads.Clear();
        painter.Paint(f);
        Check(quads[^1].X - quads[^2].X == 3, "caps meet at resolution");
        f.Attacks[0].Stage = 2;
        f.ActorCount = f.PropCount = 0;
        f.Room = 6;
        f.Exit.State = ExitState.Ready;
        f.Exit.CanUse = true;
        quads.Clear();
        painter.Paint(f);
        Check(quads[0].Key == "tower" && quads[^1].W == 48 &&
              quads.Any(q => q.Key == "flag_red_2" && q.X == f.Exit.X - 18), "ready pennant");
        Check(!quads.Any(q => q.Key == "cover_wood" || q.Key == "en_gun_aim" || q.W == 290), "done/count");
        f.Room = 12;
        f.Exit.State = ExitState.Open;
        f.ActorCount = f.PropCount = 1;
        f.Attacks[0].Stage = 0;
        f.Attacks[0].TicksToResolve = 24;
        f.Actors[0].X = 90.4f;
        f.Actors[0].Y = 305.9f;
        f.Actors[0].Flags = 0;
        var poses = new HashSet<string>();
        foreach (ActorKind kind in Enum.GetValues<ActorKind>())
            foreach (ActorPose pose in Enum.GetValues<ActorPose>())
                for (int age = 0; age < 36; age++)
                {
                    f.Actors[0].Kind = kind;
                    f.Actors[0].Pose = pose;
                    f.Actors[0].PoseAgeTicks = age;
                    quads.Clear();
                    painter.Paint(f);
                    var body = quads.Single(q => q.Key == painter.PoseKey(kind, pose, age));
                    poses.Add(body.Key);
                    string prefix = kind switch {
                        ActorKind.Player => "soldier_", ActorKind.Axe => "en_brk_", ActorKind.Gunner => "en_gun_",
                        ActorKind.Boss => "en_ldr_", ActorKind.Shield => "en_shd_", _ => throw new Exception()
                    };
                    Check(body.Key.StartsWith(prefix), $"{kind} {pose} produced {body.Key}");
                    Check(body.Y + body.H / 2 == 306 && quads[0].Key == "gate", "foot snap");
                }
        Check(poses.SetEquals(sprites.Where(s => s.StartsWith("soldier_") || s.StartsWith("en_"))),
              "unreachable actor frame");
        foreach (AttackKind kind in Enum.GetValues<AttackKind>())
            foreach (byte stage in new byte[] { 0, 1 })
            {
                f.Attacks[0].Kind = kind;
                f.Attacks[0].Stage = stage;
                quads.Clear();
                painter.Paint(f);
                Check(quads.Any(q => q.W == 290 && q.H == 16), "bounds for " + kind);
            }
        foreach (PropKind kind in Enum.GetValues<PropKind>())
            foreach (PropState state in Enum.GetValues<PropState>())
            {
                f.Props[0].Kind = kind;
                f.Props[0].State = state;
                quads.Clear();
                painter.Paint(f);
            }
        Console.WriteLine("PASS: " + file + " poses, geometry, props, exits, named failure");
    }

    static void Hit()
    {
        var painter = new PixelPainter(Draw, sprites.Contains);
        var f = Lock();
        f.Actors[0].Flags = 0;
        f.AttackCount = 0;
        f.Tick = 50;
        painter.Paint(f);
        var hit = new[] { new SimEvent { Seq = 1, Tick = 51, Kind = SimEventKind.CounterHit, A = 1, B = 2 } };
        for (f.Tick = 51; f.Tick <= 57; f.Tick++)
        {
            quads.Clear();
            painter.Paint(f, hit);
            Check(quads.Count(q => q.Key == "en_gun_aim" && q.Color == Gold) == (f.Tick < 54 ? 4 : 0),
                  "three-tick counter outline");
            Check(quads.Any(q => q.Key == "hit_spark_0" && q.Color == Gold) == (f.Tick < 57), "spark lifetime");
        }
        f.ActorCount = 1;
        f.Actors[1] = default;
        hit[0].Seq = 2;
        hit[0].Tick = f.Tick;
        quads.Clear();
        painter.Paint(f, hit);
        Check(quads.Any(q => q.Key == "hit_spark_0" && q.X == 315), "fatal target snapshot");
        painter.BeginRun();
        quads.Clear();
        painter.Paint(f);
        Check(!quads.Any(q => q.Key == "hit_spark_0"), "reset VFX");
    }

    static void Routing()
    {
        var heard = new List<string>();
        var gains = new List<float>();
        void Play(string key, float gain)
        {
            Check(clips.Contains(key) && gain > 0 && gain <= 1, "bad output " + key);
            heard.Add(key);
            gains.Add(gain);
        }
        foreach (var missing in clips)
            Missing(() => new CueRouter(Play, key => key != missing && clips.Contains(key)), missing);
        var router = new CueRouter(Play, clips.Contains);
        var events = Exchange();
        string before = JsonSerializer.Serialize(events, Json);
        var f = new Frame { Room = 4, Phase = RunPhase.ExitReady, Tick = 445 };
        router.Flush(f, events.Take(2).ToArray(), false);
        router.Flush(f, events, false);
        router.Flush(f, events, false);
        Check(heard.SequenceEqual(new[] { "shot", "reload_solved", "prop_break", "gate_winch_start", "segment_clear" }),
              "counter lost, reordered or replayed");
        Check(before == JsonSerializer.Serialize(events, Json), "events mutated");
        router.BeginRun();
        heard.Clear();
        gains.Clear();
        f = Lock();
        before = JsonSerializer.Serialize(f, Json);
        router.Flush(f, new[] { events[0] }, false);
        Check(before == JsonSerializer.Serialize(f, Json), "audio mutated frame");
        Check(heard.SequenceEqual(new[] { "enemy_warn", "shot" }) && gains[0] > gains[1] && router.Duck, "priority");
        var empty = Array.Empty<SimEvent>();
        f.Tick += 11;
        f.Attacks[0].Id++;
        router.Flush(f, empty, false);
        f.Tick++;
        router.Flush(f, empty, false);
        Check(heard.Count == 2, "suppressed warning replay");
        f.Attacks[0].Id++;
        router.Flush(f, empty, false);
        Check(heard.Count == 3 && heard[^1] == "enemy_warn", "12-tick limit");
        f.Tick += 22;
        router.Flush(f, empty, false);
        Check(!router.Duck && heard.Count == 3, "held warning");
        f.Attacks[0].Id++;
        router.Flush(f, events, true);
        router.Flush(f, events, false);
        Check(heard.Count == 3, "muted events replayed");
        router.BeginRun();
        heard.Clear();
        f.AttackCount = 0;
        var cues = new[] {
            SimEventKind.BossPhase, SimEventKind.Shot, SimEventKind.ReloadDone, SimEventKind.PropLit,
            SimEventKind.PropBurst, SimEventKind.Damage, SimEventKind.Damage, SimEventKind.BossPhase
        }.Select((kind, i) => new SimEvent { Kind = kind, A = i == 6 ? 2 : 1, Seq = i + 1, Tick = f.Tick }).ToArray();
        router.Flush(f, cues, false);
        Check(router.Siege && heard.SequenceEqual(new[] { "gate_slam", "shot", "reload_solved", "gate_winch_start",
              "prop_break", "actor_hit" }), "boss, props and player-only hurt");
        f.Tick += 6000;
        router.Flush(f, empty, false);
        Check(router.Siege && heard.Count == 6, "boss must not follow track duration");
        f.Phase = RunPhase.Lost;
        router.Flush(f, new[] { new SimEvent { Kind = SimEventKind.RunLost, Seq = 9, Tick = f.Tick } }, false);
        Check(!router.Siege && heard[^1] == "campaign_failed", "loss stops music");
        router.BeginRun();
        f.Phase = RunPhase.Combat;
        f.BossHp = 1650;
        router.Flush(f, empty, false);
        Check(router.Siege && heard[^1] == "gate_slam", "boss entry");
        f.Phase = RunPhase.Won;
        int count = heard.Count;
        router.Flush(f, new[] {
            new SimEvent { Kind = SimEventKind.RunWon, Seq = 1, Tick = f.Tick },
            new SimEvent { Kind = SimEventKind.ProfileAward, Seq = 2, Tick = f.Tick }
        }, false);
        Check(!router.Siege && heard.Count == count + 1 && heard[^1] == "segment_clear", "win and final award");
        Console.WriteLine("PASS: ordered exchange, warning priority, mute, retry, boss and results");
    }

    static void EventSweep()
    {
        var expected = new Dictionary<SimEventKind, string> {
            [SimEventKind.Shot] = "shot", [SimEventKind.ShotHit] = null,
            [SimEventKind.PerfectDodge] = "reload_solved", [SimEventKind.CounterHit] = "prop_break",
            [SimEventKind.Damage] = "actor_hit", [SimEventKind.EnemyDied] = null,
            [SimEventKind.ReloadDone] = "reload_solved", [SimEventKind.PropLit] = "gate_winch_start",
            [SimEventKind.PropBurst] = "prop_break", [SimEventKind.RoomCleared] = "gate_winch_start",
            [SimEventKind.ExitReady] = null, [SimEventKind.DraftOffered] = null,
            [SimEventKind.RewardTaken] = null, [SimEventKind.HealApplied] = null,
            [SimEventKind.BossPhase] = "gate_slam", [SimEventKind.RunWon] = "segment_clear",
            [SimEventKind.RunLost] = "campaign_failed", [SimEventKind.ProfileAward] = "segment_clear"
        };
        var heard = new List<string>();
        var frame = Lock();
        frame.AttackCount = 0;
        var router = new CueRouter((key, gain) => heard.Add(key), clips.Contains);
        foreach (var kind in Enum.GetValues<SimEventKind>())
        {
            router.BeginRun();
            heard.Clear();
            var batch = new[] { new SimEvent { Seq = 1, Tick = frame.Tick, A = 1, Kind = kind } };
            router.Flush(frame, batch, false);
            router.Flush(frame, batch, false);
            Check(heard.SingleOrDefault() == expected[kind], $"wrong cue for {kind}");
        }
        // Exercise the proposed bank separately from the imported clips.
        string[] extra = { "afterimage_whoosh", "shot_enemy", "talent_pick", "menu_confirm" };
        var bank = clips.Concat(extra).ToHashSet();
        foreach (string missing in extra)
            Missing(() => new CueRouter((key, gain) => { }, key => key != missing && bank.Contains(key)), missing);
        router = new CueRouter((key, gain) => heard.Add(key), bank.Contains);
        heard.Clear();
        frame.Actors[0].Pose = ActorPose.Roll;
        var events = new[] {
            new SimEvent { Seq = 1, Kind = SimEventKind.Shot, A = 2 },
            new SimEvent { Seq = 2, Kind = SimEventKind.PerfectDodge },
            new SimEvent { Seq = 3, Kind = SimEventKind.RewardTaken }
        };
        router.Flush(frame, events, false);
        router.Flush(frame, events, false);
        Check(heard.SequenceEqual(extra), "extended cue selection");
        router.BeginRun();
        heard.Clear();
        router.Flush(frame, events, true);
        router.Flush(frame, events, false);
        Check(heard.Count == 0, "muted roll or extended event leaked");
        Console.WriteLine($"PASS: {expected.Count} event mappings, named missing cues and extended bank fixture");
    }

    static void CatchUp()
    {
        var heard = new List<string>();
        var router = new CueRouter((key, gain) => heard.Add(key), clips.Contains);
        var f = Lock();
        f.AttackCount = 0;
        var none = Array.Empty<SimEvent>();
        SimEvent Event(int seq, SimEventKind kind, int tick, int prop = 0, int activation = 0) =>
            new SimEvent { Seq = seq, Kind = kind, Tick = tick, A = prop, C = activation };
        var chain = new[] {
            Event(1, SimEventKind.PropLit, 10, 4, 101),
            Event(2, SimEventKind.PropBurst, 43, 4, 101),
            Event(3, SimEventKind.PropLit, 43, 5, 102),
            Event(4, SimEventKind.PropLit, 43, 6, 103),
            Event(5, SimEventKind.PropBurst, 76, 5, 102),
            Event(6, SimEventKind.PropBurst, 76, 6, 103),
            Event(7, SimEventKind.PropBurst, 76, 6, 103),
            Event(8, SimEventKind.CounterHit, 77),
            Event(9, SimEventKind.RunLost, 78)
        };
        foreach (int ticks in new[] { 1, 2, 5 })
        {
            router.BeginRun();
            heard.Clear();
            for (int end = ticks; end <= 80; end += ticks)
            {
                f.Tick = end;
                f.Phase = end >= 78 ? RunPhase.Lost : RunPhase.Combat;
                var batch = chain.Where(e => end - ticks < e.Tick && e.Tick <= end).ToArray();
                router.Flush(f, batch, false);
                router.Flush(f, batch, false);
            }
            Check(heard.SequenceEqual(new[] { "gate_winch_start", "prop_break", "gate_winch_start",
                "gate_winch_start", "prop_break", "prop_break", "prop_break", "campaign_failed" }),
                "activation chain or final counter at " + ticks);
        }
        router.BeginRun();
        heard.Clear();
        router.Flush(f, chain.Take(4).ToArray(), true);
        router.Flush(f, chain, false);
        Check(heard.SequenceEqual(new[] { "prop_break", "prop_break", "prop_break", "campaign_failed" }),
              "partial mute lost new events or replayed old events");

        foreach (string mode in new[] { "visible", "skipped", "event", "muted", "cancelled" })
        {
            router.BeginRun();
            heard.Clear();
            f = Lock();
            router.Flush(f, none, false);
            int at = f.Tick + f.Attacks[0].TicksToResolve;
            f.Tick = mode == "visible" ? at : at + 3;
            f.AttackCount = 0;
            f.Actors[1].Pose = mode == "visible" ? ActorPose.Fire : ActorPose.Recover;
            f.Actors[1].PoseAgeTicks = mode == "visible" ? 0 : 2;
            if (mode == "cancelled") f.ActorCount = 1;
            var events = mode == "event" ? new[] { Event(1, SimEventKind.Shot, at, 2) } : none;
            router.Flush(f, events, mode == "muted");
            router.Flush(f, events, false);
            Check(heard.SequenceEqual(mode == "cancelled" || mode == "muted" ?
                new[] { "enemy_warn" } : new[] { "enemy_warn", "shot" }), "enemy fire " + mode);
        }

        router.BeginRun();
        heard.Clear();
        f = Lock();
        f.Room = 12;
        f.AttackCount = 0;
        f.BossHp = 1650;
        router.Flush(f, none, false);
        f.Tick += 4801;
        router.Flush(f, none, false);
        f.BossHp = 825;
        var change = new[] { Event(1, SimEventKind.BossPhase, f.Tick) };
        router.Flush(f, change, false);
        router.Flush(f, change, false);
        Check(router.Siege && heard.SequenceEqual(new[] { "gate_slam", "gate_slam" }), "entry and phase accent");
        var painter = new PixelPainter(Draw, sprites.Contains);
        quads.Clear();
        painter.Paint(f, change);
        Check(quads.Count(q => q.Key.StartsWith("flame_")) == 2, "phase lamps");
        f.Tick += 60;
        quads.Clear();
        painter.Paint(f, change);
        Check(!quads.Any(q => q.Key.StartsWith("flame_")), "phase replay reset lamps");
        f.Phase = RunPhase.ExitReady;
        router.Flush(f, new[] { Event(2, SimEventKind.RoomCleared, f.Tick) }, false);
        Check(!router.Siege && heard[^1] == "gate_winch_start", "clear stops siege");
        Console.WriteLine("PASS: chained hazards, 1/2/5 tick batches, mute, enemy fire and boss transition");
    }

    static void Main(string[] args)
    {
        root = args[0];
        clips = Directory.GetFiles(Path.Combine(root, "Unity/Assets/Resources/Combat"), "*.ogg")
            .Select(Path.GetFileNameWithoutExtension).ToHashSet();
        Mapping();
        Hit();
        Routing();
        EventSweep();
        CatchUp();
    }
}
