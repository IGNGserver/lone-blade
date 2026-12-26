using System;

namespace Westward.Contracts
{
    public enum CampaignMode { Legacy, TwoRoomFixture, Campaign, Round2, Round3 }

    // Select once, before a profile, clock, input source or presenter is created.
    // A two-room Round 2/3 slice is still Round 2/3. Room count never selects a mode.
    public static class GameEntry
    {
        public const int FixtureRevision = 1, CampaignRevision = 2, Round2Revision = 3, Round3Revision = 4;

        public static CampaignMode Select(bool useLegacy, int revision)
        {
            if (useLegacy) return CampaignMode.Legacy;
            return revision switch {
                FixtureRevision => CampaignMode.TwoRoomFixture,
                CampaignRevision => CampaignMode.Campaign,
                Round2Revision => CampaignMode.Round2,
                Round3Revision => CampaignMode.Round3,
                _ => throw new ArgumentOutOfRangeException(nameof(revision), revision, "Unknown rules revision")
            };
        }

        public static int Bridge(CampaignMode mode) => mode switch {
            CampaignMode.Legacy => WatchReadV1.Version,
            CampaignMode.TwoRoomFixture or CampaignMode.Campaign => WatchReadV2.Version,
            CampaignMode.Round2 => WatchReadV3.Version,
            CampaignMode.Round3 => WatchReadV4.Version,
            _ => throw new ArgumentOutOfRangeException(nameof(mode))
        };

        public static bool Matches(int version, int inputs, int[] hud)
        {
            if (hud == null) return false;
            return version switch {
                WatchReadV1.Version => inputs == WatchReadV1.Count && hud.Length == HudSlotsV1.Count,
                WatchReadV2.Version => inputs == WatchReadV2.Count && hud.Length == HudSlots.Count &&
                    hud[HudSlots.Ver] == HudSlots.Version,
                WatchReadV3.Version => inputs == WatchReadV3.Count && hud.Length == HudSlotsV3.Count &&
                    hud[HudSlotsV3.Ver] == HudSlotsV3.Version,
                WatchReadV4.Version => inputs == WatchReadV4.Count && hud.Length == HudSlotsV4.Count &&
                    hud[HudSlotsV4.Ver] == HudSlotsV4.Version,
                _ => false
            };
        }
    }
}
