using System;
using System.Linq;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.Json.Serialization;
using Westward.Contracts;
using H4 = Westward.Contracts.HudSlotsV4;
using I4 = Westward.Contracts.WatchReadV4;

// Gate A Round 3 checks: verifies frozen V4 contracts alongside V1/V2/V3 compatibility.
static class Round3Checks
{
    static readonly JsonSerializerOptions Json = new JsonSerializerOptions {
        IncludeFields = true, UnmappedMemberHandling = JsonUnmappedMemberHandling.Disallow,
        Converters = { new JsonStringEnumConverter() }
    };

    static void Check(bool ok, string detail)
    {
        if (!ok) throw new System.IO.InvalidDataException("Gate A R3: " + detail);
    }

    public static void Run()
    {
        BridgeV4();
        InputsV4();
        HudV4();
        SpatialAndWorld();
        EventsAndStatuses();
        RulesV4();
        SavesV1();
        Console.WriteLine("PASS Gate A R3: V4 17/36 bridge, WatchMetaV4, double-jump, melee/lock/tutorial, statuses, WeaponSpecV4, gufeng.saves.v1");
    }

    static void BridgeV4()
    {
        Check(GameEntry.Round3Revision == 4 && GameEntry.Select(false, 4) == CampaignMode.Round3, "Round3 entry");
        Check(GameEntry.Bridge(CampaignMode.Round3) == I4.Version, "Round3 bridge");
        var v1 = new int[HudSlotsV1.Count];
        var v2 = new HudModel(HudSlots.Version).Slots;
        var v3 = new HudModel(HudSlotsV3.Version).Slots;
        var v4 = new HudModel(H4.Version);
        Array.Fill(v4.Slots, 77);
        v4.Clear();
        Check(v4.Slots.Length == H4.Count && v4.Slots.Select((v, i) =>
            v == (i == H4.Ver ? H4.Version : i == HudSlots.Selection ? -1 : 0)).All(b => b), "V4 clear");

        var inputs = new[] { WatchReadV1.Count, WatchReadV2.Count, WatchReadV3.Count, I4.Count };
        var huds = new[] { v1, v2, v3, v4.Slots };
        for (int v = 1; v <= 4; v++)
            for (int i = 0; i < 4; i++)
                for (int j = 0; j < 4; j++)
                    Check(GameEntry.Matches(v, inputs[i], huds[j]) == (v == i + 1 && i == j), $"bridge V{v}/{i}/{j}");
        v4.Slots[0] = 3;
        Check(!GameEntry.Matches(4, 17, v4.Slots) && !GameEntry.Matches(4, 16, new HudModel(4).Slots), "V4 tag/length guard");
    }

    static void InputsV4()
    {
        int[] indices = {
            I4.X, I4.Y, I4.AimX, I4.AimY, I4.Point, I4.Fire, I4.Use, I4.SlidePressed, I4.Pause,
            I4.Interrupt, I4.UseHeld, I4.NavEdge, I4.Pick, I4.JumpPressed, I4.JumpHeld, I4.TargetNavX, I4.TargetNavY
        };
        Check(indices.SequenceEqual(Enumerable.Range(0, I4.Count)) && I4.Count == 17 && I4.Version == 4, "V4 input slots");
        Check(!I4.Valid(null) && !I4.Valid(new float[15]) && !I4.Valid(new float[18]), "V4 length guard");

        var valid = new float[I4.Count];
        valid[I4.TargetNavX] = -1;
        valid[I4.TargetNavY] = 1;
        valid[I4.Point] = 1;
        valid[I4.AimX] = 320;
        valid[I4.AimY] = 180;
        Check(I4.Valid(valid), "V4 valid arrow + pointer");

        foreach (var (idx, val) in new[] { (I4.TargetNavX, 2f), (I4.TargetNavY, -2f), (I4.TargetNavX, 0.5f), (I4.Y, float.NaN) })
        {
            var bad = new float[I4.Count];
            bad[idx] = val;
            Check(!I4.Valid(bad), $"V4 invalid slot {idx}={val}");
        }
    }

    static void HudV4()
    {
        Check((int)WirePhase.Settings == 7 && (int)WirePhase.SaveLoad == 8, "new WirePhase ordinals");
        int[] indices = {
            H4.Objective, H4.Done, H4.Required, H4.RemainingTicks, H4.ObjectiveFlags, H4.Interaction,
            H4.Defenses, H4.Combo, H4.ComboTicks, H4.FeedbackSeq, H4.Feedback, H4.Run,
            H4.LockState, H4.MeleeReady, H4.ActiveBuffs, H4.ActiveDebuffs
        };
        Check(indices.SequenceEqual(Enumerable.Range(20, 16)) && H4.SlideCooldown == 10, "V4 HUD slots");

        int packedLock = H4.PackLockState(42, manual: true, melee: true);
        Check(H4.UnpackLockTarget(packedLock) == 42 && H4.IsManualLock(packedLock) && H4.IsMeleeLock(packedLock), "lock bitpack");
        Check(H4.PackLockState(0, true, false) == 0, "empty lock target");

        int packedMelee = H4.PackMeleeState(inRange: true, cooldownTicks: 11);
        Check(H4.IsMeleeInRange(packedMelee) && H4.MeleeCooldown(packedMelee) == 11, "melee bitpack");

        var meta = new WatchMetaV4 {
            rev = 1, run = 2, room = 3, weapon = 3, bestRoom = 6, clearedTier = 0, cause = -1,
            roomKey = "room.3", ranks = new[] { 1, 0, 2, 0 }, relics = new[] { 9 },
            best = new[] { 45000, 0, 0 }, unlocked = new[] { 2, 3, 9 },
            settings = new WatchMetaV3.Options { mute = false, reducedFlash = true, noShake = false },
            result = new WatchMetaV3.Result { timeTicks = 1200, counters = 4, kills = 12, seals = 2 },
            titleCursor = 1, hasSave = true, tutorialStep = 3, lockedTargetId = 42,
            manualLock = true, tutorialEnabled = true, lang = "zh", settingsReturnPhase = 0,
            saveSlots = new[] { new SaveSlotMeta { slotId = 0, occupied = true, room = 3, tier = 0, weaponId = 3, hp = 85, maxHp = 100, elapsedTicks = 1200, phase = 1, savedAtUnix = 1798214400 } },
            buffs = new[] { new StatusMeta { kind = (int)StatusKind.BladeMomentum, stacks = 1, remainingTicks = 90 } },
            debuffs = new[] { new StatusMeta { kind = (int)StatusKind.Heavy, stacks = 1, remainingTicks = 0 } }
        };
        var node = JsonSerializer.SerializeToNode(meta, Json);
        var back = node.Deserialize<WatchMetaV4>(Json);
        Check(JsonNode.DeepEquals(node, JsonSerializer.SerializeToNode(back, Json)), "WatchMetaV4 round-trip");
    }

    static void SpatialAndWorld()
    {
        var r2 = MotionSpec.Player;
        var r3 = MotionSpec.PlayerRound3;
        Check(r2.MaxAirJumps == 0 && r2.DoubleJumpSpeed == 0 && r3.MaxAirJumps == 1 && r3.DoubleJumpSpeed == 1408, "MotionSpec R2/R3");
        Check((int)Contacts.AirJumped == 64 && (int)AimMode.Melee == 7 &&
              (int)InteractionKind.LockedDoor == 7 && (int)TravelKind.DoubleJump == 7, "enum extensions");
        var aim = new AimSolution { Mode = AimMode.Melee, ManualLock = true };
        var body = new BodyState { AirJumpsRemaining = 1 };
        var world = new WorldFrame { TutorialStep = 2, TutorialTarget = new WorldPoint { X = 380 * WorldUnits.Pixel } };
        Check(aim.ManualLock && body.AirJumpsRemaining == 1 && world.TutorialStep == 2 &&
              world.TutorialTarget.X == 380 * WorldUnits.Pixel, "World/Spatial fields");
    }

    static void EventsAndStatuses()
    {
        Check((int)Round2Events.MeleeSlash == 24 &&
              (int)Round2Events.LockedDoorTouched == 25 &&
              (int)Round2Events.TutorialStepChanged == 26 &&
              (int)Round2Events.DoubleJumped == 27 &&
              (int)Round2Events.TargetLockChanged == 28 &&
              (int)Round2Events.StatusChanged == 29, "Round3 event IDs 24..29");
        Check(StatusBits.IsBuff(StatusKind.WindStep) && StatusBits.IsBuff(StatusKind.BladeMomentum) &&
              StatusBits.IsBuff(StatusKind.SharpEdge) && !StatusBits.IsDebuff(StatusKind.WindStep), "buff classification");
        Check(StatusBits.IsDebuff(StatusKind.ArmorBreak) && StatusBits.IsDebuff(StatusKind.Bleed) &&
              StatusBits.IsDebuff(StatusKind.FarSpreadPenalty) && StatusBits.IsDebuff(StatusKind.Heavy) &&
              StatusBits.IsDebuff(StatusKind.Overheat) && !StatusBits.IsBuff(StatusKind.Overheat), "debuff classification");
        var st = new ActiveStatus { Kind = StatusKind.SharpEdge, Stacks = 2, RemainingTicks = 120, Value = 4 };
        Check(st.Kind == StatusKind.SharpEdge && st.Stacks == 2, "ActiveStatus struct");
    }

    static void RulesV4()
    {
        try { _ = new CompiledRules(new GameRulesV4 { Round2 = null, Round3 = new Round3Book() }); throw new Exception("accepted V4 without Round2"); }
        catch (ArgumentException) { }
        try { _ = new CompiledRules(new GameRulesV4 { Round2 = new Round2Book(), Round3 = null }); throw new Exception("accepted V4 without Round3"); }
        catch (ArgumentException) { }

        var g4 = new GameRulesV4 {
            Round2 = new Round2Book(),
            Round3 = new Round3Book {
                Weapons = new[] {
                    new WeaponSpecV4 {
                        WeaponId = 3, Capacity = 4, MeleeDamage = 18, MeleeRange = 54, MeleeIntervalTicks = 18,
                        MoveSpeedPct = 88, SlideCooldownDelta = 12, OverheatThreshold = 4,
                        BuffKind = StatusKind.ArmorBreak, DebuffKind = StatusKind.Overheat,
                        BuffDurationTicks = 180, DebuffDurationTicks = 90
                    }
                }
            }
        };
        var compiled = new CompiledRules(g4);
        Check(compiled.Revision == 4 && compiled.Round3.Weapons[0].WeaponId == 3 &&
              compiled.Round3.Weapons[0].BuffKind == StatusKind.ArmorBreak &&
              compiled.Round3.Weapons[0].DebuffKind == StatusKind.Overheat, "CompiledRules V4");
    }

    static void SavesV1()
    {
        Check(RunSaveCatalog.StorageKey == "gufeng.saves.v1" && RunSaveCatalog.TotalSlots == 4 &&
              RunSaveCatalog.AutoSlot == 0 && RunSaveCatalog.ManualSlotCount == 3, "save constants");
        var cat = RunSaveCatalog.CreateEmpty();
        Check(cat.Valid() && cat.slots.All(s => !s.occupied), "empty catalog");

        cat.slots[1] = new RunSaveSlot {
            slotId = 1, occupied = true, savedAtUnix = 1798214400, room = 5, tier = 1,
            seed = 20261226, weaponId = 3, phase = (int)RunPhase.Draft,
            hp = 72, maxHp = 110, ammo = 4, kills = 21, counters = 6, sealsEarned = 1,
            elapsedTicks = 4800, tutorialStep = 5, awardMask = 1,
            ranks = new[] { 1, 2, 0, 1 }, relics = new[] { 9, 10 },
            instantReload = true, ward = true, draftOffer = new[] { 1, 2, 11 },
            overheatTicks = 30, sharpStacks = 2, windStepTicks = 0,
            farSpreadCount = 0, farSpreadPenaltyTicks = 0, bladeMomentumTicks = 60
        };
        Check(cat.Valid(), "valid populated save slot");

        var serialized = JsonSerializer.Serialize(cat, Json);
        var roundtrip = JsonSerializer.Deserialize<RunSaveCatalog>(serialized, Json);
        Check(roundtrip.Valid() && roundtrip.slots[1].weaponId == 3 && roundtrip.slots[1].draftOffer[2] == 11, "save JSON round-trip");

        var copy = cat.Copy();
        copy.slots[1].ranks[0] = 3;
        copy.slots[1].room = 13;
        Check(!copy.Valid() && cat.slots[1].ranks[0] == 1 && cat.Valid(), "save deep copy & invalid room guard");

        var badDraft = cat.Copy();
        badDraft.slots[1].draftOffer = new[] { 1, 1, 2 };
        Check(!badDraft.Valid(), "duplicate draftOffer guard");

        var badHp = cat.Copy();
        badHp.slots[1].hp = 120;
        Check(!badHp.Valid(), "hp > maxHp guard");
    }
}
