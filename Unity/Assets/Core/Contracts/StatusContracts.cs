namespace Westward.Contracts
{
    public enum StatusKind : byte
    {
        None = 0,
        WindStep = 1,          // Buff: +15% walk/depth speed, -10t slide cooldown
        BladeMomentum = 2,     // Buff: melee cleave restores ammo & reduces slide cooldown
        SharpEdge = 3,         // Buff: +2 melee damage per stack (up to 3 stacks)
        ArmorBreak = 4,        // Enemy Debuff: +25% incoming damage, shield penetration
        Bleed = 5,             // Enemy Debuff: periodic damage every 30 ticks
        FarSpreadPenalty = 6,  // Player Debuff: +12t reload penalty
        Heavy = 7,             // Player Passive Debuff: -12% walk speed, +12t slide cooldown
        Overheat = 8           // Player Debuff: +6t fire interval, +15% incoming damage (cleared by Slide)
    }

    public struct ActiveStatus
    {
        public StatusKind Kind;
        public int Stacks;
        public int RemainingTicks;
        public int Value;
    }

    public static class StatusBits
    {
        public const int WindStep = 1 << 0;
        public const int BladeMomentum = 1 << 1;
        public const int SharpEdge = 1 << 2;

        public const int ArmorBreak = 1 << 0;
        public const int Bleed = 1 << 1;
        public const int FarSpreadPenalty = 1 << 2;
        public const int Heavy = 1 << 3;
        public const int Overheat = 1 << 4;

        public static bool IsBuff(StatusKind kind) =>
            kind == StatusKind.WindStep || kind == StatusKind.BladeMomentum || kind == StatusKind.SharpEdge;

        public static bool IsDebuff(StatusKind kind) =>
            kind == StatusKind.ArmorBreak || kind == StatusKind.Bleed ||
            kind == StatusKind.FarSpreadPenalty || kind == StatusKind.Heavy || kind == StatusKind.Overheat;
    }
}
