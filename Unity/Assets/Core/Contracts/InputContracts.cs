namespace Westward.Contracts
{
    public static class SimTime
    {
        public const int Hz = 60, MaxCatchUpTicks = 5, RollExitBufferTicks = 6;
    }

    public struct InputFrame
    {
        public float X, Y, AimX, AimY;      // Y moves in Z. Aim is a screen point, or signed AimX without Point.
        public bool Point, Fire, Use, Roll, Pause, Interrupt, UseHeld;
        public sbyte NavEdge;               // 仅按下沿：-1 / 0 / +1
        public byte Pick;                   // 0 无；1..3 直接选牌
        // V3 only. A quick tap can be pressed but no longer held. Roll stays V1/V2.
        public bool SlidePressed, JumpPressed, JumpHeld;
        // V4 only. Directional manual target switching edge (-1 / 0 / +1).
        public sbyte TargetNavX, TargetNavY;
    }

    public interface IInputSource
    {
        bool TryRead(out InputFrame frame);
    }

    public enum InputPriority
    {
        Interrupt = 0, Pause = 1, Menu = 2, Exit = 3, Roll = 4, Shot = 5, Reload = 6
    }

    public struct TickInput
    {
        public float X, Y, AimX, AimY;
        public bool Point, FireHeld, UsePressed, UseHeld, RollPressed, PausePressed, Interrupt;
        public bool RollExitBuffered;
        public sbyte NavEdge;
        public byte Pick;
        public bool SlidePressed, JumpPressed, JumpHeld, UseReleased;
        public sbyte TargetNavX, TargetNavY;
    }

    // M6 owns sampling and edges. Sim owns legality, action priority and grace periods.
    public interface IInputLatch
    {
        void Push(in InputFrame raw, bool focusLost); // 每显示帧一次
        void SetRollRemaining(int ticks);             // 每个 sim tick 后写；0 表示未翻滚
        void EnterOverlay();                          // 暂停/菜单/选牌：清 held/edges/累加器
        void LeaveOverlay();                          // 恢复后必须先回到 neutral，旧按住不穿透
        bool TryTick(int simTick, bool overlay, out TickInput input); // 最多 1 tick；FIFO
    }

    public static class WatchReadV2
    {
        public const int Count = 13, Version = 2;
        public const int X = 0, Y = 1, AimX = 2, AimY = 3, Point = 4, Fire = 5, Use = 6,
            Roll = 7, Pause = 8, Interrupt = 9, UseHeld = 10, NavEdge = 11, Pick = 12;
    }

    public static class WatchReadV1
    {
        public const int Count = 10, Version = 1;
        public const int X = 0, Y = 1, AimX = 2, AimY = 3, Point = 4, Fire = 5, Use = 6,
            Roll = 7, Pause = 8, Interrupt = 9;
    }

    public static class WatchReadV3
    {
        public const int Count = 15, Version = 3;
        public const int X = 0, Y = 1, AimX = 2, AimY = 3, Point = 4, Fire = 5, Use = 6,
            SlidePressed = 7, Pause = 8, Interrupt = 9, UseHeld = 10, NavEdge = 11, Pick = 12,
            JumpPressed = 13, JumpHeld = 14;

        // Check the entire packet before M6 decodes any edge. Never sample to detect a version.
        public static bool Valid(float[] slots)
        {
            if (slots == null || slots.Length != Count) return false;
            for (int i = 0; i < Count; i++)
            {
                float v = slots[i];
                if (float.IsNaN(v) || float.IsInfinity(v)) return false;
                if (i < AimX && (v < -1 || v > 1)) return false;
                if (i >= Point && v != 0 && v != 1 &&
                    !(i == NavEdge && v == -1) && !(i == Pick && (v == 2 || v == 3))) return false;
            }
            return slots[Point] == 1
                ? slots[AimX] >= 0 && slots[AimX] <= 640 && slots[AimY] >= 0 && slots[AimY] <= 360
                : slots[AimX] >= -1 && slots[AimX] <= 1 && slots[AimY] == 0;
        }
    }

    public static class WatchReadV4
    {
        public const int Count = 17, Version = 4;
        public const int X = 0, Y = 1, AimX = 2, AimY = 3, Point = 4, Fire = 5, Use = 6,
            SlidePressed = 7, Pause = 8, Interrupt = 9, UseHeld = 10, NavEdge = 11, Pick = 12,
            JumpPressed = 13, JumpHeld = 14, TargetNavX = 15, TargetNavY = 16;

        // Check the entire packet before M6 decodes any edge. Never sample to detect a version.
        public static bool Valid(float[] slots)
        {
            if (slots == null || slots.Length != Count) return false;
            for (int i = 0; i < Count; i++)
            {
                float v = slots[i];
                if (float.IsNaN(v) || float.IsInfinity(v)) return false;
                if (i < AimX && (v < -1 || v > 1)) return false;
                if (i >= Point && v != 0 && v != 1 &&
                    !((i == NavEdge || i == TargetNavX || i == TargetNavY) && v == -1) &&
                    !(i == Pick && (v == 2 || v == 3))) return false;
            }
            return slots[Point] == 1
                ? slots[AimX] >= 0 && slots[AimX] <= 640 && slots[AimY] >= 0 && slots[AimY] <= 360
                : slots[AimX] >= -1 && slots[AimX] <= 1 && slots[AimY] == 0;
        }
    }
}
