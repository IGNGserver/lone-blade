#if UNITY_WEBGL && !UNITY_EDITOR
using System.Runtime.InteropServices;

namespace Westward
{
    // Keep the native ABI separate from the reconnect and decode logic.
    // The V2 HUD exports belong to the existing BrowserHudHost in Runtime/UI.
    static class WatchBridge
    {
        [DllImport("__Internal")] internal static extern int WatchRead([Out] float[] values);
        [DllImport("__Internal")] internal static extern void WatchHud(int phase, int flags, int life,
            int ammo, int seconds, int kills, int enemies);
        [DllImport("__Internal")] internal static extern int WatchReadV2([Out] float[] values);
        [DllImport("__Internal")] internal static extern int WatchReadV3([Out] float[] values);
        [DllImport("__Internal")] internal static extern int WatchHudV3([In] int[] slots, int count);
        [DllImport("__Internal")] internal static extern int WatchMetaV3([In] byte[] utf8, int len);
        [DllImport("__Internal")] internal static extern int WatchReadV4([Out] float[] values);
        [DllImport("__Internal")] internal static extern int WatchHudV4([In] int[] slots, int count);
        [DllImport("__Internal")] internal static extern int WatchMetaV4([In] byte[] utf8, int len);
    }
}
#endif
