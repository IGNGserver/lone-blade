using System;
using System.IO;
using System.Text.Json;
using Westward;
using Westward.Contracts;

static partial class InputTests
{
    static void Round3Latch()
    {
        var path = Path.Combine(AppContext.BaseDirectory, "input-v4-17.json");
        var rows = JsonSerializer.Deserialize<JsonElement[]>(File.ReadAllText(path));
        foreach (var row in rows)
        {
            var single = new InputLatch(4);
            single.Push(InputPacket.Decode(row.GetProperty("Raw").Deserialize<float[]>(), 4), false);
            bool menu = row.TryGetProperty("Overlay", out var overlay) && overlay.GetBoolean();
            Equal(Tick(single, menu), row.GetProperty("Expected").Deserialize<TickInput>(Json),
                row.GetProperty("Name").GetString());
        }

        var latch = new InputLatch(4);
        var right = new InputFrame { X = -1, Fire = true, TargetNavX = 1 };
        var up = new InputFrame { TargetNavY = -1 };
        latch.Push(up, false);
        latch.Push(right, false);
        Equal(Tick(latch), new TickInput { TargetNavY = -1 }, "Target survives zero ticks");
        Equal(Tick(latch), new TickInput { X = -1, FireHeld = true, TargetNavX = 1 }, "FIFO with fire");
        for (int i = 3; i <= 5; i++)
            Equal(Tick(latch, tick:i), new TickInput { X = -1, FireHeld = true }, "No held switch");
        latch.Push(right, false);
        latch.EnterOverlay();
        latch.Push(up, false);
        Equal(Tick(latch, true), new TickInput { NavEdge = -1 }, "First directional edge in overlay");
        latch.Push(new InputFrame { Use = true }, false);
        Equal(Tick(latch, true), new TickInput { UsePressed = true }, "Confirm after first menu edge");
        latch.Push(new InputFrame { NavEdge = 1 }, false);
        Equal(Tick(latch, true), new TickInput { NavEdge = 1 }, "Overlay drops pending switch");
        latch.LeaveOverlay();
        latch.Push(up, false);
        Equal(Tick(latch), default, "Require neutral after overlay");
        latch.Push(default, false);
        latch.Push(up, false);
        latch.Push(right, true);
        Equal(Tick(latch), new TickInput { Interrupt = true }, "Focus loss clears queued targets");
        latch.Push(right, false);
        Equal(Tick(latch), default, "Cannot resume with stale movement/fire");
        latch.Push(default, false);
        latch.Push(up, false);
        Equal(Tick(latch), new TickInput { TargetNavY = -1 }, "Fresh edge after rearm");
        latch.CanExit = true;
        latch.Push(new InputFrame { TargetNavX = -1, Use = true, Fire = true }, false);
        Equal(Tick(latch), new TickInput { UsePressed = true }, "Exit consumes target and fire");
        latch.Push(up, false);
        latch.Push(new InputFrame { Pause = true }, false);
        Equal(Tick(latch), new TickInput { PausePressed = true }, "Pause clears queued targets");
        Equal(Tick(latch), default, "No post-pause switch");
        var legacy = new InputLatch(3);
        legacy.Push(up, false);
        Equal(Tick(legacy), default, "No target on legacy latch");
        var owner = new InputOwner();
        Check(owner.Select(default, up).Equals(up), "D-pad takes ownership");
        Check(owner.Select(right, default).Equals(right), "Arrow and fire take ownership");
        owner.Suspend();
        Check(owner.Select(up, default).Equals(default(InputFrame)), "Ignore held direction");
        owner.Select(default, default);
        Check(owner.Select(up, default).Equals(up), "Fresh direction");
        Console.WriteLine($"PASS V4 {rows.Length} fixtures, directional FIFO, chords, overlays, focus and ownership");
    }
}
