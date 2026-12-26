#if AUDIO_CHECKS
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using UnityEngine;
using Westward;
using Westward.Content;
using Westward.Contracts;

static partial class Round2Checks
{
    static readonly SimEvent[] Empty = Array.Empty<SimEvent>();
    static readonly HashSet<string> Keys = new HashSet<string>();
    static SoundBank bank;

    static void Invoke(WatchAudio audio, string method) =>
        typeof(WatchAudio).GetMethod(method, BindingFlags.Instance | BindingFlags.NonPublic).Invoke(audio, null);

    static WatchAudio Rig()
    {
        var rig = new WatchAudio { bank = bank, music = new AudioSource(), effects = new AudioSource() };
        Invoke(rig, "Awake");
        rig.BeginRun();
        return rig;
    }

    static EntityRef Ref(EntityKind kind, int id) => new EntityRef { RoomInstance = 6, Kind = kind, Id = id };

    static Frame Room()
    {
        return new Frame {
            Room = 6, Tick = 90, Phase = RunPhase.Combat, ActorCount = 2,
            Actors = new[] { new ActorView { Id = 1, Kind = ActorKind.Player },
                new ActorView { Id = 2, Kind = ActorKind.Gunner, Pose = ActorPose.Aim } },
            World = new WorldFrame {
                RoomInstance = 6,
                BodyCount = 2, Bodies = new[] {
                    new BodyView { Entity = Ref(EntityKind.Prop, 1), Sliding = true },
                    new BodyView { Entity = Ref(EntityKind.Actor, 1) } },
                MechanismCount = 2, Mechanisms = new[] {
                    new MechanismView { Entity = Ref(EntityKind.Mechanism, 2), Kind = MechanismKind.Barrel },
                    new MechanismView { Entity = Ref(EntityKind.Mechanism, 3), Kind = MechanismKind.Brazier } },
                Threats = new Threat[3], Objective = new ObjectiveState { Required = 2 }
            }
        };
    }

    static SimEvent Event(int seq, SimEventKind kind, int tick, int subject = 1, int target = 0,
        int activation = 0, int value = 0) => new SimEvent { Seq = seq, Kind = kind, Tick = tick,
        RoomInstance = 6, A = subject, B = target, C = activation, Value = value };

    static Threat Lock(int id, int tick, int delay, int source = 2) => new Threat {
        Source = Ref(EntityKind.Actor, source), Targets = TargetMask.Player, ActivationId = id,
        Shape = ShapeKind.GunLine, LockTick = tick, StartTick = tick + delay, EndTick = tick + delay + 1
    };

    static void Wire(string root)
    {
        AudioClip Clip(string path) => new AudioClip { name = Path.GetFileNameWithoutExtension(path) };
        bank = new SoundBank {
            siege = Clip("gate_siege_45s"),
            cues = Directory.GetFiles(Path.Combine(root, "Resources/Combat"), "*.ogg").Select(Clip).ToArray()
        };
        foreach (var cue in bank.cues) Keys.Add(cue.name);
        foreach (string path in Directory.GetFiles(Path.Combine(root, "Runtime/Audio/Resources/Wave2"), "*.ogg"))
        {
            var cue = Clip(path);
            Keys.Add(cue.name);
            Resources.Sounds.Add("Wave2/" + cue.name, cue);
        }
        Check(Keys.Count == 15, "inventory");
        foreach (var entry in Resources.Sounds.ToArray())
        {
            Resources.Sounds.Remove(entry.Key);
            try { Rig(); throw new Exception("accepted missing cue " + entry.Key); }
            catch (TargetInvocationException e) when (e.InnerException is KeyNotFoundException &&
                e.InnerException.Message.Contains(entry.Key)) { }
            Resources.Sounds.Add(entry.Key, entry.Value);
        }
        var rig = Rig();
        var pulse = rig.gameObject.Extra;
        var f = Room();
        rig.Sync(f, Empty, false);
        Check(rig.music.clip.name == "street_alley_tension" && rig.music.loop && rig.music.Starts == 1 &&
            pulse.clip.name == "layer_combat_pulse" && pulse.loop && !pulse.playOnAwake && pulse.Starts == 1 &&
            pulse.volume == 0 && rig.effects.Heard.Single().name == "menu_confirm", "score start");
        f.World.SpawnCount = 1;
        f.Tick += 18;
        rig.Sync(f, Empty, false);
        float full = pulse.volume;
        Check(full > 0 && Math.Abs(rig.music.volume + full - bank.musicVolume) < .0001f, "pulse attack");
        f.World.SpawnCount = 0;
        f.Tick += 15;
        rig.Sync(f, Empty, false);
        Check(Math.Abs(pulse.volume * 2 - full) < .0001f, "pulse release");
        f.World.Threats[0] = Lock(1, f.Tick, 54);
        f.World.ThreatCount = 1;
        rig.Sync(f, Empty, false);
        Check(rig.music.volume + pulse.volume <= .31f * bank.musicVolume && rig.effects.Heard[^1].name == "enemy_warn",
            "duck both tracks for warning");
        int count = rig.effects.Heard.Count, stops = rig.effects.Stops;
        f.World.Bodies[1].Sliding = true;
        var shots = new[] { Event(1, SimEventKind.Shot, f.Tick) };
        rig.Sync(f, shots, true);
        Check(rig.music.mute && pulse.mute && rig.effects.mute && rig.effects.Stops == stops + 1, "mute");
        rig.Sync(f, shots, false);
        f.Paused = true;
        shots[0].Seq = 2;
        rig.Sync(f, shots, false);
        Check(AudioListener.pause && rig.effects.mute, "paused");
        f.Paused = false;
        rig.Sync(f, shots, false);
        Check(!AudioListener.pause && !rig.music.mute && !pulse.mute && !rig.effects.mute &&
            rig.music.Starts == 1 && pulse.Starts == 1 && rig.effects.Heard.Count == count, "no replay on restore");
        f.Phase = RunPhase.ExitReady;
        int off = pulse.Stops;
        rig.Sync(f, Empty, false);
        Check(pulse.Stops == off + 1 && pulse.volume == 0, "loops stop together");
        f.World = null;
        f.Room = 12;
        f.Phase = RunPhase.Combat;
        f.BossHp = 1650;
        rig.Sync(f, Empty, false);
        f.Tick += 4801;
        rig.Sync(f, new[] { Event(3, SimEventKind.BossPhase, f.Tick) }, false);
        Check(!rig.music.loop && rig.music.clip == bank.siege && rig.music.Starts == 2 && pulse.Starts == 1 &&
            rig.effects.Heard.Count(h => h.name == "gate_slam") == 2, "V2 boss change must not restart siege");
        f.Paused = true;
        rig.Sync(f, Empty, false);
        Invoke(rig, "OnDisable");
        Check(!AudioListener.pause, "restore audio listener");
        Console.WriteLine("PASS Wave2 runtime binding, 6 missing-file errors, 48/16 loops, gain, mute, pause, siege");
    }

    static void AudioBatches()
    {
        var batch = new[] {
            Event(1, Round2Events.Landed, 90, value: 768),
            Event(2, Round2Events.DefenseSpent, 92, 1, 1, 40, 8),
            Event(3, Round2Events.DefenseSpent, 92, 1, 2, 40, 5),
            Event(4, SimEventKind.Damage, 92, 1, 2, 40, 2),
            Event(5, SimEventKind.Shot, 96), Event(6, Round2Events.PrecisionHit, 96, 1, 2, 49, 1),
            Event(7, Round2Events.MechanismChanged, 97, 2, 1, 51, 33),
            Event(8, Round2Events.MechanismChanged, 130, 2, 2, 51),
            Event(9, Round2Events.MechanismChanged, 130, 2, 2, 51),
            Event(10, Round2Events.MechanismChanged, 131, 3, 1, 52),
            Event(11, Round2Events.MechanismChanged, 167, 3, 2, 52),
            Event(12, Round2Events.ObjectiveAdvanced, 167, value: 1),
            Event(13, SimEventKind.PerfectDodge, 168),
            Event(14, SimEventKind.CounterHit, 169),
            Event(15, Round2Events.ObjectiveAdvanced, 170, value: 2),
            Event(16, Round2Events.ObjectiveDone, 170), Event(17, SimEventKind.RoomCleared, 170),
            Event(18, SimEventKind.ProfileAward, 170), Event(19, SimEventKind.ExitReady, 170),
            Event(20, SimEventKind.DraftOffered, 171), Event(21, SimEventKind.RewardTaken, 172)
        };
        foreach (int ticks in new[] { 1, 2, 5 })
        {
            var heard = new List<string>();
            var router = new CueRouter((key, gain) => heard.Add(key), Keys.Contains);
            var f = Room();
            for (int end = 89 + ticks; end < 173 + ticks; end += ticks)
            {
                f.Tick = end;
                f.World.Bodies[1].Sliding = end >= 104 && end < 120;
                var events = batch.Where(e => end - ticks < e.Tick && e.Tick <= end).ToArray();
                router.Flush(f, events, false);
                router.Flush(f, events, false);
            }
            Check(heard.SequenceEqual(new[] { "menu_confirm", "afterimage_whoosh", "prop_break", "actor_hit",
                "shot", "afterimage_whoosh", "prop_break", "prop_break", "menu_confirm", "reload_solved",
                "prop_break", "gate_winch_start", "menu_confirm", "talent_pick" }), "batch " + ticks + ": " +
                string.Join(",", heard));
            heard.Clear();
            router.BeginRun();
            router.Flush(f, batch, true);
            router.Flush(f, batch, false);
            Check(heard.Count == 0, "silent retry");
            router.BeginRun();
            router.Flush(f, batch, false);
            Check(heard.Count == 13, "fresh retry");
        }
        Console.WriteLine("PASS V3 1/2/5 tick batches, six new events, two chain links, gold, slides, gate and draft");
    }

    static void Round3Audio()
    {
        var heard = new List<string>();
        var router = new CueRouter((key, gain) => heard.Add(key), Keys.Contains);
        var f = Room();
        var events = new[] {
            Event(1, Round2Events.DoubleJumped, 90),
            Event(2, Round2Events.MeleeSlash, 90, activation: 2, value: 2),
            Event(3, Round2Events.TargetLockChanged, 90, target: 2, activation: 1),
            Event(4, Round2Events.StatusChanged, 90),
            Event(5, Round2Events.LockedDoorTouched, 90),
            Event(6, Round2Events.TutorialStepChanged, 90)
        };
        router.Flush(f, events, false);
        router.Flush(f, events, false);
        Check(heard.SequenceEqual(new[] { "menu_confirm", "afterimage_whoosh", "afterimage_whoosh",
            "actor_hit", "menu_confirm", "gate_slam" }), "V4 batch");
        heard.Clear();
        router.BeginRun();
        router.Flush(f, events, true);
        router.Flush(f, events, false);
        Check(heard.Count == 0, "V4 muted events stay consumed");
        Console.WriteLine("PASS V4 cues, mute and replay");
    }

    static void AudioGuns()
    {
        foreach (string mode in new[] { "visible", "skipped", "event", "cancelled", "revoked", "muted", "volley" })
        {
            var heard = new List<(string key, float gain)>();
            var router = new CueRouter((key, gain) => heard.Add((key, gain)), Keys.Contains);
            var f = Room();
            f.World.Threats[0] = Lock(1, f.Tick, 54);
            f.World.Threats[1] = Lock(2, f.Tick, 54); // Outside Count.
            f.World.ThreatCount = 1;
            router.Flush(f, new[] { Event(1, SimEventKind.Shot, f.Tick) }, false);
            Check(router.Duck && heard[1].key == "enemy_warn" && heard[1].gain > heard[2].gain,
                "warning priority");
            if (mode == "revoked")
            {
                f.Tick = 120;
                f.World.ThreatCount = 0;
                router.Flush(f, Empty, false);
            }
            f.Tick = mode == "visible" ? 144 : 147;
            f.World.ThreatCount = mode == "volley" ? 1 : 0;
            f.World.Threats[0] = Lock(3, 144, 48);
            f.Actors[1].Pose = mode == "visible" ? ActorPose.Fire : mode == "volley" ? ActorPose.Aim : ActorPose.Recover;
            f.Actors[1].PoseAgeTicks = mode == "visible" ? 0 : 2;
            if (mode == "cancelled") f.ActorCount = 1;
            var events = mode == "event" ? new[] { Event(2, SimEventKind.Shot, 144, 2) } : Empty;
            router.Flush(f, events, mode == "muted");
            router.Flush(f, events, false);
            if (mode == "volley")
            {
                f.Tick = 192;
                f.Actors[1].Pose = ActorPose.Fire;
                f.Actors[1].PoseAgeTicks = 0;
                router.Flush(f, Empty, false);
                router.Flush(f, Empty, false);
            }
            Check(heard.Count(h => h.key == "shot_enemy") == (mode == "volley" ? 2 :
                mode == "cancelled" || mode == "revoked" || mode == "muted" ? 0 : 1), "gun " + mode);
        }
        Console.WriteLine("PASS V3 gun activation, explicit shots, cancellation, muted release and same-tick relock");
    }

    static void AudioRevisit()
    {
        var heard = new List<string>();
        var router = new CueRouter((key, gain) => heard.Add(key), Keys.Contains);
        var f = Room();
        f.World.Threats[0] = Lock(1, f.Tick, 54);
        f.World.ThreatCount = 1;
        var act = Event(1, Round2Events.MechanismChanged, f.Tick, 2, 2, 101);
        router.Flush(f, new[] { act }, false);
        f.World.RoomInstance++;
        router.Flush(f, new[] { act }, false);
        Check(heard.Count == 3, "stale visit or repeated sequence");
        f.World.Mechanisms[0].Entity.RoomInstance++;
        f.World.Threats[0].Source.RoomInstance++;
        act.RoomInstance++;
        act.Seq++;
        router.Flush(f, new[] { act }, false);
        Check(heard.SequenceEqual(new[] { "menu_confirm", "enemy_warn", "prop_break", "enemy_warn", "prop_break" }),
            "same room number must have independent visit IDs");
        Console.WriteLine("PASS V3 repeated room number, stale entity rejection, independent visit and sequence");
    }

    static void SoakAudio()
    {
        var router = new CueRouter((key, gain) => { }, Keys.Contains);
        var f = Room();
        f.World.ThreatCount = 1;
        var events = new SimEvent[1];
        void Run(int at, int end)
        {
            for (int i = at; i <= end; i++)
            {
                f.Tick = i;
                f.World.Threats[0] = Lock(i, i, 54);
                events[0] = Event(i, Round2Events.MechanismChanged, i, 2, 2, i);
                router.Flush(f, events, false);
            }
        }
        Run(1, 4000);
        long start = GC.GetAllocatedBytesForCurrentThread();
        Run(4001, 40000);
        long allocated = GC.GetAllocatedBytesForCurrentThread() - start;
        Check(allocated == 0, "activation memory grew by " + allocated);
        Console.WriteLine("PASS 36,000 ticks with new activations each tick, zero bytes allocated after warmup");
    }

    static string[] AudioCampaign(int ticks)
    {
        var sim = New();
        var heard = new List<string>();
        var router = new CueRouter((key, gain) => heard.Add(key), Keys.Contains);
        int pending = 0, shots = 0;
        foreach (var input in Pilot(sim))
        {
            var phase = sim.Frame.Phase;
            var frame = sim.Step(input);
            if (++pending < ticks && phase == frame.Phase) continue;
            shots += Count(sim, SimEventKind.Shot);
            router.Flush(frame, sim.Events, false);
            int n = heard.Count;
            router.Flush(frame, sim.Events, false);
            Check(heard.Count == n, "replayed display " + Where(sim));
            sim.ClearEvents();
            pending = 0;
        }
        int Heard(string key) => heard.Count(h => h == key);
        Check(sim.Frame.Phase == RunPhase.Won && Heard("talent_pick") == 11 && Heard("shot") == shots &&
            Heard("enemy_warn") > 0 && Heard("shot_enemy") > 0 && Heard("gate_slam") == 2 &&
            Heard("segment_clear") == 1 && !router.Siege, "12-room audio " + Where(sim));
        Console.WriteLine($"PASS V3 12-room pilot, batch={ticks}, player={shots}, enemy={Heard("shot_enemy")}, " +
            $"warnings={Heard("enemy_warn")}, picks={Heard("talent_pick")}, total={heard.Count}");
        return heard.OrderBy(h => h, StringComparer.Ordinal).ToArray();
    }

    static void Main(string[] args)
    {
        Wire(args[0]);
        AudioBatches();
        Round3Audio();
        AudioGuns();
        AudioRevisit();
        SoakAudio();
        rules = new RulesCompiler().Compile(CampaignRules.CreateRound2());
        var baseline = AudioCampaign(1);
        foreach (int ticks in new[] { 2, 5 })
            Check(baseline.SequenceEqual(AudioCampaign(ticks)), "per-cue counts changed at " + ticks);
    }
}
#endif
