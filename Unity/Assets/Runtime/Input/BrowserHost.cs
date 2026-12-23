using System.Runtime.InteropServices;
using System.Text;
using Westward.Contracts;

namespace Westward
{
    sealed class BrowserHost : IInputSource
    {
#if UNITY_WEBGL && !UNITY_EDITOR
        [DllImport("__Internal")] static extern int WatchRead([Out] float[] values);
        [DllImport("__Internal")] static extern void WatchHud(int phase, int flags, int life,
            int ammo, int seconds, int kills, int enemies);
        [DllImport("__Internal")] static extern int WatchReadV2([Out] float[] values);
        [DllImport("__Internal")] static extern void WatchHudV2([In] int[] slots, int count);
        [DllImport("__Internal")] static extern void WatchMetaV2([In] byte[] utf8, int len);

        readonly float[] legacy = new float[10];
        readonly float[] values = new float[Contracts.WatchReadV2.Count];
        int? sentRevision;
#endif

        public bool TryRead(out InputFrame frame)
        {
#if UNITY_WEBGL && !UNITY_EDITOR
            if (WatchReadV2(values) == 1)
            {
                frame = InputPacket.Decode(values);
                return true;
            }
            sentRevision = null;
#endif
            frame = default;
            return false;
        }

        public void Present(HudModel model)
        {
#if UNITY_WEBGL && !UNITY_EDITOR
            WatchHudV2(model.Slots, model.Slots.Length);
            if (model.MetaRevision == sentRevision || string.IsNullOrEmpty(model.MetaJson)) return;
            var utf8 = Encoding.UTF8.GetBytes(model.MetaJson);
            WatchMetaV2(utf8, utf8.Length);
            sentRevision = model.MetaRevision;
#endif
        }

        // Keep the current WatchPlayer / WatchHud entry points until cutover.
        public bool TryReadLegacy(out InputFrame frame)
        {
#if UNITY_WEBGL && !UNITY_EDITOR
            if (WatchRead(legacy) == 1)
            {
                System.Array.Copy(legacy, values, legacy.Length);
                System.Array.Clear(values, legacy.Length, values.Length - legacy.Length);
                frame = InputPacket.Decode(values);
                return true;
            }
#endif
            frame = default;
            return false;
        }

        public static void Present(GateRun run)
        {
#if UNITY_WEBGL && !UNITY_EDITOR
            run.Hud(WatchHud);
#endif
        }
    }
}
