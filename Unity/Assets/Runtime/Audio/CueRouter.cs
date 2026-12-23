using System;
using System.Collections.Generic;
using Westward.Contracts;

namespace Westward
{
    // One instance per listener. BeginRun is the only reset of the run-local sequence.
    public sealed class CueRouter
    {
        readonly Action<string, float> play;
        readonly bool extended;
        readonly HashSet<int> seenLocks = new HashSet<int>();
        readonly HashSet<(SimEventKind, int, int)> activations = new HashSet<(SimEventKind, int, int)>();
        readonly List<(int owner, int tick)> pendingShots = new List<(int, int)>();
        readonly List<int> shotTicks = new List<int>();
        int lastSeq, room, lastWarning, duckUntil, lastClear, player;
        bool bossStarted, phaseChanged, rolling;
        public bool Siege { get; private set; }
        public bool Duck { get; private set; }

        public CueRouter(Action<string, float> play, Func<string, bool> contains)
        {
            this.play = play;
            void Require(string key)
            {
                if (!contains(key)) throw new KeyNotFoundException("Missing cue: " + key);
            }
            foreach (string key in new[] { "enemy_warn", "shot", "actor_hit", "gate_slam", "gate_winch_start",
                "prop_break", "reload_solved", "segment_clear", "campaign_failed" }) Require(key);
            // M0 binds the four additions together after approval. A partial bank
            // must fail during initialization, before the first encounter.
            string[] extra = { "afterimage_whoosh", "shot_enemy", "talent_pick", "menu_confirm" };
            foreach (string key in extra) extended |= contains(key);
            if (extended)
                foreach (string key in extra) Require(key);
            BeginRun();
        }

        public void BeginRun()
        {
            lastSeq = player = 0;
            lastClear = -1;
            EnterRoom(0);
        }

        void EnterRoom(int id)
        {
            room = id;
            lastWarning = -100;
            duckUntil = 0;
            Siege = bossStarted = phaseChanged = Duck = rolling = false;
            seenLocks.Clear();
            activations.Clear();
            pendingShots.Clear();
        }

        // Contract v0 has no lock event. Use the actual lock tick for the cooldown,
        // even if the first visible frame lands several ticks into the windup.
        void Warn(Frame frame, bool muted)
        {
            int warning = -1;
            for (int i = 0; i < frame.AttackCount; i++)
            {
                var a = frame.Attacks[i];
                if (a.Stage != 0 || (a.Flags & 2) == 0 || !seenLocks.Add(a.Id)) continue;
                if (a.Kind == AttackKind.GunLine || a.Kind == AttackKind.BossGun)
                    pendingShots.Add((a.OwnerId, frame.Tick + a.TicksToResolve));
                int start = Math.Max(0, frame.Tick - Math.Max(0, a.LockTicks - a.TicksToResolve));
                if (start - lastWarning >= 12) warning = Math.Max(warning, start);
            }
            if (warning >= 0 && !muted)
            {
                lastWarning = warning;
                duckUntil = frame.Tick + 22;
                play("enemy_warn", 1);
            }
            Duck = frame.Tick < duckUntil;
        }

        // Older producers publish a one-tick Fire pose without a Shot event. Never
        // infer a shot from elapsed time alone: the owner could have been killed.
        void CollectShots(Frame frame, IReadOnlyList<SimEvent> events)
        {
            shotTicks.Clear();
            for (int i = pendingShots.Count - 1; i >= 0; i--)
            {
                var (owner, tick) = pendingShots[i];
                if (frame.Tick < tick) continue;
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
                if (!confirmed) continue;
                for (int j = 0; j < events.Count; j++)
                {
                    var e = events[j];
                    if (e.Kind == SimEventKind.Shot && e.A == owner && e.Tick == tick)
                    {
                        confirmed = false;
                        break;
                    }
                }
                if (confirmed) shotTicks.Add(tick);
            }
            if (shotTicks.Count > 1) shotTicks.Sort();
        }

        public void Flush(Frame frame, IReadOnlyList<SimEvent> events, bool muted)
        {
            if (room != frame.Room) EnterRoom(frame.Room);
            Warn(frame, muted);
            CollectShots(frame, events);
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
            if (extended && roll && !rolling && !muted) play("afterimage_whoosh", normal);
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
                    case SimEventKind.PerfectDodge: key = extended ? "talent_pick" : "reload_solved"; break;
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
                        if (e.C != 0 && !activations.Add((e.Kind, e.A, e.C))) continue;
                        if (e.Kind == SimEventKind.PropLit) { key = "gate_winch_start"; gain *= .5f; }
                        else key = "prop_break";
                        break;
                    case SimEventKind.RoomCleared: Siege = false; key = "gate_winch_start"; break;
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
                        key = "menu_confirm";
                        break;
                    case SimEventKind.ShotHit:
                    case SimEventKind.EnemyDied:
                    case SimEventKind.ExitReady:
                    case SimEventKind.DraftOffered:
                    case SimEventKind.HealApplied:
                        continue; // Visual feedback only.
                    default: throw new ArgumentOutOfRangeException(nameof(e.Kind), e.Kind, "Unmapped event");
                }
                if (!muted) play(key, gain);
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
