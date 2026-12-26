#if M4M5_INTEGRATION
using System;
using System.Linq;
using Westward.Contracts;
using Westward.Content;
using Westward.Sim;

static partial class Round2Checks
{
    static CompiledRules v4;
    const int Seed4 = 20261222;

    static CompiledRules Round3Rules()
    {
#if ROUND3_CONTENT
        return new RulesCompiler().Compile(CampaignRules.CreateRound3());
#else
        // Isolated cs:53 fixture. Use the actual V3 planner until M1M2 lands.
        var dto = new GameRulesV4 {
            Start = rules.Start, Enemies = rules.Enemies, Rooms = rules.Rooms, Round2 = rules.Round2,
            Rewards = rules.Rewards, Heal = rules.Heal, TierRecoveryPct = rules.TierRecoveryPct,
            Weapons = new[] {
                rules.Weapons.Single(w => w.Id == 1),
                new WeaponDef { Id = 2, Damage = 13, FarDamage = 8, NearX = 100,
                    FireIntervalTicks = 17, ManualReloadTicks = 63, EmptyReloadTicks = 90 },
                new WeaponDef { Id = 3, Damage = 15, FarDamage = 11, NearX = 160,
                    FireIntervalTicks = 23, ManualReloadTicks = 78, EmptyReloadTicks = 112 }
            },
            Round3 = new Round3Book { Weapons = new[] {
                new WeaponSpecV4 { WeaponId = 1, Capacity = 5, MeleeRange = 46, MeleeDamage = 12,
                    MeleeIntervalTicks = 16, MoveSpeedPct = 100 },
                new WeaponSpecV4 { WeaponId = 2, Capacity = 5, MeleeRange = 50, MeleeDamage = 15,
                    MeleeIntervalTicks = 15, MoveSpeedPct = 100, BuffKind = StatusKind.WindStep,
                    DebuffKind = StatusKind.FarSpreadPenalty, BuffDurationTicks = 150, DebuffDurationTicks = 90 },
                new WeaponSpecV4 { WeaponId = 3, Capacity = 4, MeleeRange = 54, MeleeDamage = 18,
                    MeleeIntervalTicks = 18, MoveSpeedPct = 88, SlideCooldownDelta = 12, OverheatThreshold = 4,
                    BuffKind = StatusKind.ArmorBreak, DebuffKind = StatusKind.Overheat,
                    BuffDurationTicks = 180, DebuffDurationTicks = 90 }
            } }
        };
        return new CompiledRules(dto);
#endif
    }

    static CombatSim V4(int weapon = 1, int room = 10, RunSaveSlot slot = null)
    {
        var unlocks = new[] { 2, 3, 9, 10 };
        var rewards = new RunRewards(v4, Seed4, weapon, unlocks);
#if ROUND3_CONTENT
        var planner = new Round2Planner(v4, Seed4);
        if (slot != null) rewards = new RunRewards(v4, slot, unlocks);
#else
        var planner = new Round2Planner(rules, Seed4);
#endif
        var setup = new Round2Setup(planner, new Ledger(rewards, weapon),
            RouteProof.TryTraverse, CampaignRules.Reinforcements, CampaignRules.ThreatCost,
            CampaignRules.ProgressSupply, id => SeedStream.For(Seed4, 0, 0, id, StreamId.Director).Index);
        var s = new CombatSim(v4, Seed4, round2: setup);
        if (slot != null) s.Restore(slot);
        else if (room != 1) s.Arena(room);
        return s;
    }

    static void Locks()
    {
        var s = V4();
        s.Stand(150, 0);
        var far = s.Add(EnemyKind.Gunner, 550, 0, floor: 99);
        var close = s.Add(EnemyKind.Gunner, 122, 5);
        var w = s.Frame.World;
        s.Step(default);
        Check(w.Aim.Target.Id == close.Id && w.Aim.Mode == AimMode.Melee, "V4 behind vs far lane");
        s.Step(Shoot);
        Check(s.Hero.Facing == -1 && s.Ammo == 5 && close.Hp == 18, "V4 reverse slash");
        s.Step(new TickInput { TargetNavX = 1 });
        Check(w.Aim.ManualLock && w.Aim.Target.Id == far.Id && w.Aim.Mode == AimMode.Melee,
            "V4 manual lock persists across automatic cleave");
        s.Step(Point(w.Bodies[1]));
        Check(far.Hp == 19 && s.Ammo == 4, "V4 distant pointer overrides sword");

        s = V4();
        s.Stand(150, 0);
        var mid = s.Add(EnemyKind.Gunner, 240, 0);
        var high = s.Add(EnemyKind.Gunner, 240, -12);
        var right = s.Add(EnemyKind.Gunner, 370, 0);
        w = s.Frame.World;
        s.Step(default);
        Check(w.Aim.Target.Id == mid.Id, "V4 initial anchor");
        void Switch(int x, int y, Actor target)
        {
            s.Step(new TickInput { TargetNavX = (sbyte)x, TargetNavY = (sbyte)y });
            Check(w.Aim.ManualLock && w.Aim.Target.Id == target.Id && s.Hero.Foot.X == 150 * P &&
                s.Hero.Foot.Z == 0, $"V4 nav {x}/{y} got {w.Aim.Target.Id}");
        }
        Switch(0, -1, high);
        Switch(0, 1, mid);
        Switch(1, 0, right);
        Switch(-1, 0, mid);
        s.Step(new TickInput { UseHeld = true });
        Check(!w.Aim.ManualLock, "V4 prop override");
        mid.Hp = 1;
        s.Step(new TickInput { X = 1, FireHeld = true });
        Check(mid.Hp == 0 && !w.Aim.ManualLock && w.Aim.Target.Id == high.Id &&
            s.Events.Last(e => e.Kind == Round2Events.TargetLockChanged).B == high.Id, "V4 gun fallback");
        s = V4();
        s.Stand(180);
        var a = s.Add(EnemyKind.Axe, 265);
        var b = s.Add(EnemyKind.Axe, 320);
        s.Step(default);
        b.Body.Foot.X = 238 * P;
        s.Step(default);
        Check(s.Frame.World.Aim.Target.Id == b.Id, "V4 break stale sticky");
        s.ArmCounter(a);
        s.Step(default);
        Check(s.Frame.World.Aim.Target.Id == a.Id, "V4 counter priority");
        b.Body.Foot.X = 207 * P;
        s.Step(default);
        Check(s.Frame.World.Aim.Target.Id == b.Id, "V4 urgent counter override");
        s = V4();
        s.Stand(150);
        a = s.Add(EnemyKind.Axe, 230);
        b = s.Add(EnemyKind.Axe, 310);
        s.Step(new TickInput { TargetNavX = 1 });
        s.Lifted(b, -70);
        s.Step(default);
        Check(b.Hp == 0 && !s.Frame.World.Aim.ManualLock && s.Frame.World.Aim.Target.Id == a.Id,
            "V4 pit death fallback");
        Console.WriteLine("PASS V4 proximity, reverse, sticky, counter, four screen directions, pointer and death fallback");
    }

    static void Cleave()
    {
        var s = V4();
        s.Stand(180, 0);
        var a = s.Add(EnemyKind.Axe, 205, 0);
        var b = s.Add(EnemyKind.Axe, 220, 10);
        var miss = s.Add(EnemyKind.Axe, 220, 12);
        var back = s.Add(EnemyKind.Axe, 160, 0);
        s.EmptyGun();
        s.Step(new TickInput { TargetNavX = 1, FireHeld = true });
        Check(a.Hp == 28 && b.Hp == 28 && miss.Hp == 40 && back.Hp == 40 &&
            s.Ammo == 0 && s.ReloadTicks == 89 && s.MeleeCooldownTicks == 16 &&
            s.Events.Single(e => e.Kind == Round2Events.MeleeSlash).Value == 2, "V4 empty gun cleave");
        Steps(s, 15, Shoot);
        Check(Count(s, Round2Events.MeleeSlash) == 1 && Count(s, SimEventKind.Shot) == 0, "V4 cooldown");
        s.ArmCounter(a);
        s.Step(Shoot);
        Check(a.Hp == 4 && b.Hp == 4 && s.Counters == 1 && s.Ammo == 2 &&
            Count(s, SimEventKind.CounterHit) == 2, "V4 counter cleave and belt");
        s = V4(room: 2);
        s.Stand(185);
        a = s.Add(EnemyKind.Gunner, 206);
        s.Step(new TickInput { UseHeld = true, FireHeld = true });
        Check(s.Ammo == 4 && a.Hp == 30 && s.Frame.World.Aim.Target.Kind == EntityKind.Prop &&
            Count(s, Round2Events.MeleeSlash) == 0, "V4 E + F lock prop");
        s = V4();
        s.Stand(200);
        a = s.Add(EnemyKind.Shield, 222);
        int hp = a.Hp;
        s.Step(Shoot);
        Check(a.Hp == hp - 9 && a.Recovery == s.Frame.Tick + 6, "V4 shield stagger");
        s = V4();
        s.Stand(150);
        a = s.Add(EnemyKind.Axe, 172);
        b = s.Add(EnemyKind.Axe, 190);
        s.Step(new TickInput { TargetNavX = 1 });
        b.Hp = 1;
        s.Step(Shoot);
        Check(b.Hp == 0 && !s.Frame.World.Aim.ManualLock && s.Frame.World.Aim.Target.Id == a.Id,
            "V4 melee death fallback");
        Console.WriteLine("PASS V4 cleave, reload, cooldown, gold, shield and prop exclusion");
    }

    static void TutorialAndSave()
    {
        var s = V4(room: 1);
        var w = s.Frame.World;
        Check(w.TutorialStep == 1 && w.TutorialTarget.X == 164 * P, "V4 first lantern");
        s.SetTutorialEnabled(false);
        Check(w.TutorialStep == 0, "V4 tutorial disabled");
        s.Stand(600, support: 99);
        s.Step(default);
        s.Step(Tap);
        Check(w.Interaction.Kind == InteractionKind.LockedDoor && w.TutorialTarget.X == 380 * P &&
            Count(s, Round2Events.LockedDoorTouched) == 2, "V4 locked feedback on approach and press");
        s.SetTutorialEnabled(true);
        s.Stand(164);
        s.Step(Tap);
        s.Stand(240);
        s.Step(default);
        Check(w.TutorialStep == 2 && w.TutorialTarget.X == 288 * P, "V4 gap");
        s.Stand(380, -2, support: 11);
        s.Step(default);
        Check(w.TutorialStep == 3, "V4 second lantern");
        s.Step(Tap);
        Check(w.TutorialStep == 4 && s.Frame.Exit.State == ExitState.Ready, "V4 unlocked");
        s.Stand(600, support: 99);
        s.Step(Tap);
        var slot = s.ExportSave();
        Check(slot.Valid() && slot.phase == (int)RunPhase.Draft, "V4 export draft");
        var restored = V4(slot: slot);
        slot.draftOffer[0] = 0;
        Check(restored.Cards.SequenceEqual(s.Cards) && restored.Frame.Phase == RunPhase.Draft, "V4 draft restore");
        restored.Step(new TickInput { Pick = 1 });
        Check(restored.Frame.Room == 2 && restored.TutorialStep == 5, "V4 draft to lock guide");
        Console.WriteLine("PASS V4 tutorial, locked door feedback, draft checkpoint and next room");
    }

    static void WeaponEffects()
    {
        var s = V4(2);
        s.Stand(150);
        var target = s.Add(EnemyKind.Axe, 310);
        s.Ready(200);
        Steps(s, 18, Shoot);
        Check(target.Hp == 24 && s.Ammo == 3 && s.ActiveDebuffs == StatusBits.FarSpreadPenalty,
            "V4 short gun far pair");
        s.Step(Tap);
        Check(s.ReloadTicks == 75, "V4 short gun reload penalty");
        target.Body.Foot.X = 180 * P;
        target.Hp = 10;
        s.Step(Shoot);
        Check(target.Hp == 0 && s.ActiveBuffs == StatusBits.WindStep &&
            s.Status(1, StatusKind.WindStep).RemainingTicks == 150, "V4 WindStep");
        s.Step(Slide);
        Check(s.CooldownTicks == v4.Start.RollCooldownTicks - 10 &&
            s.Hero.Spec.WalkPixelsPerSecond == v4.Start.WalkSpeed * 115 / 100, "V4 WindStep speed");
        Steps(s, 149);
        Check(s.ActiveBuffs == 0 && s.ActiveDebuffs == 0 &&
            s.Hero.Spec.WalkPixelsPerSecond == v4.Start.WalkSpeed, "V4 expiry");

        s = V4(3);
        s.Stand(150);
        target = s.Add(EnemyKind.Axe, 250);
        s.Ready(200);
        target.Hp = 200;
        s.Step(Shoot);
        Check(s.Ammo == 3 && target.Hp == 185 && s.MagazineCapacity == 4 &&
            s.Status(target.Id, StatusKind.ArmorBreak).RemainingTicks == 180 &&
            s.Hero.Spec.WalkPixelsPerSecond == v4.Start.WalkSpeed * 88 / 100, "V4 heavy armor break");
        Steps(s, 23, Shoot);
        Check(target.Hp == 166 && s.Ammo == 2, "V4 armor bonus");
        Steps(s, 46, Shoot);
        Check(s.Ammo == 0 && s.ReloadTicks == 112 && s.Status(1, StatusKind.Overheat).RemainingTicks == 90,
            "V4 fourth shot heat");
        s.AddSharpEdge();
        s.AddSharpEdge();
        var slot = s.ExportSave();
        var restored = V4(3, slot: slot);
        Check(slot.Valid() && restored.RoomTicks == 0 && restored.Frame.Room == 10 &&
            restored.Frame.Tick == 70 && restored.Ammo == 0 && restored.ReloadTicks == 112 &&
            restored.Status(1, StatusKind.SharpEdge).Stacks == 2 &&
            restored.Status(1, StatusKind.Overheat).RemainingTicks == 90, "V4 combat checkpoint");
        var hud = new int[HudSlotsV4.Count];
        var meta = new WatchMetaV4();
        s.WriteHudV4(hud);
        s.WriteMetaV4(meta);
        Check(hud[35] == (StatusBits.Heavy | StatusBits.ArmorBreak | StatusBits.Overheat) &&
            hud[34] == StatusBits.SharpEdge && meta.buffs.Single().stacks == 2 &&
            meta.debuffs.Length == 3 && meta.lockedTargetId == target.Id, "V4 HUD masks and metadata");
        s.Step(Slide);
        Check(s.CooldownTicks == v4.Start.RollCooldownTicks + 12 &&
            (s.ActiveDebuffs & StatusBits.Overheat) == 0, "V4 slide cool");

        s = V4(3);
        s.Stand(150);
        s.EmptyGun();
        s.DelaySlide(60);
        s.Add(EnemyKind.Axe, 170);
        s.Add(EnemyKind.Axe, 185);
        s.Step(Shoot);
        s.WriteHudV4(hud);
        Check(s.Ammo == 2 && s.CooldownTicks == 43 && s.ActiveBuffs == StatusBits.BladeMomentum &&
            hud[33] == HudSlotsV4.PackMeleeState(true, 18), "V4 per-hit momentum");

        s = V4();
        s.Stand(150);
        target = s.Add(EnemyKind.Axe, 230);
        s.Ready(200);
        s.ApplyBleed(target.Entity);
        Steps(s, 29);
        Check(target.Hp == 40, "V4 bleed delay");
        Steps(s, 91);
        Check(target.Hp == 32 && s.ActiveDebuffs == 0, "V4 four bleed pulses");
        Console.WriteLine("PASS V4 WindStep, FarSpread, Heavy, Momentum, ArmorBreak, Overheat, Slide, Bleed, HUD and restore");
    }

    static void Replay4()
    {
        var trace = new ulong[181];
        foreach (var hz in new[] { 60, 30, 120 })
        {
            var s = V4(3);
            s.Stand(150);
            s.Add(EnemyKind.Axe, 190).Hp = 300;
            s.Add(EnemyKind.Axe, 280).Hp = 300;
            s.Ready(300);
            void Compare()
            {
                var hash = Summary(s) ^ (ulong)s.ActiveBuffs << 40 ^ (ulong)s.ActiveDebuffs << 48 ^
                    (s.Frame.World.Aim.ManualLock ? 1UL : 0UL);
                if (hz == 60) trace[s.Frame.Tick] = hash;
                else Check(trace[s.Frame.Tick] == hash, "V4 replay mismatch " + Where(s));
                s.ClearEvents();
            }
            TickInput Input(int t)
            {
                Compare();
                return new TickInput { FireHeld = true, TargetNavX = (sbyte)(t == 12 ? 1 : t == 55 ? -1 : 0),
                    SlidePressed = t == 75, JumpPressed = t == 102 || t == 120, JumpHeld = t >= 102 };
            }
            for (int i = 0; i < 3 * hz; i++) s.Advance(1d / hz, Input);
            Check(s.Frame.Tick == 180, "V4 tick count");
            Compare();
        }
        var arena = V4(3);
        arena.Stand(150);
        arena.Add(EnemyKind.Axe, 185).Hp = 100000;
        arena.Ready(5000);
        arena.SuppressDamage();
        var hud = new int[HudSlotsV4.Count];
        long start = 0;
        for (int i = 0; i < 2048; i++)
        {
            if (i == 1024) start = GC.GetAllocatedBytesForCurrentThread();
            arena.Step(Shoot);
            arena.WriteHudV4(hud);
            arena.ClearEvents();
        }
        long bytes = GC.GetAllocatedBytesForCurrentThread() - start;
        Check(bytes == 0, $"V4 allocated {bytes} bytes");
        Console.WriteLine("PASS V4 tick-by-tick combat replay at 30/60/120 Hz and 1024 allocation-free combat ticks");
    }

#if ROUND3_CONTENT
    static void Aerial()
    {
        var s = V4(room: 5);
        var at = s.Blueprint.Anchors.Single(a => a.Id == 30);
        Check(at.Foot.Y == 78 * P, "V4 high token");
        s.Stand(at.Foot.X / P);
        for (int t = 0; t < 60; t++)
            s.Step(new TickInput { JumpHeld = true, JumpPressed = t == 0 || t == 18 });
        Check(s.Hero.Body.SupportId == at.SurfaceId && s.Frame.World.Objective.Done == 1 &&
            Count(s, Round2Events.DoubleJumped) == 1 && s.Frame.World.Camera.Lift == 10 * P &&
            s.Hero.Y == 306 - 4 - 78 + 10, "V4 double jump to token " + Where(s));
        Console.WriteLine("PASS V4 M1M2 Room 5 double jump, 78px token, camera and event");

        s = V4(room: 1);
        foreach (var input in Pilot(s))
        {
            s.Step(input);
            if (s.Frame.Room == 4 && s.Frame.Phase == RunPhase.Draft)
            {
                var slot = s.ExportSave();
                var resumed = V4(slot: slot);
                Check(resumed.Cards.SequenceEqual(s.Cards) && resumed.Seals == 1 &&
                    resumed.ExportSave().ranks.SequenceEqual(slot.ranks) &&
                    resumed.ExportSave().relics.SequenceEqual(slot.relics), "V4 Room 4 ledger mismatch");
                resumed.Step(new TickInput { Pick = Choose(s) });
                Check(resumed.Frame.Room == 5 && resumed.Frame.Phase == RunPhase.Combat,
                    "V4 restored draft to Room 5");
            }
            s.ClearEvents();
        }
        Check(s.Frame.Phase == RunPhase.Won && s.Seals == 5, "V4 full campaign");
        Console.WriteLine("PASS V4 M1M2 public inputs, Room 4 ledger and 12-room campaign");
    }
#endif

    internal static void Round3()
    {
        v4 = Round3Rules();
        Locks();
        Cleave();
        TutorialAndSave();
        WeaponEffects();
        Replay4();
#if ROUND3_CONTENT
        Aerial();
#endif
    }
}
#endif
