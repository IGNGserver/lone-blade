namespace Westward.Contracts
{
    public enum SimEventKind : byte
    {
        Shot, ShotHit, PerfectDodge, CounterHit, Damage, EnemyDied, ReloadDone,
        PropLit, PropBurst, RoomCleared, ExitReady, DraftOffered, RewardTaken,
        HealApplied, BossPhase, RunWon, RunLost, ProfileAward
    }

    public struct SimEvent
    {
        public int Seq;          // 每 run 从 1 单调递增
        public int Tick;         // 60 Hz sim tick
        public SimEventKind Kind;
        public int A, B, C;      // 语义见下表；无值用 0
        public int Value;        // 伤害/数量/tier/剩余 tick
        public byte Flags;       // bit0 Counter, bit1 Fatal, bit2 CriticalPath
    }
}
