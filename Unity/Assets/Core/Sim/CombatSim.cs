using System;
using System.Collections.Generic;
using Westward.Contracts;

namespace Westward.Sim
{
    // One instance per run. Frame storage is borrowed until the next step.
    // Events accumulate across steps until the display consumer acknowledges them.
    public sealed partial class CombatSim
    {
        readonly CompiledRules rules;
        readonly List<Actor> enemies = new List<Actor>(4);
        readonly List<Attack> attacks = new List<Attack>(8);
        readonly List<AttackView> impacts = new List<AttackView>(4);
        readonly List<Prop> props = new List<Prop>();
        readonly List<SimEvent> events = new List<SimEvent>(32);
        readonly Actor player;
        int sequence, nextAttack, nextActor = 1;
        int tick, roomStart, kills;
        RunPhase phase;
        bool paused;
        double accumulated;
        public const int Capacity = 5;
        public int Seed { get; }
        public int Tier { get; }
        public int Counters { get; private set; }
        public int Seals { get; private set; }
        public int RoomTicks => tick - roomStart;
        public AttackKind? Cause { get; private set; }
        public int Revision => rules.Revision;
        public Frame Frame { get; } = new Frame {
            Actors = new ActorView[5], Attacks = new AttackView[8], Props = new PropView[8]
        };
        public IReadOnlyList<SimEvent> Events => events;
        public void ClearEvents() => events.Clear();

        public CombatSim(CompiledRules rules, int seed, Func<RoomDef, Placement[]> layout = null,
            int tier = 0, Func<RoomDef, int[]> draft = null, ICampaign campaign = null,
            Round2Setup round2 = null)
        {
            this.rules = rules ?? throw new ArgumentNullException(nameof(rules));
            if ((rules.Round2 != null) != (round2 != null) ||
                round2 != null && (layout != null || draft != null || campaign != null))
                throw new ArgumentException("Revision 3 requires only Round2Setup", nameof(round2));
            this.round2 = round2;
            Seed = seed;
            this.layout = layout;
            this.draft = draft;
            this.campaign = campaign;
            if (tier < 0 || tier > 2) throw new ArgumentOutOfRangeException(nameof(tier));
            Tier = tier;
            player = new Actor { Id = 1, Hp = rules.Start.MaxHp, MaxHp = rules.Start.MaxHp };
            EnterRoom(0);
            Publish();
        }

        void Emit(SimEventKind kind, int a = 0, int b = 0, int c = 0, int value = 0, byte flags = 0,
            EntityKind subject = EntityKind.None, EntityKind target = EntityKind.None)
        {
            events.Add(new SimEvent { Seq = ++sequence, Tick = tick, Kind = kind,
                A = a, B = b, C = c, Value = value, Flags = flags, RoomInstance = visit,
                SubjectKind = subject, TargetKind = target });
        }

        // Optional host driver. Supply seconds, never a timestamp. Deliver immediate
        // interrupt/pause and menu edges via Step even on a zero-tick display frame.
        public int Advance(double seconds, Func<int, TickInput> input)
        {
            if (paused || !Running) return 0;
            if (!(seconds >= 0)) throw new ArgumentOutOfRangeException(nameof(seconds));
            accumulated = Math.Min(SimTime.MaxCatchUpTicks, accumulated + seconds * SimTime.Hz);
            int before = tick;
            while (accumulated >= 1 && !paused && Running)
            {
                accumulated -= 1;
                Step(input(tick + 1));
            }
            return tick - before;
        }

        bool Running => phase == RunPhase.Combat || phase == RunPhase.ExitReady;

        public Frame Step(in TickInput input)
        {
            // A retry belongs to a fresh run owned by the host. Never advance or
            // replay the old result, even on focus loss during the result screen.
            if (phase == RunPhase.Won || phase == RunPhase.Lost) return Frame;
            if (input.Interrupt || input.PausePressed)
            {
                paused = input.Interrupt || !paused;
                accumulated = 0;
                reloadArmed = bufferedFire = false;
                if (round2 != null) InterruptActions();
            }
            else if (!paused)
            {
                if (phase == RunPhase.Draft) Choose(input);
                else if (Running) Play(input);
            }
            Publish();
            return Frame;
        }

        void Play(in TickInput input)
        {
            tick++;
            if (round2 != null) { PlayWorld(input); return; }
            impacts.Clear();
            if (phase == RunPhase.ExitReady && NearExit && input.UsePressed)
            {
                ExitRoom();
                return;
            }
            BeginPlayerTick(input);
            if (phase == RunPhase.ExitReady) return;

            UpdateWaves();
            ScheduleFall();
            UpdateEnemies();
            Shoot(input);
            ResolveAttacks();
            FinishWave();
            enemies.RemoveAll(e => e.Hp <= 0);
            if (player.Hp <= 0)
            {
                phase = RunPhase.Lost;
                player.SetPose(ActorPose.Down, tick);
                accumulated = 0;
                CancelDanger();
                Emit(SimEventKind.RunLost, room.Id, value: tick, flags: 6);
            }
            else if (Remaining == 0) ClearRoom();
            else
            {
                CollectSupplies();
                CheckBossPhase();
                if (enemies.Count == 0 && pending.Count == 0 && waveAt == 0 && queued == packetEnd &&
                    displaced.Count == 0 && !awaitFirstFall) waveAt = tick + 48;
            }
        }

        void Publish()
        {
            var f = Frame;
            f.Tick = tick;
            f.Phase = phase;
            f.Paused = paused;
            f.Room = room.Id;
            f.Kills = kills;
            f.RemainingEnemies = round2 == null ? Remaining : enemies.Count;
            f.ActorCount = 1;
            f.Actors[0] = player.View(tick, (Protected ? 1 : 0) | (CounterTicks > 0 ? 2 : 0));
            f.BossHp = boss?.Hp ?? 0;
            f.BossMaxHp = boss?.MaxHp ?? 0;
            foreach (var e in enemies)
                f.Actors[f.ActorCount++] = e.View(tick, ShieldUp(e) ? 4 : e == boss && enraged ? 8 : 0);
            if (round2 != null) { PublishWorld(f); return; }
            int needed = attacks.Count + impacts.Count;
            if (needed > f.Attacks.Length) Array.Resize(ref f.Attacks, needed * 2);
            f.AttackCount = 0;
            foreach (var a in attacks) f.Attacks[f.AttackCount++] = a.View(tick);
            foreach (var impact in impacts) f.Attacks[f.AttackCount++] = impact;
            if (props.Count > f.Props.Length) Array.Resize(ref f.Props, props.Count * 2);
            f.PropCount = 0;
            foreach (var p in props)
                if (p.Enabled) f.Props[f.PropCount++] = p.View(tick);
            f.Exit = new ExitView {
                Id = 21, X = GateX, Y = 306, CanUse = phase == RunPhase.ExitReady && NearExit,
                State = phase == RunPhase.ExitReady ? ExitState.Ready :
                    phase == RunPhase.Draft || phase == RunPhase.Won ? ExitState.Open : ExitState.Locked
            };
        }
    }
}
