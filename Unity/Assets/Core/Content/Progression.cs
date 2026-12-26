using System;
using System.Linq;
using Westward.Contracts;

namespace Westward.Content
{
    public static class Progression
    {
        public static int StartRoom(int mode) => mode switch
        {
            0 => 1, 1 => 5, _ => throw new ArgumentOutOfRangeException(nameof(mode))
        };

        public static bool Available(int clearedTier, int tier, int mode) =>
            tier >= 0 && tier <= 2 && tier <= clearedTier + 1 &&
            (mode == 0 || (mode == 1 && clearedTier >= 0));

        public static int Price(int id) => id switch
        {
            9 => 2, 10 => 3, CampaignRules.ShortGun => 5, CampaignRules.HeavyBladeGun => 6, _ => 0
        };

        public static int Recovery(CompiledRules rules, int tier, EnemyKind kind, AttackDef attack)
        {
            if (tier < 0 || tier > 2) throw new ArgumentOutOfRangeException(nameof(tier));
            return kind == EnemyKind.Boss ? attack.RecoveryTicks :
                (attack.RecoveryTicks * rules.TierRecoveryPct[tier] + 99) / 100;
        }
    }

    // The persistent schema deliberately contains no combat state or checkpoint.
    [Serializable]
    public sealed class ProfileData
    {
        [Serializable]
        public sealed class Options
        {
            public bool mute, reducedFlash, noShake, hideTutorial;
            public string lang = "zh";
        }

        public int version = 1, seals, weapon = 1, clearedTier = -1, run, awardMask, bestRoom;
        public int[] unlocked = Array.Empty<int>(), best = new int[3];
        public Options settings = new Options();

        internal static bool ValidWeapon(int weapon, int[] unlocked) =>
            weapon == 1 || ((weapon == CampaignRules.ShortGun || weapon == CampaignRules.HeavyBladeGun) &&
                            unlocked != null && unlocked.Contains(weapon));

        internal static bool ValidLang(string lang) =>
            string.IsNullOrEmpty(lang) || lang == "zh" || lang == "en";

        public bool Valid()
        {
            if (version != 1 || seals < 0 || run < 0 || awardMask < 0 || awardMask > 15 ||
                (run == 0 && awardMask != 0) || bestRoom < 0 || bestRoom > 12 ||
                clearedTier < -1 || clearedTier > 2 || settings == null || !ValidLang(settings.lang) ||
                best?.Length != 3 || unlocked == null || unlocked.Any(id => Progression.Price(id) == 0) ||
                unlocked.Distinct().Count() != unlocked.Length || !ValidWeapon(weapon, unlocked)) return false;
            for (int i = 0; i < best.Length; i++)
                if (best[i] < 0 || (best[i] > 0) != (i <= clearedTier)) return false;
            return true;
        }

        public ProfileData Copy() => new ProfileData
        {
            version = version, seals = seals, weapon = weapon, clearedTier = clearedTier, run = run,
            awardMask = awardMask, bestRoom = bestRoom, unlocked = (int[])unlocked.Clone(), best = (int[])best.Clone(),
            settings = new Options {
                mute = settings.mute, reducedFlash = settings.reducedFlash, noShake = settings.noShake,
                hideTutorial = settings.hideTutorial, lang = string.IsNullOrEmpty(settings.lang) ? "zh" : settings.lang
            }
        };
    }

    public sealed class ProfileSession
    {
        const int Escape = 4, Complete = 8;
        readonly ProfileData data;
        readonly Action<ProfileData> persist;
        int tier, mode;
        bool active, inheritedEscape;

        public ProfileSession(ProfileData initial, Action<ProfileData> persist = null)
        {
            if (initial?.Valid() != true) throw new ArgumentException(nameof(initial));
            data = initial.Copy();
            this.persist = persist;
        }

        public ProfileData Read() => data.Copy();
        public bool Available(int difficulty, int runMode = 0) =>
            Progression.Available(data.clearedTier, difficulty, runMode);

        bool Save()
        {
            persist?.Invoke(Read());
            return true;
        }

        public int BeginRun(int difficulty = 0, int runMode = 0)
        {
            if (!Available(difficulty, runMode) || data.run == int.MaxValue) return 0;
            tier = difficulty;
            mode = runMode;
            active = true;
            inheritedEscape = false;
            data.awardMask = 0;
            return ++data.run;
        }

        // Each activation has a new HUD/run id. Checkpoint payouts stay spent,
        // but the result bit belongs only to the previous activation.
        public int BeginCheckpoint(int difficulty, int paid)
        {
            int id = BeginRun(difficulty);
            if (id == 0) return 0;
            data.awardMask = paid & (Complete - 1);
            inheritedEscape = (data.awardMask & Escape) != 0;
            Save();
            return id;
        }

        bool Current(int run) => active && run == data.run && (data.awardMask & Complete) == 0;

        public bool Award(int run, in SimEvent ev)
        {
            if (!Current(run) || mode != 0 || ev.Kind != SimEventKind.ProfileAward || ev.A != 1) return false;
            int bit = ev.B switch { 4 => 1, 8 => 2, 12 => Escape, _ => 0 };
            if (bit == 0 || ev.C != bit || ev.Value != (bit == Escape ? 3 : 1) ||
                (data.awardMask & bit) != 0 || data.seals > int.MaxValue - ev.Value) return false;
            data.awardMask |= bit;
            data.seals += ev.Value;
            return Save();
        }

        public bool Result(int run, int ticks)
        {
            if (!Current(run) || mode != 0 || ticks <= 0) return false;
            if ((data.awardMask & Escape) == 0)
            {
                if (data.seals > int.MaxValue - 3) return false;
                data.seals += 3;
            }
            data.awardMask |= Complete | Escape;
            data.bestRoom = 12;
            data.clearedTier = Math.Max(data.clearedTier, tier);
            if (data.best[tier] == 0 || ticks < data.best[tier]) data.best[tier] = ticks;
            active = false;
            return Save();
        }

        public bool Lose(int run, int room)
        {
            if (!Current(run) || room < Progression.StartRoom(mode) || room > 12 ||
                (!inheritedEscape && (data.awardMask & Escape) != 0)) return false;
            active = false;
            if (mode == 1) return true;
            data.bestRoom = Math.Max(data.bestRoom, room);
            data.awardMask |= Complete;
            return Save();
        }

        public bool Purchase(int id)
        {
            int price = Progression.Price(id);
            if (price == 0 || data.seals < price || data.unlocked.Contains(id)) return false;
            data.seals -= price;
            data.unlocked = data.unlocked.Append(id).ToArray();
            return Save();
        }

        public bool SelectWeapon(int id)
        {
            if (id == data.weapon || !ProfileData.ValidWeapon(id, data.unlocked))
                return false;
            data.weapon = id;
            return Save();
        }

        public void ToggleTutorial()
        {
            data.settings.hideTutorial = !data.settings.hideTutorial;
            Save();
        }

        public bool Settings(bool mute, bool reducedFlash, bool noShake) =>
            Settings(mute, reducedFlash, noShake, data.settings.lang);

        public bool Settings(bool mute, bool reducedFlash, bool noShake, string lang)
        {
            string normalized = string.IsNullOrEmpty(lang) ? "zh" : lang;
            if (!ProfileData.ValidLang(normalized)) return false;
            var s = data.settings;
            string currentLang = string.IsNullOrEmpty(s.lang) ? "zh" : s.lang;
            if (s.mute == mute && s.reducedFlash == reducedFlash && s.noShake == noShake &&
                currentLang == normalized) return false;
            s.mute = mute;
            s.reducedFlash = reducedFlash;
            s.noShake = noShake;
            s.lang = normalized;
            return Save();
        }
    }
}
