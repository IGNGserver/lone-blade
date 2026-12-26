using System;
using System.Text;
using Westward;
using Westward.Contracts;

namespace Westward
{
    // Stand in for __Internal only. BrowserHost and the decoders are the Unity sources.
    static class WatchBridge
    {
        public static int Reads, HudCalls, MetaCalls;
        public static bool Available = true, AcceptMeta = true, AcceptHud = true;
        public static float[] Packet;
        public static string Metadata;
        public static int[] Slots;

        static int Read(int version, float[] values)
        {
            Reads++;
            if (!Available) return 0;
            if (values.Length != Packet.Length || values.Length != (version == 1 ? 10 : version == 2 ? 13 : version == 3 ? 15 : 17))
                throw new Exception("Read the wrong bridge");
            Packet.CopyTo(values, 0);
            return 1;
        }

        public static int WatchRead(float[] values) => Read(1, values);
        public static int WatchReadV2(float[] values) => Read(2, values);
        public static int WatchReadV3(float[] values) => Read(3, values);
        public static int WatchReadV4(float[] values) => Read(4, values);
        public static void WatchHud(int phase, int flags, int life, int ammo, int seconds, int kills, int enemies) { }
        public static int WatchHudV3(int[] slots, int count)
        {
            HudCalls++;
            Slots = slots;
            return AcceptHud && count == 32 && slots[0] == 3 ? 1 : 0;
        }
        public static int WatchHudV4(int[] slots, int count)
        {
            HudCalls++;
            Slots = slots;
            return AcceptHud && count == 36 && slots[0] == 4 ? 1 : 0;
        }
        public static int WatchMetaV4(byte[] utf8, int length) => WatchMetaV3(utf8, length);
        public static int WatchMetaV3(byte[] utf8, int length)
        {
            MetaCalls++;
            Metadata = new UTF8Encoding(false, true).GetString(utf8, 0, length);
            return AcceptMeta ? 1 : 0;
        }
    }
}
