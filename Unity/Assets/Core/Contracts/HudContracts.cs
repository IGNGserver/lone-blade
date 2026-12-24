using System;

namespace Westward.Contracts
{
    public enum WirePhase
    {
        Title = 0, Combat = 1, ExitReady = 2, Draft = 3, Won = 4, Lost = 5, Loadout = 6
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
                _ => throw new ArgumentOutOfRangeException(nameof(version))
            }];
            Clear();
        }

        public void Clear()
        {
            Array.Clear(Slots, 0, Slots.Length);
            Slots[HudSlots.Ver] = Slots.Length == HudSlots.Count ? HudSlots.Version : HudSlotsV3.Version;
            Slots[HudSlots.Selection] = -1;
        }
    }
}
