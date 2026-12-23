namespace Westward.Contracts
{
    public static class SimTime
    {
        public const int Hz = 60, MaxCatchUpTicks = 5, RollExitBufferTicks = 6;
    }

    public struct InputFrame
    {
        public float X, Y, AimX, AimY;      // X/Y 移动 [-1,1]；Aim 是 640×360 指针坐标，无效时 0
        public bool Point, Fire, Use, Roll, Pause, Interrupt, UseHeld;
        public sbyte NavEdge;               // 仅按下沿：-1 / 0 / +1
        public byte Pick;                   // 0 无；1..3 直接选牌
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
    }

    // M4 在 Core/Input 实现 sealed class InputLatch : IInputLatch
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
}
