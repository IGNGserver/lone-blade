using System;
using System.IO;
using System.Text.Json;
using Westward;
using Westward.Contracts;
using Westward.Spatial;

static partial class InputTests
{
    static void Packets()
    {
        JsonElement Fixture(string name) => JsonSerializer.Deserialize<JsonElement>(
            File.ReadAllText(Path.Combine(AppContext.BaseDirectory, name)));
        var legacy = Fixture("input-v1-10.json");
        foreach (var row in legacy.EnumerateArray())
        {
            var raw = row.GetProperty("Raw").Deserialize<float[]>();
            Check(InputPacket.Decode(raw, 1).Equals(row.GetProperty("Expected").Deserialize<InputFrame>(Json)),
                row.GetProperty("Name").GetString());
        }
        var rows = Fixture("input-jump-slide.json").GetProperty("Samples");
        var latch = new InputLatch(3);
        foreach (var row in rows.EnumerateArray())
        {
            var frame = InputPacket.Decode(row.GetProperty("Raw").Deserialize<float[]>(), 3);
            Check(!frame.Roll, "V3 must not set Roll");
            latch.Push(frame, false);
            Equal(Tick(latch), row.GetProperty("Expected").Deserialize<TickInput>(Json),
                row.GetProperty("Name").GetString());
        }

        static void Reject(float[] packet, int version)
        {
            Check(!InputPacket.TryDecode(packet, version, out var result) && result.Equals(default(InputFrame)),
                $"V{version} partially decoded a bad packet");
            try { InputPacket.Decode(packet, version); throw new Exception("Invalid packet accepted"); }
            catch (ArgumentException) { }
        }
        Reject(new float[17], 5);
        foreach (var (version, count) in new[] { (1, 10), (2, 13), (3, 15), (4, 17) })
        {
            Reject(null, version);
            foreach (int length in new[] { 0, 10, 13, 15, 17, count - 1, count + 1 })
                if (length != count) Reject(new float[length], version);
            for (int i = 0; i < count; ++i)
            {
                foreach (float bad in new[] { float.NaN, float.PositiveInfinity, float.NegativeInfinity,
                    i < 2 ? 1.01f : i == 2 ? -2 : i == 3 ? 1 : .5f, i == 12 ? 4 : 2, i >= 15 ? -2 : -999 })
                {
                    var packet = new float[count];
                    packet[5] = 1;
                    packet[i] = bad;
                    Reject(packet, version);
                }
            }
            var aim = new float[count];
            aim[4] = 1;
            aim[2] = 640;
            aim[3] = 360;
            Check(InputPacket.Decode(aim, version).Point, "Point boundary");
            aim[3] = 361;
            Reject(aim, version);
            aim[3] = 0;
            aim[2] = -1;
            Reject(aim, version);
        }
        Console.WriteLine($"PASS V1 {legacy.GetArrayLength()} + V3 {rows.GetArrayLength()} fixtures, all slot domains");
    }

    static void Round2Latch()
    {
        var latch = new InputLatch(3);
        var chord = new InputFrame { X = -1, AimX = 1, JumpPressed = true, JumpHeld = true,
            SlidePressed = true, Fire = true, Use = true, UseHeld = true };
        latch.SetRollRemaining(4);
        latch.Push(chord, false);
        var held = new TickInput { X = -1, AimX = 1, JumpHeld = true, FireHeld = true, UseHeld = true };
        var first = held;
        first.JumpPressed = first.SlidePressed = first.UsePressed = true;
        Equal(Tick(latch), first, "All V3 actions together");
        for (int i = 2; i <= 5; i++) Equal(Tick(latch, tick:i), held, "No repeated edge");
        Check(!latch.TryTick(6, false, out _), "V3 sixth tick");
        latch.Push(default, false);
        latch.Push(new InputFrame { Use = true, JumpPressed = true }, false);
        latch.Push(new InputFrame { SlidePressed = true }, false);
        latch.Push(default, false);
        Equal(Tick(latch), new TickInput { UseReleased = true }, "Release survives zero-tick frame");
        Equal(Tick(latch), new TickInput { UsePressed = true, UseReleased = true, JumpPressed = true }, "Quick tap");
        Equal(Tick(latch), new TickInput { SlidePressed = true }, "Second tap");
        Equal(Tick(latch), default, "No stale release");
        latch.Push(chord, false);
        latch.CanExit = true;
        Equal(Tick(latch), new TickInput { X = -1, UsePressed = true }, "Exit consumes action edges");
        latch.EnterOverlay();
        latch.Push(chord, false);
        Equal(Tick(latch, true), default, "Old confirm cannot pick a card");
        latch.Push(default, false);
        chord.Pick = 2;
        latch.Push(chord, false);
        Equal(Tick(latch, true), new TickInput { Pick = 2 }, "No gameplay on card selection");
        latch.LeaveOverlay();
        latch.Push(new InputFrame { JumpHeld = true }, false);
        latch.Push(chord, false);
        Equal(Tick(latch), default, "Held through room change");
        latch.Push(default, false);
        latch.Push(chord, false);
        latch.Push(new InputFrame { Pause = true, JumpPressed = true }, false);
        latch.Push(chord, true);
        Equal(Tick(latch), new TickInput { Interrupt = true }, "Loss clears pending events and pause");
        latch.Push(new InputFrame { SlidePressed = true }, false);
        latch.Push(chord, false);
        Equal(Tick(latch), default, "Slide still blocks rearm");
        latch.Push(default, false);
        latch.Push(chord, false);
        Equal(Tick(latch), first, "New press after neutral");

        var owner = new InputOwner();
        var pad = new InputFrame { X = -1, AimX = .75f, JumpHeld = true, JumpPressed = true };
        Check(owner.Select(default, pad).Equals(pad), "Pad jump");
        pad.JumpPressed = false;
        var slide = new InputFrame { SlidePressed = true };
        Check(owner.Select(slide, pad).Equals(slide), "Keyboard slide takes ownership");
        pad.AimX = .74f;
        Check(owner.Select(default, pad).Equals(default(InputFrame)), "Drift must not steal ownership");
        pad.AimX = -.75f;
        Check(owner.Select(default, pad).Equals(pad), "Right stick reversal");
        owner.Suspend();
        owner.Select(default, default, keysHeld:true, padHeld:true);
        Check(owner.Select(slide, pad).Equals(default(InputFrame)), "Physical holds block rearm");
        owner.Select(default, default);
        Check(owner.Select(slide, pad).Equals(slide), "Fresh edge wins after neutral");
        pad.UseHeld = pad.Use = true;
        owner.Select(default, pad);
        Check(owner.PadUsing, "Active pad use before disconnect");
        owner.ResetPad();
        Check(!owner.PadUsing, "Disconnected pad cannot retain use");
        Console.WriteLine("PASS V3 simultaneous intents, five-tick budget, use release, overlays, focus, ownership");
    }

    // Chromium supplies real Web/watch.js -> jslib float samples. Exercise the
    // production decoder, latch and M1 on one fixed surface, without a test clock in game code.
    static void BrowserTrace(float[][] packets)
    {
        var latch = new InputLatch(3);
        var spatial = new SpatialQueries();
        const int p = WorldUnits.Pixel;
        var floor = new[] { new SurfaceState { Enabled = true, Definition = new SurfaceDef {
            Id = 1, Thickness = 8*p, Bounds = new XZRect { X1 = 640*p, Z0 = -16*p, Z1 = 16*p }
        } } };
        var body = new BodyState { Foot = new WorldPoint { X = 300*p }, Facing = 1, SupportId = 1 };
        int launches = 0, peak = 0, slides = 0, fireTicks = 0;
        for (int i = 0; i < packets.Length; ++i)
        {
            latch.Push(InputPacket.Decode(packets[i], 3), false);
            var input = Tick(latch, tick:i + 1);
            var step = spatial.StepBody(MotionSpec.Player, body, input, new CollisionSnapshot(i + 1, 0, floor));
            if ((step.Contacts & Contacts.Launched) != 0) launches++;
            if (body.SlideTicks == 0 && step.Body.SlideTicks > 0) slides++;
            if (input.FireHeld) fireTicks++;
            body = step.Body;
            peak = Math.Max(peak, body.Foot.Y);
        }
        Console.WriteLine(JsonSerializer.Serialize(new { launches, peak, slides, fireTicks, body.SupportId }));
    }
}
