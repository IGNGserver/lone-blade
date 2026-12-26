using System;

namespace Westward.Contracts
{
    public enum WirePhase
    {
        Title = 0, Combat = 1, ExitReady = 2, Draft = 3, Won = 4, Lost = 5, Loadout = 6,
        Settings = 7, SaveLoad = 8
    }

    [Flags]
    public enum HudFlags
    {
        None = 0, Paused = 1, NearExit = 2, Reloading = 4, HazardLock = 8
    }

    public static class HudSlots
    {
        public const int Count = 20, Version = 2;
        public const int Ver = 0, Phase = 1, Flags = 2, Hp = 3, MaxHp = 4, Ammo = 5, Capacity = 6,
          Room = 7, Enemies = 8, Kills = 9, RollTicks = 10, CounterTicks = 11, BossHp = 12, BossMax = 13,
          Selection = 14, CardA = 15, CardB = 16, CardC = 17, Seals = 18, Tier = 19;
    }

    // V1 is a positional call with no version slot.
    public static class HudSlotsV1
    {
        public const int Count = 7, Version = 1;
        public const int Phase = 0, Flags = 1, Hp = 2, Ammo = 3, Seconds = 4, Kills = 5, Enemies = 6;
    }

    public static class HudSlotsV3
    {
        // Slots 1..19 keep the V2 indices. Enemies counts live actors, not progress.
        public const int Count = 32, Version = 3, Ver = HudSlots.Ver;
        public const int SlideCooldown = HudSlots.RollTicks;
        public const int Objective = 20, Done = 21, Required = 22, RemainingTicks = 23,
            ObjectiveFlags = 24, Interaction = 25, Defenses = 26, Combo = 27, ComboTicks = 28,
            FeedbackSeq = 29, Feedback = 30, Run = 31;
    }

    public static class HudSlotsV4
    {
        // Slots 1..19 keep V2 indices; slots 20..31 keep V3 indices.
        public const int Count = 36, Version = 4, Ver = HudSlots.Ver;
        public const int SlideCooldown = HudSlotsV3.SlideCooldown;
        public const int Objective = HudSlotsV3.Objective, Done = HudSlotsV3.Done,
            Required = HudSlotsV3.Required, RemainingTicks = HudSlotsV3.RemainingTicks,
            ObjectiveFlags = HudSlotsV3.ObjectiveFlags, Interaction = HudSlotsV3.Interaction,
            Defenses = HudSlotsV3.Defenses, Combo = HudSlotsV3.Combo,
            ComboTicks = HudSlotsV3.ComboTicks, FeedbackSeq = HudSlotsV3.FeedbackSeq,
            Feedback = HudSlotsV3.Feedback, Run = HudSlotsV3.Run;
        public const int LockState = 32, MeleeReady = 33, ActiveBuffs = 34, ActiveDebuffs = 35;

        public const int LockTargetMask = 0xFFFF, LockManualBit = 1 << 16, LockMeleeBit = 1 << 17;
        public const int MeleeCooldownMask = 0xFFFF, MeleeInRangeBit = 1 << 16;

        public static int PackLockState(int targetId, bool manual, bool melee) =>
            targetId <= 0 ? 0 : (targetId & LockTargetMask) | (manual ? LockManualBit : 0) | (melee ? LockMeleeBit : 0);

        public static int UnpackLockTarget(int packed) => packed & LockTargetMask;
        public static bool IsManualLock(int packed) => (packed & LockManualBit) != 0;
        public static bool IsMeleeLock(int packed) => (packed & LockMeleeBit) != 0;

        public static int PackMeleeState(bool inRange, int cooldownTicks) =>
            (cooldownTicks < 0 ? 0 : cooldownTicks & MeleeCooldownMask) | (inRange ? MeleeInRangeBit : 0);

        public static bool IsMeleeInRange(int packed) => (packed & MeleeInRangeBit) != 0;
        public static int MeleeCooldown(int packed) => packed & MeleeCooldownMask;
    }

    [Flags]
    public enum DefenseFlags { None = 0, Mirror = 1, Ward = 2 }

    [Flags]
    public enum FeedbackFlags
    {
        None = 0, Damage = 1, DefenseSpent = 2, AmmoSpent = 4, Combo = 8, Counter = 16, ObjectiveDone = 32
    }

    // Low-frequency UTF-8 JSON, using the existing host's field names. Never persist
    // this transport object as a profile. rev = -1 is the settings-only boot message.
    [Serializable]
    public sealed class WatchMetaV3
    {
        [Serializable]
        public sealed class Options { public bool mute, reducedFlash, noShake; }

        [Serializable]
        public sealed class Result { public int timeTicks, counters, kills, seals; }

        public int rev, run, room, weapon, bestRoom, clearedTier, cause;
        public string roomKey;
        public int[] ranks, relics, best, unlocked;
        public Options settings;
        public Result result;
    }

    [Serializable]
    public sealed class SaveSlotMeta
    {
        public int slotId, room, tier, weaponId, hp, maxHp, elapsedTicks, phase;
        public long savedAtUnix;
        public bool occupied;
    }

    [Serializable]
    public sealed class StatusMeta
    {
        public int kind, stacks, remainingTicks;
    }

    [Serializable]
    public sealed class WatchMetaV4
    {
        public int rev, run, room, weapon, bestRoom, clearedTier, cause;
        public string roomKey;
        public int[] ranks, relics, best, unlocked;
        public WatchMetaV3.Options settings;
        public WatchMetaV3.Result result;

        // Round 3 low-frequency metadata.
        public int titleCursor, tutorialStep, lockedTargetId, settingsReturnPhase;
        public bool hasSave, manualLock, tutorialEnabled = true;
        public string lang = "zh";
        public SaveSlotMeta[] saveSlots;
        public StatusMeta[] buffs;
        public StatusMeta[] debuffs;
    }

    // One sender per session. MetaRevision is independent of both wire and rules versions.
    public sealed class HudModel
    {
        public readonly int[] Slots;
        public int MetaRevision;
        public string MetaJson;

        public HudModel(int version = HudSlots.Version)
        {
            Slots = new int[version switch {
                HudSlots.Version => HudSlots.Count,
                HudSlotsV3.Version => HudSlotsV3.Count,
                HudSlotsV4.Version => HudSlotsV4.Count,
                _ => throw new ArgumentOutOfRangeException(nameof(version))
            }];
            Clear();
        }

        public void Clear()
        {
            Array.Clear(Slots, 0, Slots.Length);
            Slots[HudSlots.Ver] = Slots.Length switch {
                HudSlots.Count => HudSlots.Version,
                HudSlotsV3.Count => HudSlotsV3.Version,
                _ => HudSlotsV4.Version
            };
            Slots[HudSlots.Selection] = -1;
        }
    }
}
