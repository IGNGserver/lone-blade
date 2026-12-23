using System;
using Westward.Contracts;

namespace Westward
{
    public sealed class FixtureInputSource : IInputSource
    {
        readonly InputFrame[] frames;
        int next;

        public FixtureInputSource(params InputFrame[] frames)
        {
            this.frames = frames ?? throw new ArgumentNullException(nameof(frames));
        }

        public bool TryRead(out InputFrame frame)
        {
            if (next < frames.Length)
            {
                frame = frames[next++];
                return true;
            }
            frame = default;
            return false;
        }
    }

    // Shared by fixture replay and the WebGL host.
    public static class InputPacket
    {
        public static InputFrame Decode(float[] values)
        {
            if (values == null || values.Length != WatchReadV2.Count)
                throw new ArgumentException("Expected 13 input slots", nameof(values));
            return new InputFrame {
                X = values[WatchReadV2.X], Y = values[WatchReadV2.Y],
                AimX = values[WatchReadV2.AimX], AimY = values[WatchReadV2.AimY],
                Point = values[WatchReadV2.Point] > 0, Fire = values[WatchReadV2.Fire] > 0,
                Use = values[WatchReadV2.Use] > 0, Roll = values[WatchReadV2.Roll] > 0,
                Pause = values[WatchReadV2.Pause] > 0, Interrupt = values[WatchReadV2.Interrupt] > 0,
                UseHeld = values[WatchReadV2.UseHeld] > 0,
                NavEdge = (sbyte)values[WatchReadV2.NavEdge], Pick = (byte)values[WatchReadV2.Pick]
            };
        }
    }
}
