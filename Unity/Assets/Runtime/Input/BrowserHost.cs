using System.Text;
using Westward.Contracts;

namespace Westward
{
    sealed class BrowserHost : IInputSource
    {
#if UNITY_WEBGL && !UNITY_EDITOR
        readonly float[] legacy = new float[WatchReadV1.Count];
        readonly float[] campaign = new float[WatchReadV2.Count];
        readonly float[] round2 = new float[WatchReadV3.Count];
        readonly float[] round3 = new float[WatchReadV4.Count];
        bool rearm;
        int sentVersion;
        int? sentRevision;
#endif

        public bool TryRead(out InputFrame frame) => TryRead(WatchReadV2.Version, out frame);

        public bool TryRead(int version, out InputFrame frame)
        {
            frame = default;
#if UNITY_WEBGL && !UNITY_EDITOR
            float[] values = version switch {
                WatchReadV1.Version => WatchBridge.WatchRead(legacy) == 1 ? legacy : null,
                WatchReadV2.Version => WatchBridge.WatchReadV2(campaign) == 1 ? campaign : null,
                WatchReadV3.Version => WatchBridge.WatchReadV3(round2) == 1 ? round2 : null,
                WatchReadV4.Version => WatchBridge.WatchReadV4(round3) == 1 ? round3 : null,
                _ => null
            };
            if (!InputPacket.TryDecode(values, version, out frame))
            {
                sentRevision = null;
                rearm = true;
                frame.Interrupt = true;
                return false;
            }
            // Let the presenter resync immediately. Discard actions until a
            // neutral packet, including on the legacy path without a latch.
            if (rearm && !frame.Interrupt)
            {
                rearm = InputOwner.Active(frame);
                frame = default;
            }
            return true;
#else
            return false;
#endif
        }

        public void PresentV3(HudModel model) => Present(model, HudSlotsV3.Version);
        public void PresentV4(HudModel model) => Present(model, HudSlotsV4.Version);

        void Present(HudModel model, int version)
        {
#if UNITY_WEBGL && !UNITY_EDITOR
            bool v4 = version == HudSlotsV4.Version;
            if (!GameEntry.Matches(version, v4 ? round3.Length : round2.Length, model?.Slots))
                throw new System.ArgumentException($"Expected a V{version} HUD", nameof(model));
            if (sentVersion != version) sentRevision = null;
            // Repair metadata before the first HUD after a disconnect. A host
            // that rejected corrupt UTF-8 may still be suppressing HUD updates.
            if (model.MetaRevision != sentRevision && !string.IsNullOrEmpty(model.MetaJson))
            {
                var utf8 = Encoding.UTF8.GetBytes(model.MetaJson);
                int accepted = v4 ? WatchBridge.WatchMetaV4(utf8, utf8.Length)
                                  : WatchBridge.WatchMetaV3(utf8, utf8.Length);
                if (accepted != 1)
                {
                    sentRevision = null;
                    return;
                }
                sentVersion = version;
                sentRevision = model.MetaRevision;
            }
            int sent = v4 ? WatchBridge.WatchHudV4(model.Slots, model.Slots.Length)
                          : WatchBridge.WatchHudV3(model.Slots, model.Slots.Length);
            if (sent != 1) sentRevision = null;
#endif
        }

        public static void Present(GateRun run)
        {
#if UNITY_WEBGL && !UNITY_EDITOR
            run.Hud(WatchBridge.WatchHud);
#endif
        }
    }
}
