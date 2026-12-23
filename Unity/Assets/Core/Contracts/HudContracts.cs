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

    public sealed class HudModel
    {
        public readonly int[] Slots = new int[HudSlots.Count];
        public int MetaRevision;
        public string MetaJson;

        public void Clear()
        {
            Array.Clear(Slots, 0, Slots.Length);
            Slots[HudSlots.Ver] = HudSlots.Version;
            Slots[HudSlots.Selection] = -1;
        }
    }
}
