using System;
using Westward;
using Westward.Contracts;

static partial class InputTests
{
    static void BrowserRecovery()
    {
        foreach (var (version, count) in new[] { (1, 10), (2, 13), (3, 15) })
        {
            var host = new BrowserHost();
            InputFrame Read(bool success = true)
            {
                int before = WatchBridge.Reads;
                Check(host.TryRead(version, out var frame) == success && WatchBridge.Reads == before + 1,
                    "Read count or bridge status");
                return frame;
            }
            var hud = new HudModel(3) { MetaRevision = 7, MetaJson = "{\"rev\":7,\"roomKey\":\"长街\"}" };
            WatchBridge.Packet = new float[count];
            WatchBridge.Packet[7] = 1;
            var first = Read();
            Check(first.Roll == (version < 3) && first.SlidePressed == (version == 3), "Slot 7");
            if (version == 3)
            {
                host.PresentV3(hud);
                host.PresentV3(hud);
                Check(WatchBridge.MetaCalls == 1 && WatchBridge.Metadata == hud.MetaJson, "UTF-8 only on revision");
            }
            WatchBridge.Available = false;
            Check(Read(false).Equals(new InputFrame { Interrupt = true }), "Disconnect cannot leak old slot 7");
            WatchBridge.Available = true;
            WatchBridge.Packet[5] = 1;
            Check(Read().Equals(default(InputFrame)), "Discard stale fire on reconnect");
            if (version == 3)
            {
                host.PresentV3(hud);
                Check(WatchBridge.MetaCalls == 2, "Same revision must be resent after reconnect");
                WatchBridge.Packet[14] = 1;
            }
            WatchBridge.Packet[5] = WatchBridge.Packet[7] = 0;
            Check(Read().Equals(default(InputFrame)), "Held jump cannot restart");
            Array.Clear(WatchBridge.Packet);
            Read();
            WatchBridge.Packet[5] = 1;
            Check(Read().Fire, "Rearm after neutral");
            WatchBridge.Packet[count - 1] = float.NaN;
            Check(Read(false).Equals(new InputFrame { Interrupt = true }), "Invalid last slot cannot leak fire");
            if (version != 3) continue;
            Array.Clear(WatchBridge.Packet);
            Read();
            WatchBridge.AcceptMeta = false;
            host.PresentV3(hud);
            Check(WatchBridge.HudCalls == 3, "Bad metadata suppresses dependent HUD");
            WatchBridge.AcceptMeta = true;
            WatchBridge.AcceptHud = false;
            host.PresentV3(hud);
            WatchBridge.AcceptHud = true;
            host.PresentV3(hud);
            Check(WatchBridge.HudCalls == 5 && WatchBridge.MetaCalls == 5, "Failed sends invalidate revision");
            try { host.PresentV3(new HudModel()); throw new Exception("Mixed HUD"); }
            catch (ArgumentException) { }
        }
        Console.WriteLine("PASS BrowserHost single read, interruption, neutral reconnect, metadata resend and failed sends");
    }
}
