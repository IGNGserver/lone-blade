using System;
using System.Linq;
using Westward.Content;
using Westward.Contracts;
using Westward.Sim;
using H = Westward.Contracts.HudSlots;

namespace Westward
{
    // The single display clock for both Unity and the headless browser driver.
    public sealed class SliceSession
    {
        readonly CompiledRules rules;
        readonly ProfileSession profile;
        ProfileData saved;
        CampaignRun campaign;
        int tier, run, cursor;
        bool loadout;
        public CampaignMode Mode { get; }
        public bool Loadout => loadout;
        public ProfileData.Options Settings => saved.settings;
        readonly InputLatch latch;
        readonly Round2Hud round2Hud;
        readonly WatchMetaV3 meta;
        int nextSeed;
        double ticks;
        public CombatSim Sim { get; private set; }
        public HudModel Hud { get; private set; }
        public bool Picking => (loadout && menu == null) || (Sim?.Frame.Phase == RunPhase.Draft && !Sim.Frame.Paused);
        public bool Overlay => Sim == null || Sim.Frame.Paused ||
            (Sim.Frame.Phase != RunPhase.Combat && Sim.Frame.Phase != RunPhase.ExitReady);

        readonly SaveSession saves;
        readonly Round3Menu menu;
        readonly WatchMetaV4 v4;
        Action<int[]> writeSlots;
        WirePhase page;
        int pendingClick = -1;
        bool InMenu => page == WirePhase.Title || page >= WirePhase.Loadout || Sim.Frame.Paused;
        // Web SendMessage carries one int. Phase occupies the upper bits,
        // bit 4 distinguishes pause, and the low four bits select a button.
        public int MenuPageCode => Hud.Slots[H.Phase] * 32 + (Hud.Slots[H.Flags] & 1) * 16;

        public void MenuClick(int command)
        {
            if (menu == null || !InMenu || pendingClick >= 0) return;
            int index = command - MenuPageCode;
            if (index >= 0 && index < Round3Menu.Count(page, (MenuPageCode & 16) != 0))
                pendingClick = index;
        }

        void Open(WirePhase next, int initial = 0)
        {
            ticks = 0;
            pendingClick = -1;
            page = next;
            loadout = page == WirePhase.Loadout;
            bool paused = Sim?.Frame.Paused == true && page < WirePhase.Loadout;
            menu.Open(page, paused, initial);
            v4.settingsReturnPhase = Sim?.Frame.Paused == true ? (int)Sim.Frame.Phase : 0;
            if (Overlay) latch.EnterOverlay();
            else latch.LeaveOverlay();
            UpdateMeta(false);
        }

        void SaveCheckpoint(int slot)
        {
            var checkpoint = Sim.ExportSave();
            checkpoint.awardMask |= saved.awardMask & 7;
            long now = DateTimeOffset.UtcNow.ToUnixTimeSeconds();
            if (slot == 0) saves.SaveAuto(checkpoint, now);
            else saves.SaveManual(slot, checkpoint, now);
        }

        bool StartRound3(int slotId = -1)
        {
            RunSaveSlot slot = null;
            if (slotId >= 0 && !saves.TryLoadSlot(slotId, out slot)) return false;
            int difficulty = slot?.tier ?? tier;
            if (!profile.Available(difficulty)) return false;
            CampaignRun candidate;
            try
            {
                candidate = new CampaignRun(rules, slot?.seed ?? nextSeed, difficulty, saved, slot);
            }
            catch (ArgumentException) when (slot != null) { return false; }
            catch (InvalidOperationException) when (slot != null) { return false; }

            int id = profile.BeginCheckpoint(difficulty, slot?.awardMask ?? 0);
            if (id == 0) return false;
            tier = difficulty;
            run = id;
            if (slot == null) nextSeed = nextSeed == int.MaxValue ? 1 : nextSeed + 1;
            campaign = candidate;
            Sim = campaign.Sim;
            writeSlots = Sim.WriteHudV4;
            if (Settings.hideTutorial) Sim.SetTutorialEnabled(false);
            cursor = 0;
            saved = profile.Read();
            SaveCheckpoint(0);
            Open((WirePhase)Sim.Frame.Phase);
            return true;
        }

        bool MenuV4(TickInput input)
        {
            var action = menu.Step(input, v4, pendingClick);
            pendingClick = -1;
            var s = saved.settings;
            switch (action)
            {
                case MenuAction.None: return false;
                case MenuAction.NewGame: return StartRound3();
                case MenuAction.Continue: Open(WirePhase.SaveLoad, saves.ContinueSlotId() * 3); break;
                case MenuAction.Loadout: Open(WirePhase.Loadout); break;
                case MenuAction.Settings: Open(WirePhase.Settings); break;
                case MenuAction.SavePage: Open(WirePhase.SaveLoad, 4); break;
                case MenuAction.LoadPage: Open(WirePhase.SaveLoad, v4.hasSave ? saves.ContinueSlotId() * 3 : 12); break;
                case MenuAction.Load: return StartRound3(menu.Slot);
                case MenuAction.Save:
                    SaveCheckpoint(menu.Slot);
                    Open((WirePhase)Sim.Frame.Phase);
                    break;
                case MenuAction.Delete:
                    saves.DeleteSlot(menu.Slot);
                    Open(WirePhase.SaveLoad, 12);
                    break;
                case MenuAction.Back:
                    Open(Sim == null ? WirePhase.Title : (WirePhase)Sim.Frame.Phase);
                    break;
                case MenuAction.Resume: Step(new TickInput { PausePressed = true }); break;
                case MenuAction.Title: OpenTitle(); break;
                case MenuAction.Gear:
                    int gear = Round3Menu.GearIds[menu.Index];
                    profile.Purchase(gear);
                    if (gear == 2 || gear == 3) profile.SelectWeapon(saved.weapon == gear ? 1 : gear);
                    UpdateMeta(false);
                    break;
                case MenuAction.Tier: tier = (tier + 1) % Math.Min(3, saved.clearedTier + 2); break;
                case MenuAction.Tutorial:
                    profile.ToggleTutorial();
                    Sim?.SetTutorialEnabled(!profile.Read().settings.hideTutorial);
                    UpdateMeta(false);
                    break;
                case MenuAction.Mute:
                case MenuAction.ReduceFlash:
                case MenuAction.NoShake:
                case MenuAction.Language:
                    profile.Settings(s.mute ^ (action == MenuAction.Mute),
                        s.reducedFlash ^ (action == MenuAction.ReduceFlash),
                        s.noShake ^ (action == MenuAction.NoShake),
                        action == MenuAction.Language ? (s.lang == "en" ? "zh" : "en") : s.lang);
                    UpdateMeta(false);
                    break;
            }
            return false;
        }

        void OpenTitle(WirePhase next = WirePhase.Title)
        {
            campaign = null;
            Sim = null;
            writeSlots = null;
            Open(next);
        }

        void RefreshV4()
        {
            v4.rev++;
            v4.run = saved.run;
            v4.weapon = saved.weapon;
            v4.bestRoom = saved.bestRoom;
            v4.clearedTier = saved.clearedTier;
            v4.best = saved.best;
            v4.unlocked = saved.unlocked;
            v4.ranks = Enumerable.Range(1, 4).Select(i => campaign?.Rewards.Rank(i) ?? 0).ToArray();
            v4.relics = Enumerable.Range(5, 6).Where(i => campaign?.Rewards.RelicBonus(i) > 0).ToArray();
            v4.settings = new WatchMetaV3.Options {
                mute = Settings.mute, reducedFlash = Settings.reducedFlash, noShake = Settings.noShake
            };
            v4.lang = Settings.lang;
            v4.hasSave = saves.HasContinue();
            v4.saveSlots = saves.ToMetaSlots();
            v4.tutorialEnabled = !Settings.hideTutorial;
            if (Sim != null) Sim.WriteMetaV4(v4);
            else
            {
                v4.tutorialStep = v4.lockedTargetId = 0;
                v4.manualLock = false;
                v4.buffs = v4.debuffs = Array.Empty<StatusMeta>();
            }
        }

        public SliceSession(int seed, CompiledRules rules = null, ProfileSession profile = null, SaveSession saves = null)
        {
            this.rules = rules ?? SliceRules.DefaultCampaign();
            Mode = GameEntry.Select(false, this.rules.Revision);
            int expected = Mode == CampaignMode.TwoRoomFixture ? 2 : 12;
            if (this.rules.Rooms?.Rooms?.Length != expected)
                throw new ArgumentException($"Revision {this.rules.Revision} requires {expected} rooms", nameof(rules));
            latch = new InputLatch(GameEntry.Bridge(Mode));
            if (Mode == CampaignMode.Round2 || Mode == CampaignMode.Round3)
            {
                if (this.rules.Round2?.Rooms?.Length != expected)
                    throw new ArgumentException("Missing Round 2 layouts", nameof(rules));
                round2Hud = new Round2Hud(GameEntry.Bridge(Mode));
                if (Mode == CampaignMode.Round3)
                {
                    if (this.rules.Round3?.Weapons?.Length != 3)
                        throw new ArgumentException("Missing Round 3 weapons", nameof(rules));
                    this.saves = saves ?? new SaveSession();
                    menu = new Round3Menu();
                    menu.Open(WirePhase.Title, false);
                    v4 = new WatchMetaV4();
                }
                else meta = new WatchMetaV3();
            }
            else Hud = new HudModel();
            this.profile = profile ?? new ProfileSession(new ProfileData());
            UpdateMeta(false);
            nextSeed = seed;
            if (v4 != null)
                nextSeed = (int)((Math.Max(1, seed) - 1L + saved.run) % int.MaxValue) + 1;
            BuildHud();
        }

        // Returns true once per new run so event consumers reset before the first flush.
        public bool Display(in InputFrame raw, bool focusLost, double seconds)
        {
            int room = Sim?.Frame.Room ?? 0;
            latch.Push(raw, focusLost);
            bool started = false;
            if (Overlay || focusLost || raw.Interrupt || raw.Pause)
            {
                ticks = 0;
                latch.CanExit = false;
                if (latch.TryTick(Sim?.Frame.Tick ?? 0, true, out var edge))
                {
                    if (v4 != null && InMenu) started = MenuV4(edge);
                    else if (Sim == null || Sim.Frame.Phase == RunPhase.Won || Sim.Frame.Phase == RunPhase.Lost)
                    {
                        started = Menu(edge);
                    }
                    else if (edge.Interrupt || edge.PausePressed || edge.UsePressed ||
                        edge.Pick != 0 || edge.NavEdge != 0)
                    {
                        if (Sim.Frame.Paused && edge.UsePressed) edge.PausePressed = true;
                        Step(edge);
                    }
                }
            }
            else
            {
                ticks = Math.Min(SimTime.MaxCatchUpTicks, ticks + seconds * SimTime.Hz);
                while (ticks >= 1)
                {
                    latch.CanExit = Sim.Frame.Exit.CanUse;
                    if (!latch.TryTick(Sim.Frame.Tick + 1, false, out var input)) break;
                    ticks--;
                    Step(input);
                }
            }

            if (Sim != null && !loadout)
            {
                bool refresh = false, result = false, statusChanged = false;
                foreach (var e in Sim.Events)
                {
                    if (e.Kind == SimEventKind.ProfileAward) refresh |= profile.Award(run, e);
                    if (e.Kind == Round2Events.TargetLockChanged || e.Kind == Round2Events.StatusChanged ||
                        e.Kind == Round2Events.TutorialStepChanged) statusChanged = true;
                    if (e.Kind == SimEventKind.RewardTaken) refresh = true;
                    if (e.Kind == SimEventKind.RunWon || e.Kind == SimEventKind.RunLost) result = true;
                }
                // The escape payout follows RunWon in the same flush.
                if (result)
                {
                    if (Sim.Frame.Phase == RunPhase.Won) profile.Result(run, Sim.Frame.Tick);
                    else profile.Lose(run, Sim.Frame.Room);
                    cursor = 0;
                }
                if (v4 != null)
                {
                    if (refresh || result) saves.RecordAwards(Sim.Seed, profile.Read().awardMask & 7);
                    if (result) saves.ClearAutoSave();
                    else if (!started && room != Sim.Frame.Room)
                    {
                        saved = profile.Read();
                        SaveCheckpoint(0);
                        refresh = true;
                    }
                    if (!refresh && !result && (statusChanged ||
                        Sim.ActiveBuffs != Hud.Slots[HudSlotsV4.ActiveBuffs] ||
                        Sim.ActiveDebuffs != Hud.Slots[HudSlotsV4.ActiveDebuffs]))
                    {
                        Sim.WriteMetaV4(v4);
                        v4.rev++;
                    }
                }
                if (refresh || result) UpdateMeta(result);
            }
            BuildHud();
            return started;
        }

        public void SetOptions(bool mute, bool reducedFlash, bool noShake)
        {
            if (profile.Settings(mute, reducedFlash, noShake))
                UpdateMeta(!loadout && (Sim?.Frame.Phase == RunPhase.Won || Sim?.Frame.Phase == RunPhase.Lost));
        }

        bool Menu(in TickInput input)
        {
            if (v4 != null)
            {
                if (input.Interrupt) return false;
                if (input.NavEdge != 0) cursor = 1 - cursor;
                if (input.PausePressed) OpenTitle();
                else if (input.UsePressed || input.Pick != 0)
                {
                    if (input.Pick == 1 || (input.Pick == 0 && cursor == 0)) return StartRound3();
                    OpenTitle(WirePhase.Loadout);
                }
                return false;
            }
            if (input.Interrupt || (input.PausePressed && !loadout)) return false;
            if (loadout)
            {
                if (input.PausePressed)
                {
                    int count = Math.Min(3, saved.clearedTier + 2);
                    tier = (tier + 1) % count;
                    return false;
                }
                if (input.NavEdge != 0) cursor = (cursor + 5 + input.NavEdge) % 4 - 1;
                if (input.Pick == 0 && !input.UsePressed) return false;
                if (input.Pick != 0) cursor = input.Pick - 1;
                if (cursor >= 0)
                {
                    int id = cursor == 0 ? 9 : cursor == 1 ? 10 : 2;
                    profile.Purchase(id);
                    if (id == 2) profile.SelectWeapon(saved.weapon == 2 ? 1 : 2);
                    cursor = -1;
                    UpdateMeta(false);
                    return false;
                }
            }
            else
            {
                if (input.NavEdge != 0) cursor = 1 - cursor;
                if (!input.UsePressed && input.Pick == 0) return false;
                if (input.Pick == 2 || (input.Pick == 0 && cursor == 1))
                {
                    loadout = true;
                    cursor = -1;
                    latch.EnterOverlay();
                    UpdateMeta(false);
                    return false;
                }
            }
            run = profile.BeginRun(tier);
            if (run == 0) return false;
            loadout = false;
            cursor = 0;
            if (Mode == CampaignMode.TwoRoomFixture) Sim = SliceRules.Start(rules, nextSeed++);
            else
            {
                campaign = new CampaignRun(rules, nextSeed++, tier, saved);
                Sim = campaign.Sim;
            }
            latch.LeaveOverlay();
            UpdateMeta(false);
            return true;
        }

        void Step(in TickInput input)
        {
            bool overlay = Overlay, paused = Sim.Frame.Paused;
            Sim.Step(input);
            if (v4 != null)
            {
                if (Overlay != overlay || paused != Sim.Frame.Paused) Open((WirePhase)Sim.Frame.Phase);
                else page = (WirePhase)Sim.Frame.Phase;
                return;
            }
            if (Overlay != overlay || paused != Sim.Frame.Paused)
            {
                ticks = 0;
                if (Overlay) latch.EnterOverlay();
                else latch.LeaveOverlay();
            }
            if (Mode != CampaignMode.Round2) latch.SetRollRemaining(Sim.RollTicks);
        }

        void UpdateMeta(bool result)
        {
            saved = profile.Read();
            if (v4 != null) { RefreshV4(); return; }
            var rewards = loadout ? null : campaign?.Rewards;
            var settings = saved.settings;
            if (Mode == CampaignMode.Round2)
            {
                meta.rev++;
                meta.run = saved.run;
                meta.weapon = saved.weapon;
                meta.bestRoom = saved.bestRoom;
                meta.clearedTier = saved.clearedTier;
                meta.best = saved.best;
                meta.unlocked = saved.unlocked;
                meta.ranks = Enumerable.Range(1, 4).Select(i => rewards?.Rank(i) ?? 0).ToArray();
                meta.relics = Enumerable.Range(5, 6).Where(i => rewards?.RelicBonus(i) > 0).ToArray();
                meta.settings = new WatchMetaV3.Options {
                    mute = settings.mute, reducedFlash = settings.reducedFlash, noShake = settings.noShake
                };
                return;
            }

            int rev = ++Hud.MetaRevision;
            string Flag(bool value) => value ? "true" : "false";
            string ranks = string.Join(",", Enumerable.Range(1, 4).Select(i => rewards?.Rank(i) ?? 0));
            string relics = string.Join(",", Enumerable.Range(5, 6).Where(i => rewards?.RelicBonus(i) > 0));
            string report = result
                ? $",\"cause\":{(int?)Sim.Cause ?? -1},\"result\":{{\"counters\":{Sim.Counters},\"kills\":{Sim.Frame.Kills}," +
                  $"\"seals\":{Sim.Seals},\"timeTicks\":{Sim.Frame.Tick}}}"
                : "";
            // Numeric and boolean fields only. No serializer or Unity dependency on the hot path.
            Hud.MetaJson = $"{{\"rev\":{rev},\"ranks\":[{ranks}],\"relics\":[{relics}],\"weapon\":{saved.weapon}," +
                $"\"bestRoom\":{saved.bestRoom},\"best\":[{string.Join(",", saved.best)}]," +
                $"\"unlocked\":[{string.Join(",", saved.unlocked)}],\"clearedTier\":{saved.clearedTier}," +
                $"\"settings\":{{\"mute\":{Flag(settings.mute)},\"reducedFlash\":{Flag(settings.reducedFlash)}," +
                $"\"noShake\":{Flag(settings.noShake)}}}{report}}}";
        }

        void BuildHud()
        {
            if (v4 != null)
            {
                if (page == WirePhase.Title && v4.titleCursor != menu.Index)
                {
                    v4.titleCursor = menu.Index;
                    v4.rev++;
                }
                Hud = Sim == null || page >= WirePhase.Loadout
                    ? round2Hud.MenuV4(v4, page, tier, saved.seals, menu.Selection, rules.Start.MaxHp)
                    : round2Hud.BuildV4(Sim, v4, saved.seals, Sim.MagazineCapacity, writeSlots,
                        Sim.Frame.Paused ? menu.Selection : cursor);
                return;
            }
            if (Mode == CampaignMode.Round2)
            {
                Hud = Sim == null || loadout
                    ? round2Hud.Menu(meta, loadout, tier, saved.seals, cursor, rules.Start.MaxHp)
                    : round2Hud.Build(Sim, meta, saved.seals, cursor);
                return;
            }

            Hud.Clear();
            var slots = Hud.Slots;
            slots[H.Capacity] = CombatSim.Capacity;
            slots[H.Seals] = saved.seals;
            slots[H.Tier] = tier;
            if (Sim == null || loadout)
            {
                if (loadout) slots[H.Phase] = (int)WirePhase.Loadout;
                if (Mode == CampaignMode.Campaign) slots[H.Selection] = cursor;
                slots[H.Room] = 1;
                slots[H.Hp] = slots[H.MaxHp] = rules.Start.MaxHp;
                slots[H.Ammo] = CombatSim.Capacity;
                return;
            }
            var frame = Sim.Frame;
            var flags = frame.Paused ? HudFlags.Paused : HudFlags.None;
            if (frame.Exit.CanUse) flags |= HudFlags.NearExit;
            if (Sim.ReloadTicks > 0) flags |= HudFlags.Reloading;
            for (int i = 0; i < frame.AttackCount; i++)
                if (frame.Attacks[i].Stage == 0 && (frame.Attacks[i].Flags & 4) != 0)
                    flags |= HudFlags.HazardLock;
            slots[H.Phase] = (int)frame.Phase;
            slots[H.Flags] = (int)flags;
            slots[H.Hp] = (int)frame.Actors[0].Hp;
            slots[H.MaxHp] = (int)frame.Actors[0].MaxHp;
            slots[H.Ammo] = Sim.Ammo;
            slots[H.Room] = frame.Room;
            slots[H.Enemies] = frame.RemainingEnemies;
            slots[H.Kills] = frame.Kills;
            // Both presenters say "ready" at zero. Only the latch needs travel ticks.
            slots[H.RollTicks] = Sim.CooldownTicks;
            slots[H.CounterTicks] = Sim.CounterTicks;
            slots[H.BossHp] = frame.BossHp;
            slots[H.BossMax] = frame.BossMaxHp;
            slots[H.Selection] = campaign != null && (frame.Phase == RunPhase.Won || frame.Phase == RunPhase.Lost)
                ? cursor : Sim.Selection;
            for (int i = 0; i < 3; i++) slots[H.CardA + i] = Sim.Cards[i];
        }
    }
}
