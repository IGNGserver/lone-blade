using System;
using Westward.Contracts;

namespace Westward.Sim
{
    public sealed partial class CombatSim
    {
        // Only the four V4 extension slots are owned here. The host fills V3 and version.
        public void WriteHudV4(int[] slots)
        {
            if (slots == null || slots.Length != HudSlotsV4.Count) throw new ArgumentException(nameof(slots));
            var aim = view.Aim;
            bool melee = aim.Mode == AimMode.Melee;
            slots[HudSlotsV4.LockState] = HudSlotsV4.PackLockState(
                aim.Target.Kind == EntityKind.Actor ? aim.Target.Id : 0, aim.ManualLock, melee);
            slots[HudSlotsV4.MeleeReady] = HudSlotsV4.PackMeleeState(melee, MeleeCooldownTicks);
            slots[HudSlotsV4.ActiveBuffs] = ActiveBuffs;
            slots[HudSlotsV4.ActiveDebuffs] = ActiveDebuffs;
        }

        // Metadata is built on demand, never in the simulation tick.
        public void WriteMetaV4(WatchMetaV4 meta)
        {
            meta.tutorialEnabled = TutorialEnabled;
            meta.tutorialStep = TutorialStep;
            meta.lockedTargetId = view.Aim.Target.Kind == EntityKind.Actor ? view.Aim.Target.Id : 0;
            meta.manualLock = view.Aim.ManualLock;
            meta.weapon = round2.Rewards.WeaponId;
            meta.buffs = Describe(ActiveBuffs, true);
            meta.debuffs = Describe(ActiveDebuffs, false);
        }

        StatusMeta[] Describe(int mask, bool buffs)
        {
            if (mask == 0) return Array.Empty<StatusMeta>();
            int count = 0;
            for (int n = mask; n != 0; n >>= 1) count += n & 1;
            var entries = new StatusMeta[count];
            int first = buffs ? 1 : (int)StatusKind.ArmorBreak;
            int index = 0;
            for (int bit = 0; mask != 0; bit++, mask >>= 1)
            {
                if ((mask & 1) == 0) continue;
                var kind = (StatusKind)(first + bit);
                var state = Status(kind == StatusKind.ArmorBreak || kind == StatusKind.Bleed ?
                    view.Aim.Target.Id : player.Id, kind);
                entries[index++] = new StatusMeta { kind = (int)kind, stacks = state.Stacks,
                    remainingTicks = state.RemainingTicks };
            }
            return entries;
        }
    }
}
