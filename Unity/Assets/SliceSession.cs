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
        public bool Loadout => loadout;
        public ProfileData.Options Settings => saved.settings;
        readonly InputLatch latch = new InputLatch();
        int nextSeed;
        double ticks;
        public CombatSim Sim { get; private set; }
        public HudModel Hud { get; } = new HudModel();
        public bool Picking => loadout || (Sim?.Frame.Phase == RunPhase.Draft && !Sim.Frame.Paused);
        public bool Overlay => Sim == null || Sim.Frame.Paused ||
            (Sim.Frame.Phase != RunPhase.Combat && Sim.Frame.Phase != RunPhase.ExitReady);

        public SliceSession(int seed, CompiledRules rules = null, ProfileSession profile = null)
        {
            this.rules = rules ?? new RulesCompiler().Compile(CampaignRules.Create());
            this.profile = profile ?? new ProfileSession(new ProfileData());
            UpdateMeta(false);
            nextSeed = seed;
            BuildHud();
        }

        // Returns true once per new run so event consumers reset before the first flush.
        public bool Display(in InputFrame raw, bool focusLost, double seconds)
        {
            latch.Push(raw, focusLost);
            bool started = false;
            if (Overlay || focusLost || raw.Interrupt || raw.Pause)
            {
                ticks = 0;
                latch.CanExit = false;
                if (latch.TryTick(Sim?.Frame.Tick ?? 0, true, out var edge))
                {
                    if (Sim == null || Sim.Frame.Phase == RunPhase.Won || Sim.Frame.Phase == RunPhase.Lost)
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
                bool refresh = false, result = false;
                foreach (var e in Sim.Events)
                {
                    if (e.Kind == SimEventKind.ProfileAward) refresh |= profile.Award(run, e);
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
            if (rules.Rooms.Rooms.Length == 2) Sim = SliceRules.Start(rules, nextSeed++);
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
            if (Overlay != overlay || paused != Sim.Frame.Paused)
            {
                ticks = 0;
                if (Overlay) latch.EnterOverlay();
                else latch.LeaveOverlay();
            }
            latch.SetRollRemaining(Sim.RollTicks);
        }

        void UpdateMeta(bool result)
        {
            int rev = ++Hud.MetaRevision;
            saved = profile.Read();
            var rewards = loadout ? null : campaign?.Rewards;
            var settings = saved.settings;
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
            Hud.Clear();
            var slots = Hud.Slots;
            slots[H.Capacity] = CombatSim.Capacity;
            slots[H.Seals] = saved.seals;
            slots[H.Tier] = tier;
            if (Sim == null || loadout)
            {
                if (loadout) slots[H.Phase] = (int)WirePhase.Loadout;
                if (rules.Rooms.Rooms.Length == 12) slots[H.Selection] = cursor;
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
