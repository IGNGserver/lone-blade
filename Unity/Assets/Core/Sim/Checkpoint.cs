using System;
using System.Collections.Generic;
using Westward.Contracts;

namespace Westward.Sim
{
    public sealed partial class CombatSim
    {
        readonly int[] ranks = new int[4];
        int awardMask;

        void SyncRelics()
        {
            var rewards = round2.Rewards;
            bonusWindow = rewards.RelicBonus((int)RewardEffect.Bell);
            belt = rewards.RelicBonus((int)RewardEffect.Quickbelt) > 0;
            wedge = rewards.RelicBonus((int)RewardEffect.FireWedge) > 0;
            mirror = rewards.RelicBonus((int)RewardEffect.HeartMirror) > 0;
            echo = rewards.RelicBonus((int)RewardEffect.EchoShot) > 0;
            boots = rewards.RelicBonus((int)RewardEffect.TravelBoots) > 0;
        }

        public RunSaveSlot ExportSave()
        {
            var slot = new RunSaveSlot();
            ExportSave(slot);
            return slot;
        }

        // Room checkpoint, not a snapshot of live actors or mechanism clocks.
        public void ExportSave(RunSaveSlot slot)
        {
            if (slot == null) throw new ArgumentNullException(nameof(slot));
            if (weapon == null || phase != RunPhase.Combat && phase != RunPhase.Draft)
                throw new InvalidOperationException("Expected a V4 combat or draft checkpoint");
            slot.occupied = true;
            slot.version = RunSaveCatalog.CurrentVersion;
            slot.seed = Seed;
            slot.tier = Tier;
            slot.weaponId = weapon.WeaponId;
            slot.room = room.Id;
            slot.phase = (int)phase;
            slot.hp = player.Hp;
            slot.maxHp = player.MaxHp;
            slot.ammo = Ammo;
            slot.kills = kills;
            slot.counters = Counters;
            slot.sealsEarned = Seals;
            slot.awardMask = awardMask;
            slot.elapsedTicks = tick;
            slot.tutorialStep = TutorialStep;
            slot.instantReload = instantReload;
            slot.ward = ward;
            slot.ranks = (int[])ranks.Clone();
            var owned = new List<int>();
            foreach (var card in rules.Rewards.Cards)
                if (card.Kind == CardKind.Relic && round2.Rewards.RelicBonus(card.Id) > 0) owned.Add(card.Id);
            owned.Sort();
            slot.relics = owned.ToArray();
            slot.draftOffer = phase == RunPhase.Draft ? (int[])cards.Clone() : new int[3];
            slot.overheatTicks = Status(player.Id, StatusKind.Overheat).RemainingTicks;
            slot.sharpStacks = Status(player.Id, StatusKind.SharpEdge).Stacks;
            slot.windStepTicks = Status(player.Id, StatusKind.WindStep).RemainingTicks;
            slot.farSpreadCount = farShots;
            slot.farSpreadPenaltyTicks = Status(player.Id, StatusKind.FarSpreadPenalty).RemainingTicks;
            slot.bladeMomentumTicks = Status(player.Id, StatusKind.BladeMomentum).RemainingTicks;
        }

        // Construct a fresh planner and rewards ledger from the same slot before restoring.
        public void Restore(RunSaveSlot slot)
        {
            if (weapon == null || tick != 0 || visit != 1)
                throw new InvalidOperationException("Restore requires a fresh V4 simulation");
            if (slot == null || !slot.occupied || !slot.Valid() || slot.seed != Seed || slot.tier != Tier ||
                slot.weaponId != weapon.WeaponId || slot.ammo > MagazineCapacity || slot.sharpStacks > 3 ||
                slot.tutorialStep > 6 || slot.farSpreadCount > 1 || slot.elapsedTicks > int.MaxValue / 2 ||
                slot.maxHp != round2.Rewards.Stats.MaxHp || slot.room > rules.Rooms.Rooms.Length ||
                slot.overheatTicks > (weapon.OverheatThreshold > 0 ? weapon.DebuffDurationTicks : 0) ||
                slot.windStepTicks > (weapon.BuffKind == StatusKind.WindStep ? weapon.BuffDurationTicks : 0) ||
                slot.farSpreadPenaltyTicks > weapon.DebuffDurationTicks ||
                (slot.farSpreadCount > 0 || slot.farSpreadPenaltyTicks > 0) &&
                    weapon.DebuffKind != StatusKind.FarSpreadPenalty ||
                slot.bladeMomentumTicks > (weapon.BuffKind == StatusKind.ArmorBreak ? weapon.MeleeIntervalTicks : 0))
                throw new ArgumentException("Invalid checkpoint", nameof(slot));
            bool draftPhase = slot.phase == (int)RunPhase.Draft;
            if (draftPhase && (slot.room == rules.Rooms.Rooms.Length ||
                !slot.draftOffer.AsSpan().SequenceEqual(round2.Rewards.Offer(slot.room))))
                throw new ArgumentException("Invalid draft", nameof(slot));
            foreach (int id in slot.relics)
                if (round2.Rewards.RelicBonus(id) <= 0) throw new ArgumentException("Unknown relic", nameof(slot));

            tick = slot.elapsedTicks;
            Array.Copy(slot.ranks, ranks, ranks.Length);
            SyncRelics();
            EnterRoom(slot.room - 1);
            // Drop bootstrap notifications from the temporary room and fresh tutorial.
            events.Clear();
            sequence = 0;
            player.Hp = slot.hp;
            player.MaxHp = slot.maxHp;
            kills = slot.kills;
            Counters = slot.counters;
            Seals = slot.sealsEarned;
            awardMask = slot.awardMask;
            Ammo = slot.ammo;
            instantReload = slot.instantReload;
            ward = slot.ward;
            farShots = slot.farSpreadCount;
            Apply(player, StatusKind.Overheat, slot.overheatTicks);
            Apply(player, StatusKind.WindStep, slot.windStepTicks);
            Apply(player, StatusKind.FarSpreadPenalty, slot.farSpreadPenaltyTicks);
            Apply(player, StatusKind.BladeMomentum, slot.bladeMomentumTicks);
            if (slot.sharpStacks > 0) Apply(player, StatusKind.SharpEdge, int.MaxValue, slot.sharpStacks);
            UpdateMovement();
            if (draftPhase)
            {
                phase = RunPhase.Draft;
                objective.Done = objective.Required;
                objective.Phase = ObjectivePhase.Departed;
                objective.Flags = ObjectiveFlags.Completed | ObjectiveFlags.ExitReady;
                Selection = 0;
                Array.Copy(slot.draftOffer, cards, cards.Length);
                StopWorld();
            }
            else
            {
                if (Ammo == 0) reloadEnd = tick + ReloadDuration(true);
                UpdateInteraction();
            }
            view.TutorialStep = TutorialEnabled ? (byte)slot.tutorialStep : (byte)0;
            if (draftPhase || view.TutorialStep == 0) view.TutorialTarget = default;
            else if (view.TutorialStep == 2) view.TutorialTarget = new WorldPoint { X = 288 * P, Z = player.Foot.Z };
            else if (view.TutorialStep == 3 && room.Id == 1 && goals.Length >= 2)
                view.TutorialTarget = goals[1].At.Foot;
            Publish();
        }
    }
}
