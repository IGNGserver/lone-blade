using System;
using System.Collections.Generic;
using Westward.Contracts;
using Westward.Sim;
using H = Westward.Contracts.HudSlots;
using V = Westward.Contracts.HudSlotsV3;

namespace Westward
{
    // One instance per session. Build once after all steps and profile awards,
    // before ClearEvents. The returned model is borrowed until the next display.
    public sealed class Round2Hud
    {
        readonly HudModel model;
        readonly WatchMetaV3 common = new WatchMetaV3();
        WatchMetaV4 extra;

        public Round2Hud(int version = V.Version)
        {
            if (version != V.Version && version != HudSlotsV4.Version)
                throw new ArgumentOutOfRangeException(nameof(version));
            model = new HudModel(version);
        }

        // Use one presenter per session. The host calls WriteMetaV4 and advances
        // data.rev on metadata changes. The slot writer runs every display.
        WatchMetaV3 Adapt(WatchMetaV4 data)
        {
            if (model.Slots.Length != HudSlotsV4.Count || data == null)
                throw new ArgumentException("Expected a V4 session.");
            extra = data;
            common.rev = data.rev;
            common.run = data.run;
            common.weapon = data.weapon;
            common.bestRoom = data.bestRoom;
            common.clearedTier = data.clearedTier;
            common.ranks = data.ranks;
            common.relics = data.relics;
            common.best = data.best;
            common.unlocked = data.unlocked;
            common.settings = data.settings;
            return common;
        }

        public HudModel BuildV4(CombatSim sim, WatchMetaV4 data, int seals, int magazineCapacity, Action<int[]> writeSlots, int cursor = -1)
        {
            if (writeSlots == null) throw new ArgumentNullException(nameof(writeSlots));
            Build(sim, Adapt(data), seals, cursor);
            model.Slots[H.Capacity] = magazineCapacity;
            writeSlots(model.Slots);
            return model;
        }

        public HudModel MenuV4(WatchMetaV4 data, WirePhase phase, int tier, int seals, int cursor, int maxHp)
        {
            if (phase is not (WirePhase.Title or WirePhase.Loadout or WirePhase.Settings or WirePhase.SaveLoad))
                throw new ArgumentOutOfRangeException(nameof(phase));
            if (phase == WirePhase.Title && cursor < 0) cursor = data.titleCursor;
            return MenuCore(Adapt(data), phase, tier, seals, cursor, maxHp);
        }

        readonly HudSignals signals = new HudSignals();
        int lastRev = -1, lastRun = -1, lastRoom, lastPressure, lastPhase, lastTeach;
        int lastMirror, lastWard;
        WirePhase lastPage;

        // data.run changes on retry; data.rev changes on a profile, options or ledger edit.
        // The wire revision also covers low-frequency presentation changes.
        public HudModel Build(CombatSim sim, WatchMetaV3 data, int seals, int cursor = -1)
        {
            if (sim == null || sim.Revision != model.Slots[H.Ver] || sim.Frame.World == null)
                throw new ArgumentException("Expected a matching published frame.", nameof(sim));
            var f = sim.Frame;
            var w = f.World;
            var phase = (WirePhase)f.Phase;
            int[] s = Begin(data, phase, sim.Tier, seals, phase == WirePhase.Draft && !f.Paused ? sim.Selection : cursor);
            HudFlags flags = f.Paused ? HudFlags.Paused : HudFlags.None;
            if (f.Exit.CanUse) flags |= HudFlags.NearExit;
            if (sim.ReloadTicks > 0) flags |= HudFlags.Reloading;
            signals.Observe(f, sim.Events, data.run);
            if (signals.Teach != 0) flags |= HudFlags.HazardLock;
            s[H.Flags] = (int)flags;
            for (int i = 0; i < f.ActorCount; i++)
            {
                var a = f.Actors[i];
                if (a.Kind != ActorKind.Player) continue;
                s[H.Hp] = (int)a.Hp;
                s[H.MaxHp] = (int)a.MaxHp;
                break;
            }
            s[H.Ammo] = sim.Ammo;
            s[H.Room] = f.Room;
            s[H.Enemies] = f.RemainingEnemies;
            s[H.Kills] = f.Kills;
            s[V.SlideCooldown] = sim.CooldownTicks;
            s[H.CounterTicks] = sim.CounterTicks;
            s[H.BossHp] = f.BossHp;
            s[H.BossMax] = f.BossMaxHp;
            if (phase == WirePhase.Draft)
                for (int i = 0; i < 3; i++) s[H.CardA + i] = sim.Cards[i];
            s[V.Objective] = (int)w.Objective.Kind;
            s[V.Done] = w.Objective.Done;
            s[V.Required] = w.Objective.Required;
            s[V.RemainingTicks] = w.Objective.RemainingTicks;
            s[V.ObjectiveFlags] = (int)w.Objective.Flags;
            s[V.Interaction] = (int)w.Interaction.Kind;
            s[V.Defenses] = (int)w.Defenses;
            s[V.Combo] = w.Combo;
            s[V.ComboTicks] = w.ComboTicks;
            s[V.FeedbackSeq] = signals.Sequence;
            s[V.Feedback] = (int)signals.Feedback;
            UpdateMeta(data, phase, sim);
            return model;
        }

        public HudModel Menu(WatchMetaV3 data, bool loadout, int tier, int seals, int cursor, int maxHp)
        {
            return MenuCore(data, loadout ? WirePhase.Loadout : WirePhase.Title, tier, seals, cursor, maxHp);
        }

        HudModel MenuCore(WatchMetaV3 data, WirePhase phase, int tier, int seals, int cursor, int maxHp)
        {
            int[] s = Begin(data, phase, tier, seals, cursor);
            s[H.Hp] = s[H.MaxHp] = maxHp;
            s[H.Ammo] = CombatSim.Capacity;
            s[H.Room] = 1;
            UpdateMeta(data, phase, null);
            return model;
        }

        int[] Begin(WatchMetaV3 data, WirePhase phase, int tier, int seals, int cursor)
        {
            if (data == null || data.run < 0 || data.rev < 0)
                throw new ArgumentException("Expected session metadata.", nameof(data));
            if (model.Slots.Length == HudSlotsV4.Count && data != common)
                throw new ArgumentException("Use the V4 entry point.");
            model.Clear();
            int[] s = model.Slots;
            s[H.Phase] = (int)phase;
            s[H.Tier] = tier;
            s[H.Capacity] = CombatSim.Capacity;
            s[H.Seals] = seals;
            s[H.Selection] = cursor;
            s[V.Run] = data.run;
            return s;
        }

        static string ExtraFields(WatchMetaV4 data)
        {
            if (data == null) return "";
            string Flag(bool b) => b ? "true" : "false";
            string Status(StatusMeta s) => FormattableString.Invariant(
                $"{{\"kind\":{s.kind},\"stacks\":{s.stacks},\"remainingTicks\":{s.remainingTicks}}}");
            string List(StatusMeta[] values) => values == null ? "" : string.Join(",", Array.ConvertAll(values, Status));
            string Slot(SaveSlotMeta s) => FormattableString.Invariant(
                $"{{\"slotId\":{s.slotId},\"occupied\":{Flag(s.occupied)},\"room\":{s.room},\"tier\":{s.tier},\"weaponId\":{s.weaponId},\"hp\":{s.hp},\"maxHp\":{s.maxHp},\"phase\":{s.phase},\"elapsedTicks\":{s.elapsedTicks},\"savedAtUnix\":{s.savedAtUnix}}}");
            string slots = data.saveSlots == null ? "" : string.Join(",", Array.ConvertAll(data.saveSlots, Slot));
            return $"\"lang\":\"{(data.lang == "en" ? "en" : "zh")}\",\"hasSave\":{Flag(data.hasSave)}," +
                $"\"titleCursor\":{data.titleCursor},\"settingsReturnPhase\":{data.settingsReturnPhase}," +
                $"\"tutorialEnabled\":{Flag(data.tutorialEnabled)},\"tutorialStep\":{data.tutorialStep}," +
                $"\"lockedTargetId\":{data.lockedTargetId},\"manualLock\":{Flag(data.manualLock)}," +
                $"\"saveSlots\":[{slots}],\"buffs\":[{List(data.buffs)}],\"debuffs\":[{List(data.debuffs)}],";
        }

        // Only fixed keys, integers and booleans cross the bridge. Derive roomKey
        // from the frame, and keep negative JSON sentinels independent of locale.
        void UpdateMeta(WatchMetaV3 data, WirePhase phase, CombatSim sim)
        {
            int room = model.Slots[H.Room];
            int pressure = sim == null ? 0 : signals.Pressure;
            int boss = sim == null ? 0 : signals.BossPhase;
            int teach = sim == null ? 0 : signals.Teach;
            int mirror = sim == null ? 0 : signals.MirrorSaved;
            int ward = sim == null ? 0 : signals.WardSaved;
            if (lastRev == data.rev && lastRun == data.run && lastRoom == room && lastPage == phase &&
                lastPressure == pressure && lastPhase == boss && lastTeach == teach &&
                lastMirror == mirror && lastWard == ward) return;
            lastRev = data.rev;
            lastRun = data.run;
            lastRoom = room;
            lastPage = phase;
            lastPressure = pressure;
            lastPhase = boss;
            lastTeach = teach;
            lastMirror = mirror;
            lastWard = ward;
            int revision = ++model.MetaRevision;
            string Numbers(int[] values) => values == null ? "" : string.Join(",", values);
            string Flag(bool value) => value ? "true" : "false";
            string Signed(int value) => value.ToString(System.Globalization.CultureInfo.InvariantCulture);
            var settings = data.settings;
            bool end = phase == WirePhase.Lost || phase == WirePhase.Won;
            int cause = end ? (int?)sim.Cause ?? -1 : -1;
            string result = end
                ? $"{{\"counters\":{sim.Counters},\"kills\":{sim.Frame.Kills}," +
                  $"\"seals\":{sim.Seals},\"timeTicks\":{sim.Frame.Tick}}}"
                : "null";
            model.MetaJson = $"{{\"rev\":{revision},\"run\":{data.run},\"room\":{room},\"roomKey\":\"room.{room}\"," +
                $"\"weapon\":{data.weapon},\"bestRoom\":{data.bestRoom},\"clearedTier\":{Signed(data.clearedTier)}," +
                $"\"ranks\":[{Numbers(data.ranks)}],\"relics\":[{Numbers(data.relics)}]," +
                $"\"best\":[{Numbers(data.best)}],\"unlocked\":[{Numbers(data.unlocked)}]," +
                $"\"pressure\":{pressure},\"bossPhase\":{boss},\"teach\":{teach}," +
                $"\"mirrorSaved\":{mirror},\"wardSaved\":{ward},\"cause\":{Signed(cause)},\"result\":{result}," +
                ExtraFields(extra) +
                $"\"settings\":{{\"mute\":{Flag(settings?.mute == true)}," +
                $"\"reducedFlash\":{Flag(settings?.reducedFlash == true)},\"noShake\":{Flag(settings?.noShake == true)}}}}}";
        }
    }

    // Frame.World does not carry Director.Rest. Mirror only its *display* window
    // using the three published causes. Never change a timer, attack or spawn.
    internal sealed class HudSignals
    {
        public FeedbackFlags Feedback { get; private set; }
        public int Sequence { get; private set; }
        public int Pressure { get; private set; }
        public int BossPhase { get; private set; }
        public int Teach { get; private set; }
        public int MirrorSaved { get; private set; }
        public int WardSaved { get; private set; }
        int run = -1, visit = -1, seen, restEnd, phaseEnd, carrier;
        bool keyDropped;

        internal void Observe(Frame frame, IReadOnlyList<SimEvent> events, int nextRun)
        {
            var world = frame.World;
            bool first = nextRun != run;
            if (first)
            {
                run = nextRun;
                seen = Sequence = 0;
            }
            if (first || visit != world.RoomInstance)
            {
                visit = world.RoomInstance;
                restEnd = phaseEnd = BossPhase = carrier = MirrorSaved = WardSaved = 0;
                keyDropped = false;
            }

            Feedback = FeedbackFlags.None;
            int absorbed = 0, activation = -1, dropTick = -1;
            bool duel = world.Objective.Kind == ObjectiveKind.Boss;
            for (int i = 0; i < events.Count; i++)
            {
                var e = events[i];
                if (e.Seq <= seen) continue;
                seen = e.Seq;
                if (e.RoomInstance != visit) continue;
                FeedbackFlags flag;
                switch (e.Kind)
                {
                    case SimEventKind.BossPhase:
                        BossPhase = e.B;
                        phaseEnd = e.Tick + e.Value;
                        continue;
                    case Round2Events.DefenseSpent:
                        if (activation != e.C) absorbed = 0;
                        activation = e.C;
                        absorbed += e.Value;
                        if (e.B == (int)DefenseFlags.Mirror) MirrorSaved = e.Value;
                        if (e.B == (int)DefenseFlags.Ward) WardSaved = e.Value;
                        flag = FeedbackFlags.DefenseSpent;
                        break;
                    case SimEventKind.Damage:
                        // Wound emits each absorption directly before the damage
                        // event. The director tests the original, uncapped hit.
                        if (!duel && e.Value + (activation == e.C ? absorbed : 0) >= 15)
                            restEnd = Math.Max(restEnd, e.Tick + 75);
                        absorbed = 0;
                        flag = FeedbackFlags.Damage;
                        break;
                    case SimEventKind.Shot:
                        if ((e.Flags & 1) != 0) continue; // Gold shots do not consume a round.
                        flag = FeedbackFlags.AmmoSpent;
                        break;
                    case SimEventKind.EnemyDied:
                        // A carrier can both materialize and die between displays.
                        // Confirm the transition against KeyDropped below.
                        if (e.A == carrier || carrier == 0) dropTick = e.Tick;
                        flag = FeedbackFlags.Combo;
                        break;
                    case SimEventKind.CounterHit: flag = FeedbackFlags.Counter; break;
                    case Round2Events.ObjectiveDone: flag = FeedbackFlags.ObjectiveDone; break;
                    default: continue;
                }
                Sequence = e.Seq;
                if (!first && !frame.Paused) Feedback |= flag;
            }
            var objective = world.Objective;
            bool dropped = (objective.Flags & ObjectiveFlags.KeyDropped) != 0;
            if (!keyDropped && dropped && dropTick >= 0) restEnd = Math.Max(restEnd, dropTick + 90);
            keyDropped = dropped;
            carrier = objective.Kind == ObjectiveKind.Key && objective.Critical.Kind == EntityKind.Actor
                ? objective.Critical.Id : 0;

            for (int i = 0; i < frame.ActorCount; i++)
            {
                var actor = frame.Actors[i];
                if (actor.Kind == ActorKind.Boss)
                    BossPhase = (actor.Flags & 8) != 0 ? 2 : 1;
            }
            bool combat = frame.Phase == RunPhase.Combat;
            Pressure = !combat ? 0 : frame.Tick < phaseEnd ? 3 :
                frame.Tick < restEnd ? 1 : world.SpawnCount > 0 && !duel ? 2 : 0;
            Teach = combat ? Warning(frame) : 0;
        }

        // A single hint for the next published player-facing warning. The
        // battlefield still shows every marker, including active threats.
        static int Warning(Frame frame)
        {
            int soonest = int.MaxValue, hint = 0;
            var w = frame.World;
            for (int i = 0; i < w.ThreatCount; i++)
            {
                var t = w.Threats[i];
                if ((t.Targets & TargetMask.Player) == 0 || frame.Tick >= t.StartTick || t.StartTick >= soonest)
                    continue;
                int cue = t.Shape switch {
                    ShapeKind.Log => 3,
                    ShapeKind.GunLine => 2,
                    _ when t.Source.Kind == EntityKind.Mechanism => 1,
                    _ => 0
                };
                if (cue == 0) continue; // An axe swing is not a mechanism.
                soonest = t.StartTick;
                hint = cue;
            }
            return hint;
        }
    }
}
