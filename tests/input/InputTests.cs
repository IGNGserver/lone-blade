using System;
using System.IO;
using System.Text.Json;
using Westward;
using Westward.Contracts;

static partial class InputTests
{
    static readonly JsonSerializerOptions Json = new JsonSerializerOptions { IncludeFields = true };

    static void Check(bool ok, string message)
    {
        if (!ok) throw new Exception(message);
    }

    static TickInput Tick(InputLatch latch, bool overlay = false, int tick = 1)
    {
        Check(latch.TryTick(tick, overlay, out var actual), "Missing tick " + tick);
        return actual;
    }

    static void Equal(TickInput actual, TickInput expected, string message)
    {
        Check(actual.Equals(expected), message + ": " + JsonSerializer.Serialize(actual, Json));
    }

    static void Replay()
    {
        var path = Path.Combine(AppContext.BaseDirectory, "input-v2-13.json");
        var rows = JsonSerializer.Deserialize<JsonElement[]>(File.ReadAllText(path));
        var frames = Array.ConvertAll(rows, row => InputPacket.Decode(row.GetProperty("Raw").Deserialize<float[]>()));
        IInputSource source = new FixtureInputSource(frames);
        var latch = new InputLatch();
        bool overlay = false;
        foreach (var row in rows)
        {
            bool next = row.GetProperty("Overlay").GetBoolean();
            if (next && !overlay) latch.EnterOverlay();
            if (!next && overlay) latch.LeaveOverlay();
            overlay = next;
            Check(source.TryRead(out var raw), "Unexpected end of fixture");
            latch.SetRollRemaining(row.GetProperty("RollRemaining").GetInt32());
            latch.Push(raw, row.GetProperty("FocusLost").GetBoolean());
            Equal(Tick(latch, overlay, row.GetProperty("Tick").GetInt32()),
                row.GetProperty("Expected").Deserialize<TickInput>(Json), row.GetProperty("Name").GetString());
        }
        Check(!source.TryRead(out var end) && end.Equals(default(InputFrame)), "Fixture must stop");
        Console.WriteLine($"PASS {rows.Length} frozen input frames");
    }

    static void CatchUp()
    {
        var latch = new InputLatch();
        Check(!latch.TryTick(0, false, out _), "No budget before Push");
        latch.Push(new InputFrame { Use = true }, false);
        latch.Push(new InputFrame { Roll = true }, false);
        latch.Push(new InputFrame { X = 1, Fire = true }, false);
        Equal(Tick(latch), new TickInput { UsePressed = true }, "FIFO tap");
        Equal(Tick(latch, false, 2), new TickInput { RollPressed = true }, "FIFO roll");
        for (int i = 3; i <= 5; i++)
            Equal(Tick(latch, false, i), new TickInput { X = 1, FireHeld = true }, "Repeat held only");
        Check(!latch.TryTick(6, false, out _), "Sixth catch-up tick");
        latch.Push(default, false);
        Equal(Tick(latch), default, "New frame budget");
    }

    static void Priority()
    {
        var all = new InputFrame { Interrupt = true, Pause = true, Pick = 2, NavEdge = -1,
            Roll = true, Fire = true, Use = true, UseHeld = true };
        var latch = new InputLatch();
        latch.Push(all, false);
        Equal(Tick(latch, true), new TickInput { Interrupt = true }, "Interrupt first");
        all.Interrupt = false;
        latch.Push(all, false);
        Equal(Tick(latch, true), new TickInput { PausePressed = true }, "Pause before menu");
        all.Pause = false;
        latch.Push(default, false);
        latch.Push(all, false);
        Equal(Tick(latch, true), new TickInput { Pick = 2 }, "One menu choice");
        latch.CanExit = true;
        latch.Push(all, false);
        Equal(Tick(latch), new TickInput { UsePressed = true }, "Exit before roll");
        latch.EnterOverlay();
        Check(!latch.TryTick(2, true, out _), "Transition clears budget");
        latch.Push(new InputFrame { Use = true, UseHeld = true }, false);
        Equal(Tick(latch, true), default, "Exit press cannot buy card");
        latch.Push(default, false);
        latch.Push(new InputFrame { Use = true }, false);
        Equal(Tick(latch, true), new TickInput { UsePressed = true }, "Fresh confirm");
        latch.LeaveOverlay();
        latch.Push(all, false);
        Equal(Tick(latch), default, "No gameplay until neutral");
        latch.Push(default, false);
        latch.Push(all, false);
        Equal(Tick(latch), new TickInput { RollPressed = true }, "Roll before shot");
        all.Roll = false;
        latch.Push(all, false);
        Equal(Tick(latch), new TickInput { FireHeld = true, UseHeld = true }, "Prop chord, no reload");
    }

    static void LossAndBuffer()
    {
        for (int remaining = 1; remaining <= 7; remaining++)
        {
            var latch = new InputLatch();
            latch.SetRollRemaining(remaining);
            latch.Push(new InputFrame { Roll = true }, false);
            Equal(Tick(latch), default, "Mid-roll press");
            latch.SetRollRemaining(0);
            Equal(Tick(latch), new TickInput { RollExitBuffered = remaining <= 6 }, "Buffer boundary");
            Equal(Tick(latch), default, "Already consumed");
        }
        var input = new InputLatch();
        input.SetRollRemaining(2);
        input.Push(new InputFrame { Roll = true }, false);
        Tick(input);
        input.Push(new InputFrame { Pause = true }, false);
        Check(Tick(input).PausePressed, "Pause");
        input.SetRollRemaining(0);
        input.Push(default, false);
        Equal(Tick(input), default, "Pause clears buffer");
        var held = new InputFrame { Fire = true, UseHeld = true, X = 1 };
        input.Push(new InputFrame { Use = true }, false);
        input.Push(held, true);
        input.Push(held, true);
        Equal(Tick(input), new TickInput { Interrupt = true }, "Loss survives zero-tick frames");
        input.Push(held, true);
        Equal(Tick(input), default, "No repeat interrupt");
        input.Push(held, false);
        Equal(Tick(input), default, "Reject stale input");
        input.Push(new InputFrame { Interrupt = true }, false);
        Equal(Tick(input), default, "Host loss after Unity loss before neutral");
        input.Push(new InputFrame { AimX = .75f }, false);
        Equal(Tick(input), default, "Aim stick still held");
        input.Push(held, false);
        Equal(Tick(input), default, "No early re-arm");
        input.Push(default, false);
        input.Push(held, false);
        Check(Tick(input).FireHeld, "Re-arm");
        input.Push(default, true);
        Equal(Tick(input), new TickInput { Interrupt = true }, "Next focus loss");
    }

    static void Ownership()
    {
        var owner = new InputOwner();
        var keys = new InputFrame { X = 1, Fire = true, Point = true, AimX = 315, AimY = 306 };
        var pad = new InputFrame { Y = -.75f, UseHeld = true, Use = true, AimX = -.5f };
        Check(owner.Select(keys, default).Equals(keys), "Mouse + keyboard");
        Check(owner.Select(keys, pad).Equals(pad), "Pad has no pointer or keyboard fire");
        pad.Use = false;
        Check(owner.Select(keys, pad).Equals(pad), "Pad keeps ownership");
        Check(owner.Select(keys, default).Equals(default(InputFrame)), "No old mouse hold");
        pad.Use = true;
        keys.Roll = true;
        Check(owner.Select(keys, pad).Equals(keys), "Direct press wins a tie");
        pad.Pause = true;
        Check(owner.Select(keys, pad).Equals(pad), "Pause wins across devices");
        owner.ResetPad();
        keys.Roll = false;
        Check(owner.Select(keys, default, padHeld: true).Equals(default(InputFrame)), "Disconnect");
        Check(owner.Select(keys, pad).Equals(default(InputFrame)), "Held on reconnect");
        owner.Select(keys, default);
        Check(owner.Select(keys, pad).Equals(pad), "Reconnected after neutral");
        owner.Suspend();
        Check(owner.Select(keys, pad).Equals(default(InputFrame)), "Suspend clears both");
        owner.Select(default, default);
        Check(owner.Select(keys, default).Equals(keys), "Fresh mouse after focus");
        Console.WriteLine("PASS native input ownership, disconnect, re-arm and pause");
    }

    static void Main(string[] args)
    {
        if (args.Length == 1 && args[0] == "--web")
        {
            BrowserTrace(JsonSerializer.Deserialize<float[][]>(Console.In.ReadToEnd()));
            return;
        }
        if (args.Length == 1 && args[0] == "--web-v4")
        {
            var latch = new InputLatch(4);
            foreach (var packet in JsonSerializer.Deserialize<float[][]>(Console.In.ReadToEnd()))
            {
                latch.Push(InputPacket.Decode(packet, 4), false);
                Console.WriteLine(JsonSerializer.Serialize(Tick(latch), Json));
            }
            return;
        }
        Packets();
        Round2Latch();
        Round3Latch();
        BrowserRecovery();
        Replay();
        CatchUp();
        Priority();
        LossAndBuffer();
        Ownership();
        Console.WriteLine("PASS FIFO, budget, priority, transitions, focus, roll boundaries");
    }
}
