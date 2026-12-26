using System;
using System.Collections.Generic;
using Westward.Contracts;

namespace Westward
{
    // One instance per listener. BeginRun is the only reset of the run-local sequence.
    public sealed partial class CueRouter
    {
        readonly Action<string, float> play;
        readonly bool extended, wave2;
        HashSet<int> seenLocks = new HashSet<int>(), liveLocks = new HashSet<int>();
        readonly Dictionary<(SimEventKind, int, int), int> activations = new Dictionary<(SimEventKind, int, int), int>();
        readonly List<(int owner, int tick, int activation)> pendingShots = new List<(int, int, int)>();
        readonly List<int> shotTicks = new List<int>();
        int lastSeq, room, visit, lastWarning, duckUntil, lastClear, player;
        bool bossStarted, phaseChanged, rolling, confirmStart, gatePlayed;
        public bool Siege { get; private set; }
        public bool Duck { get; private set; }
        public bool Pressure { get; private set; }

        // The isolated V2 checker compiles only FrameContracts + EventContracts.
        // Unity also includes the WorldFrame reader in CueRouter.World.cs.
        partial void Visit(Frame frame, ref int instance);
        partial void WorldLocks(Frame frame, ref int warning);
        partial void WorldShot(Frame frame, int owner, int tick, int activation, ref bool confirmed);
        partial void Slide(Frame frame, ref bool sliding);
        partial void WorldCue(Frame frame, SimEvent e, ref string key, ref float gain);

        public CueRouter(Action<string, float> play, Func<string, bool> contains)
        {
            this.play = play;
            void Require(string key)
            {
                if (!contains(key)) throw new KeyNotFoundException("Missing cue: " + key);
            }
            foreach (string key in new[] { "enemy_warn", "shot", "actor_hit", "gate_slam", "gate_winch_start",
                "prop_break", "reload_solved", "segment_clear", "campaign_failed" }) Require(key);
            // The older four-effect bank is still valid. The Wave 2 mix requires both tracks.
            string[] extra = { "afterimage_whoosh", "shot_enemy", "talent_pick", "menu_confirm" };
            wave2 = contains("street_alley_tension") || contains("layer_combat_pulse");
            if (wave2)
            {
                Require("street_alley_tension");
                Require("layer_combat_pulse");
                extended = true;
            }
            foreach (string key in extra) extended |= contains(key);
            if (extended)
                foreach (string key in extra) Require(key);
            BeginRun();
        }

        public void BeginRun()
        {
            lastSeq = player = 0;
            lastClear = -1;
            confirmStart = wave2;
            EnterRoom(0, -1);
        }

        void EnterRoom(int id, int instance)
        {
            room = id;
            visit = instance;
            lastWarning = -100;
            duckUntil = 0;
            Siege = bossStarted = phaseChanged = Duck = rolling = Pressure = gatePlayed = false;
            seenLocks.Clear();
            liveLocks.Clear();
            activations.Clear();
            pendingShots.Clear();
        }

        // Keep only current locks and the most recent activation of each prop/phase.
        // A long room therefore costs no more memory than a busy short one.
        bool Repeated(in SimEvent e, int phase = 0)
        {
            if (e.C == 0) return false;
            var key = (e.Kind, e.A, phase);
            if (activations.TryGetValue(key, out int id) && id == e.C) return true;
            activations[key] = e.C;
            return false;
        }

        void Lock(int id, int start, int gunner, int due, ref int warning)
        {
            Pressure = true;
            if (!liveLocks.Add(id) || seenLocks.Contains(id)) return;
            if (gunner != 0) pendingShots.Add((gunner, due, id));
            if (start - lastWarning >= 12) warning = Math.Max(warning, start);
        }

        void Warn(Frame frame, bool muted)
        {
            int warning = -1;
            Pressure = frame.ActorCount >= 4;
            liveLocks.Clear();
            if (visit >= 0) WorldLocks(frame, ref warning);
            else
            {
                for (int i = 0; i < frame.AttackCount; i++)
                {
                    var a = frame.Attacks[i];
                    if (a.Stage != 0 || (a.Flags & 2) == 0) continue;
                    bool gun = a.Kind == AttackKind.GunLine || a.Kind == AttackKind.BossGun;
                    int start = Math.Max(0, frame.Tick - Math.Max(0, a.LockTicks - a.TicksToResolve));
                    Lock(a.Id, start, gun ? a.OwnerId : 0, frame.Tick + a.TicksToResolve, ref warning);
                }
            }
            (seenLocks, liveLocks) = (liveLocks, seenLocks);
            if (warning >= 0)
            {
                lastWarning = warning;
                if (!muted)
                {
                    duckUntil = frame.Tick + 22;
                    play("enemy_warn", 1);
                }
            }
            if (muted) duckUntil = 0;
            Duck = frame.Tick < duckUntil;
        }

        // Enemy guns can publish a one-tick Fire pose without a Shot event. Never
        // infer a shot from elapsed time alone: the owner could have been killed.
        void CollectShots(Frame frame, IReadOnlyList<SimEvent> events)
        {
            shotTicks.Clear();
            for (int i = pendingShots.Count - 1; i >= 0; i--)
            {
                var (owner, tick, activation) = pendingShots[i];
                if (frame.Tick < tick)
                {
                    if (!seenLocks.Contains(activation)) pendingShots.RemoveAt(i);
                    continue;
                }
                pendingShots.RemoveAt(i);
                bool confirmed = false;
                for (int j = 0; j < frame.ActorCount; j++)
                {
                    var actor = frame.Actors[j];
                    if (actor.Id != owner) continue;
                    int since = frame.Tick - actor.PoseAgeTicks;
                    confirmed = (actor.Pose == ActorPose.Fire && since == tick) ||
                        (actor.Pose == ActorPose.Recover && since == tick + 1);
                    break;
                }
                if (!confirmed && visit >= 0) WorldShot(frame, owner, tick, activation, ref confirmed);
                for (int j = 0; j < events.Count; j++)
                {
                    var e = events[j];
                    if (e.Tick != tick) continue;
                    if (e.Kind == SimEventKind.Shot && e.A == owner)
                    {
                        confirmed = false;
                        break;
                    }
                    if ((e.Kind == SimEventKind.PerfectDodge && e.A == owner && e.B == activation) ||
                        (e.Kind == SimEventKind.Damage && e.B == owner && e.C == activation))
                        confirmed = true;
                }
                if (confirmed) shotTicks.Add(tick);
            }
            if (shotTicks.Count > 1) shotTicks.Sort();
        }

        public void Flush(Frame frame, IReadOnlyList<SimEvent> events, bool muted)
        {
            int instance = -1;
            Visit(frame, ref instance);
            if (room != frame.Room || visit != instance) EnterRoom(frame.Room, instance);
            muted |= frame.Paused;
            if (confirmStart && frame.Phase == RunPhase.Combat)
            {
                confirmStart = false;
                if (!muted) play("menu_confirm", .72f);
            }
            Warn(frame, muted);
            CollectShots(frame, events);
            // Let both gold feedback edges cut through concurrent shots or a chain.
            for (int i = 0; i < events.Count; i++)
            {
                var e = events[i];
                if (!muted && e.Seq > lastSeq && (e.Kind == SimEventKind.PerfectDodge || e.Kind == SimEventKind.CounterHit))
                {
                    Duck = true;
                    duckUntil = Math.Max(duckUntil, frame.Tick + 12);
                }
            }
            float normal = Duck ? .32f : 1;
            string enemyShot = extended ? "shot_enemy" : "shot";
            bool roll = false;
            for (int i = 0; i < frame.ActorCount; i++)
            {
                var actor = frame.Actors[i];
                if (actor.Kind != ActorKind.Player) continue;
                player = actor.Id;
                roll = actor.Pose == ActorPose.Roll;
                break;
            }
            Slide(frame, ref roll);
            if (extended && roll && !rolling && !muted) play("afterimage_whoosh", normal * .8f);
            rolling = roll;
            int shot = 0;
            // Keep the entire batch in Seq order, even when its final tick ends the run.
            for (int i = 0; i < events.Count; i++)
            {
                var e = events[i];
                if (e.Seq <= lastSeq) continue;
                while (shot < shotTicks.Count && shotTicks[shot] <= e.Tick)
                {
                    if (!muted) play(enemyShot, normal * .7f);
                    shot++;
                }
                lastSeq = e.Seq;
                string key;
                float gain = normal;
                switch (e.Kind)
                {
                    case SimEventKind.Shot:
                        key = "shot";
                        if (player != 0 && e.A != player) { key = enemyShot; gain *= .7f; }
                        break;
                    case SimEventKind.PerfectDodge:
                        key = extended && !wave2 && visit < 0 ? "talent_pick" : "reload_solved";
                        gain = 1;
                        break;
                    case SimEventKind.CounterHit: key = "prop_break"; gain = Duck ? .75f : 1; break;
                    case SimEventKind.Damage:
                        if (player == 0 || e.A != player) continue;
                        key = "actor_hit";
                        break;
                    case SimEventKind.ReloadDone: key = "reload_solved"; break;
                    case SimEventKind.PropLit:
                    case SimEventKind.PropBurst:
                        // Lit and Burst share an activation. Distinct chain links can
                        // resolve on the same tick, so never debounce these by time.
                        if (Repeated(e)) continue;
                        if (e.Kind == SimEventKind.PropLit) { key = "gate_winch_start"; gain *= .5f; }
                        else key = "prop_break";
                        break;
                    case Round2Events.ObjectiveDone:
                    case SimEventKind.RoomCleared:
                        Siege = false;
                        if (gatePlayed) continue;
                        gatePlayed = true;
                        if (wave2 || visit >= 0) lastClear = e.Tick;
                        key = "gate_winch_start";
                        break;
                    case SimEventKind.ProfileAward:
                    case SimEventKind.RunWon:
                        if (e.Kind == SimEventKind.RunWon) Siege = false;
                        if (lastClear == e.Tick) continue;
                        lastClear = e.Tick;
                        key = "segment_clear";
                        break;
                    case SimEventKind.BossPhase:
                        if (phaseChanged) continue;
                        phaseChanged = true;
                        bossStarted = Siege = true;
                        key = "gate_slam";
                        break;
                    case SimEventKind.RunLost: Siege = false; key = "campaign_failed"; break;
                    case SimEventKind.RewardTaken:
                        if (!extended) continue;
                        key = wave2 || visit >= 0 ? "talent_pick" : "menu_confirm";
                        break;
                    case SimEventKind.DraftOffered:
                        if (!wave2 && (visit < 0 || !extended)) continue;
                        key = "menu_confirm";
                        gain *= .72f;
                        break;
                    case Round2Events.MeleeSlash:
                    case Round2Events.LockedDoorTouched:
                    case Round2Events.DoubleJumped:
                    case Round2Events.TargetLockChanged:
                    case Round2Events.Landed:
                    case Round2Events.MechanismChanged:
                    case Round2Events.ObjectiveAdvanced:
                    case Round2Events.DefenseSpent:
                    case Round2Events.PrecisionHit:
                        key = null;
                        WorldCue(frame, e, ref key, ref gain);
                        if (key == null) continue;
                        break;
                    case Round2Events.StatusChanged:
                    case Round2Events.TutorialStepChanged:
                    case SimEventKind.ShotHit:
                    case SimEventKind.EnemyDied:
                    case SimEventKind.ExitReady:
                    case SimEventKind.HealApplied:
                        continue; // Visual feedback only.
                    default: throw new ArgumentOutOfRangeException(nameof(e.Kind), e.Kind, "Unmapped event");
                }
                if (muted) continue;
                play(key, gain);
                if (e.Kind == Round2Events.MeleeSlash && e.Value > 0)
                    play("actor_hit", normal * .72f);
            }
            for (; shot < shotTicks.Count; shot++)
                if (!muted) play(enemyShot, normal * .7f);

            // The phase change is a separate accent, never a request to restart music.
            if (!bossStarted && frame.Phase == RunPhase.Combat && frame.BossHp > 0)
            {
                bossStarted = Siege = true;
                if (!muted) play("gate_slam", normal);
            }
            if (frame.Phase != RunPhase.Combat) Siege = false;
        }
    }
}
