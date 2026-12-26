using System;
using System.Linq;

namespace Westward.Contracts
{
    public interface ISaveStorage
    {
        string Load();
        bool Save(string json);
    }

    [Serializable]
    public sealed class RunSaveSlot
    {
        public int slotId;
        public bool occupied;
        public int version = RunSaveCatalog.CurrentVersion;
        public long savedAtUnix;
        public int room = 1;
        public int tier;
        public int seed;
        public int weaponId = 1;
        public int phase = (int)RunPhase.Combat;
        public int hp;
        public int maxHp;
        public int ammo;
        public int kills;
        public int counters;
        public int sealsEarned;
        public int elapsedTicks;
        public int tutorialStep;
        public int awardMask;
        public int[] ranks = new int[4];
        public int[] relics = Array.Empty<int>();
        public bool instantReload;
        public bool ward;
        public int[] draftOffer = new int[3];
        public int overheatTicks;
        public int sharpStacks;
        public int windStepTicks;
        public int farSpreadCount;
        public int farSpreadPenaltyTicks;
        public int bladeMomentumTicks;

        public bool Valid()
        {
            if (slotId < 0 || slotId >= RunSaveCatalog.TotalSlots || version != RunSaveCatalog.CurrentVersion)
                return false;
            if (!occupied) return true;
            if (room < 1 || room > 12 || tier < 0 || tier > 2 || seed <= 0 || weaponId < 1 || weaponId > 3)
                return false;
            if (phase != (int)RunPhase.Combat && phase != (int)RunPhase.Draft)
                return false;
            if (maxHp <= 0 || hp <= 0 || hp > maxHp || ammo < 0 || ammo > 8)
                return false;
            if (kills < 0 || counters < 0 || sealsEarned < 0 || elapsedTicks < 0 || tutorialStep < 0 ||
                awardMask < 0 || awardMask > 15)
                return false;
            if (ranks == null || ranks.Length != 4 || ranks.Any(r => r < 0 || r > 3))
                return false;
            if (relics == null || relics.Any(id => id <= 0) || relics.Distinct().Count() != relics.Length)
                return false;
            if (draftOffer == null || draftOffer.Length != 3)
                return false;
            if (phase == (int)RunPhase.Draft && (draftOffer.Any(id => id <= 0) || draftOffer.Distinct().Count() != 3))
                return false;
            if (overheatTicks < 0 || sharpStacks < 0 || windStepTicks < 0 || farSpreadCount < 0 ||
                farSpreadPenaltyTicks < 0 || bladeMomentumTicks < 0)
                return false;
            return true;
        }

        public RunSaveSlot Copy() => new RunSaveSlot
        {
            slotId = slotId,
            occupied = occupied,
            version = version,
            savedAtUnix = savedAtUnix,
            room = room,
            tier = tier,
            seed = seed,
            weaponId = weaponId,
            phase = phase,
            hp = hp,
            maxHp = maxHp,
            ammo = ammo,
            kills = kills,
            counters = counters,
            sealsEarned = sealsEarned,
            elapsedTicks = elapsedTicks,
            tutorialStep = tutorialStep,
            awardMask = awardMask,
            ranks = ranks != null ? (int[])ranks.Clone() : new int[4],
            relics = relics != null ? (int[])relics.Clone() : Array.Empty<int>(),
            instantReload = instantReload,
            ward = ward,
            draftOffer = draftOffer != null ? (int[])draftOffer.Clone() : new int[3],
            overheatTicks = overheatTicks,
            sharpStacks = sharpStacks,
            windStepTicks = windStepTicks,
            farSpreadCount = farSpreadCount,
            farSpreadPenaltyTicks = farSpreadPenaltyTicks,
            bladeMomentumTicks = bladeMomentumTicks
        };

        public SaveSlotMeta ToSummary() => new SaveSlotMeta
        {
            slotId = slotId,
            occupied = occupied,
            room = occupied ? room : 0,
            tier = occupied ? tier : 0,
            weaponId = occupied ? weaponId : 1,
            hp = occupied ? hp : 0,
            maxHp = occupied ? maxHp : 0,
            elapsedTicks = occupied ? elapsedTicks : 0,
            phase = occupied ? phase : 0,
            savedAtUnix = occupied ? savedAtUnix : 0
        };
    }

    [Serializable]
    public sealed class RunSaveCatalog
    {
        public const string StorageKey = "gufeng.saves.v1";
        public const int AutoSlot = 0, ManualSlotCount = 3, TotalSlots = 4, CurrentVersion = 1;

        public int version = CurrentVersion;
        public RunSaveSlot[] slots = EmptySlots();

        public static RunSaveCatalog CreateEmpty() => new RunSaveCatalog
        {
            version = CurrentVersion,
            slots = EmptySlots()
        };

        static RunSaveSlot[] EmptySlots()
        {
            var result = new RunSaveSlot[TotalSlots];
            for (int i = 0; i < TotalSlots; i++)
                result[i] = new RunSaveSlot { slotId = i };
            return result;
        }

        public bool Valid()
        {
            if (version != CurrentVersion || slots == null || slots.Length != TotalSlots)
                return false;
            for (int i = 0; i < TotalSlots; i++)
                if (slots[i] == null || slots[i].slotId != i || !slots[i].Valid())
                    return false;
            return true;
        }

        public RunSaveCatalog Copy()
        {
            var copy = new RunSaveCatalog
            {
                version = version,
                slots = new RunSaveSlot[TotalSlots]
            };
            for (int i = 0; i < TotalSlots; i++)
                copy.slots[i] = slots[i] != null ? slots[i].Copy() : new RunSaveSlot { slotId = i };
            return copy;
        }
    }
}
