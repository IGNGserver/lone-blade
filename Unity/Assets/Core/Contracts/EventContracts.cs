namespace Westward.Contracts
{
    public enum SimEventKind : byte
    {
        Shot, ShotHit, PerfectDodge, CounterHit, Damage, EnemyDied, ReloadDone,
        PropLit, PropBurst, RoomCleared, ExitReady, DraftOffered, RewardTaken,
        HealApplied, BossPhase, RunWon, RunLost, ProfileAward
    }

    // Extend the same ordered SimEvent stream without changing the V2 cue catalog's
    // closed enumeration. These typed constants work directly in switch (e.Kind).
    public static class Round2Events
    {
        // A = subject, B = target or subtype, C = activation (0 if none).
        public const SimEventKind Landed = (SimEventKind)18;            // actor, surface, impact speed
        public const SimEventKind MechanismChanged = (SimEventKind)19;  // mechanism, state, remaining ticks
        public const SimEventKind ObjectiveAdvanced = (SimEventKind)20; // objective, target, done
        public const SimEventKind ObjectiveDone = (SimEventKind)21;     // objective, kind, done
        public const SimEventKind DefenseSpent = (SimEventKind)22;      // actor, defense bit, absorbed
        public const SimEventKind PrecisionHit = (SimEventKind)23;      // actor, target, bonus
        // Round 3 events (24..29)
        public const SimEventKind MeleeSlash = (SimEventKind)24;          // actor, facing, activation, Value=hitCount, Flags bit0=counter
        public const SimEventKind LockedDoorTouched = (SimEventKind)25;   // actor, objective kind, remaining count
        public const SimEventKind TutorialStepChanged = (SimEventKind)26; // actor, step, target id
        public const SimEventKind DoubleJumped = (SimEventKind)27;        // actor, airJumpsRemaining, y
        public const SimEventKind TargetLockChanged = (SimEventKind)28;   // actor, targetId, manual(1)/auto(0)
        public const SimEventKind StatusChanged = (SimEventKind)29;       // actor, statusKind, stacks, Value=remainingTicks
    }

    public enum EntityKind : byte
    {
        None, Actor, Surface, Mechanism, Prop, Projectile, Objective, Pickup, Exit
    }

    // IDs are local to one room visit. The default reference means no entity.
    public struct EntityRef
    {
        public int RoomInstance;
        public EntityKind Kind;
        public int Id;
    }

    public struct SimEvent
    {
        public int Seq;          // 每 run 从 1 单调递增
        public int Tick;         // 60 Hz sim tick
        public SimEventKind Kind;
        public int A, B, C;      // V1/V2 meanings are unchanged. 0 means absent.
        public int Value;        // 伤害/数量/tier/剩余 tick
        public byte Flags;       // bit0 Counter, bit1 Fatal, bit2 CriticalPath
        public int RoomInstance;
        public EntityKind SubjectKind, TargetKind; // None if the corresponding A/B is a value
    }
}
