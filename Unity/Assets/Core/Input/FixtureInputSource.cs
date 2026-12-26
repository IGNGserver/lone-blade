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

    // The caller knows the negotiated version. Never infer it from a packet's length.
    public static class InputPacket
    {
        public static InputFrame Decode(float[] values) => Decode(values, WatchReadV2.Version);

        public static InputFrame Decode(float[] values, int version)
        {
            if (!TryDecode(values, version, out var frame))
                throw new ArgumentException($"Invalid V{version} input packet", nameof(values));
            return frame;
        }

        public static bool TryDecode(float[] values, int version, out InputFrame frame)
        {
            frame = default;
            bool valid = version switch {
                WatchReadV1.Version => ValidLegacy(values, WatchReadV1.Count),
                WatchReadV2.Version => ValidLegacy(values, WatchReadV2.Count),
                WatchReadV3.Version => WatchReadV3.Valid(values),
                WatchReadV4.Version => WatchReadV4.Valid(values),
                _ => false
            };
            if (!valid) return false;

            // V1's first ten slots are shared, except for the V3 slide edge.
            frame.X = values[WatchReadV1.X];
            frame.Y = values[WatchReadV1.Y];
            frame.AimX = values[WatchReadV1.AimX];
            frame.AimY = values[WatchReadV1.AimY];
            frame.Point = values[WatchReadV1.Point] == 1;
            frame.Fire = values[WatchReadV1.Fire] == 1;
            frame.Use = values[WatchReadV1.Use] == 1;
            frame.Pause = values[WatchReadV1.Pause] == 1;
            frame.Interrupt = values[WatchReadV1.Interrupt] == 1;
            if (version == WatchReadV4.Version)
            {
                frame.TargetNavX = (sbyte)values[WatchReadV4.TargetNavX];
                frame.TargetNavY = (sbyte)values[WatchReadV4.TargetNavY];
            }
            if (version >= WatchReadV3.Version)
            {
                frame.SlidePressed = values[WatchReadV3.SlidePressed] == 1;
                frame.JumpPressed = values[WatchReadV3.JumpPressed] == 1;
                frame.JumpHeld = values[WatchReadV3.JumpHeld] == 1;
            }
            else frame.Roll = values[WatchReadV1.Roll] == 1;
            if (version != WatchReadV1.Version)
            {
                frame.UseHeld = values[WatchReadV2.UseHeld] == 1;
                frame.NavEdge = (sbyte)values[WatchReadV2.NavEdge];
                frame.Pick = (byte)values[WatchReadV2.Pick];
            }
            return true;
        }

        static bool ValidLegacy(float[] slots, int count)
        {
            if (slots == null || slots.Length != count) return false;
            for (int i = 0; i < count; i++)
            {
                float v = slots[i];
                if (float.IsNaN(v) || float.IsInfinity(v)) return false;
                if (i < WatchReadV1.AimX && Math.Abs(v) > 1) return false;
                if (i >= WatchReadV1.Point && v != 0 && v != 1 &&
                    !(i == WatchReadV2.NavEdge && v == -1) &&
                    !(i == WatchReadV2.Pick && (v == 2 || v == 3))) return false;
            }
            float x = slots[WatchReadV1.AimX], y = slots[WatchReadV1.AimY];
            return slots[WatchReadV1.Point] == 1
                ? x >= 0 && x <= 640 && y >= 0 && y <= 360
                : Math.Abs(x) <= 1 && y == 0;
        }
    }
}
