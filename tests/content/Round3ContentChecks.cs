using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.Json;
using Westward.Content;
using Westward.Contracts;

static class Round3ContentChecks
{
    const int P = WorldUnits.Pixel;

    static void Check(bool ok, string message)
    {
        if (!ok) throw new Exception("Round3ContentChecks: " + message);
    }

    static void MustFail(Action action, string text)
    {
        try { action(); }
        catch (ArgumentException ex) when (ex.Message.Contains(text)) { return; }
        throw new Exception("Round3ContentChecks expected rejection: " + text);
    }

    internal static void Run()
    {
        var compiler = new RulesCompiler();
        var raw = CampaignRules.CreateRound3();
        var compiled = compiler.Compile(raw);

        WeaponsAndBalance(compiler, raw, compiled);
        AerialRoomsAndSweep(compiled);
        ProgressionAndSaveSystem(compiled);
        Console.WriteLine("PASS M1M2 Round 3: Weapon 3 + balance guards, aerial platforms + DoubleJump sweep (36000 rooms), SaveSystem + RunRewards restore");
    }

    static void WeaponsAndBalance(RulesCompiler compiler, GameRulesV4 source, CompiledRules compiled)
    {
        Check(compiled.Revision == 4 && compiled.Weapons.Length == 3 && compiled.Round3.Weapons.Length == 3, "V4 weapons count");
        var w3 = compiled.Weapons.Single(w => w.Id == CampaignRules.HeavyBladeGun);
        var s3 = compiled.Round3.Weapons.Single(w => w.WeaponId == CampaignRules.HeavyBladeGun);
        Check(w3.Damage == 15 && w3.FarDamage == 11 && w3.NearX == 160 &&
              w3.FireIntervalTicks == 23 && w3.ManualReloadTicks == 78 && w3.EmptyReloadTicks == 112, "Weapon 3 ranged");
        Check(s3.Capacity == 4 && s3.MeleeDamage == 18 && s3.MeleeRange == 54 && s3.MeleeIntervalTicks == 18 &&
              s3.MoveSpeedPct == 88 && s3.SlideCooldownDelta == 12 && s3.OverheatThreshold == 4 &&
              s3.BuffKind == StatusKind.ArmorBreak && s3.DebuffKind == StatusKind.Overheat, "Weapon 3 Round3 spec");

        // Mutating source Round3 after Compile must not mutate compiled snapshot.
        int origCap = source.Round3.Weapons[2].Capacity;
        source.Round3.Weapons[2].Capacity = 8;
        Check(compiled.Round3.Weapons[2].Capacity == 4, "Round3 compiled snapshot isolation");
        source.Round3.Weapons[2].Capacity = origCap;

        // Invalid & unbalanced weapon rejections.
        var bad = CampaignRules.CreateRound3();
        bad.Round3.Weapons[2].DebuffKind = StatusKind.None;
        bad.Round3.Weapons[2].DebuffDurationTicks = 0;
        bad.Round3.Weapons[2].Capacity = 5;
        bad.Round3.Weapons[2].MoveSpeedPct = 100;
        bad.Round3.Weapons[2].OverheatThreshold = 0;
        bad.Weapons[2].FarDamage = 15;
        MustFail(() => compiler.Compile(bad), "compensating debuff");

        var badNull = CampaignRules.CreateRound3();
        badNull.Round3 = null;
        MustFail(() => compiler.Compile(badNull), "Round3");

        var badCap = CampaignRules.CreateRound3();
        badCap.Round3.Weapons[1].Capacity = 2;
        MustFail(() => compiler.Compile(badCap), "Capacity");

        var badRange = CampaignRules.CreateRound3();
        badRange.Round3.Weapons[0].MeleeRange = 70;
        MustFail(() => compiler.Compile(badRange), "MeleeRange");
    }

    static void AerialRoomsAndSweep(CompiledRules compiled)
    {
        int[] aerialRooms = { 2, 4, 5, 6, 8, 9, 10, 11, 12 };
        foreach (int id in aerialRooms)
        {
            var r = compiled.Round2.Rooms.Single(x => x.RoomId == id);
            Check(r.Surfaces.Any(s => s.TopY >= 68 * P), $"room {id} missing high aerial platform");
        }
        var room5 = compiled.Round2.Rooms.Single(r => r.RoomId == 5);
        var token2 = room5.Targets.Single(t => t.Id == 30);
        var token2Anchor = room5.Anchors.Single(a => a.Id == token2.AnchorId);
        Check(token2Anchor.Foot.Y == 78 * P, $"room 5 token 2 expected Y=78, got {token2Anchor.Foot.Y / P}");

        var djEdge = new RoomBlueprint(room5).Edges.FirstOrDefault(e => e.Travel == TravelKind.DoubleJump);
        Check(djEdge.Id != 0, "room 5 missing certified DoubleJump edge");
        foreach (var enemy in compiled.Round2.Enemies)
            Check(!RouteProof.TryTraverse(new RoomBlueprint(room5), djEdge, enemy, out _),
                $"enemy {enemy.EnemyId} illegally traversed DoubleJump");

        for (int tier = 0; tier < 3; tier++)
        {
            var planner = new Round2Planner(compiled, 20261226, tier);
            for (uint seed = 1; seed <= 1000; seed++)
            {
                for (int id = 1; id <= 12; id++)
                {
                    var plan = planner.Plan(seed, id);
                    Check(!plan.UsedFallback && plan.Attempts == 1, $"R3 tier={tier} seed={seed} room={id} fallback");
                    int ticks = RouteProof.Replay(new RoomLayout {
                        RoomId = plan.Room.RoomId, MapId = plan.Room.MapId, Entry = plan.Room.Entry,
                        Door = plan.Room.Door, Objective = plan.Room.Objective, Director = plan.Room.Director,
                        Anchors = plan.Room.Anchors.ToArray(), Surfaces = plan.Room.Surfaces.ToArray(),
                        Mechanisms = plan.Room.Mechanisms.ToArray(), Links = plan.Room.Links.ToArray(),
                        Spawns = plan.Room.Spawns.ToArray(), Targets = plan.Room.Targets.ToArray(),
                        Edges = plan.Room.Edges.ToArray(), SafeRoute = plan.Room.SafeRoute.ToArray()
                    }, MotionSpec.PlayerRound3);
                    Check(ticks > 0, "replay ticks");
                }
            }
        }
    }

    static void ProgressionAndSaveSystem(CompiledRules compiled)
    {
        Check(Progression.Price(CampaignRules.HeavyBladeGun) == 6, "weapon 3 price");
        var pData = new ProfileData { seals = 10 };
        var session = new ProfileSession(pData);
        Check(!session.SelectWeapon(3), "locked weapon 3 select");
        Check(session.Purchase(3) && session.SelectWeapon(3) && session.Read().weapon == 3 && session.Read().seals == 4,
            "purchase and select weapon 3");
        Check(session.Settings(false, true, false, "en") && session.Read().settings.lang == "en" &&
              !session.Settings(false, true, false, "jp") &&
              session.Settings(false, true, false, "zh") && session.Read().settings.lang == "zh", "lang settings");

        // Empty legacy ProfileData with null/empty lang still validates.
        var legacyProfile = new ProfileData();
        legacyProfile.settings.lang = "";
        Check(legacyProfile.Valid() && legacyProfile.Copy().settings.lang == "zh", "legacy empty lang");

        // SaveSystem round-trip & isolation checks.
        var store = new MemorySaveStorage();
        var warnings = new List<string>();
        var saves = new SaveSession(store, warnings.Add);
        Check(!saves.HasContinue() && saves.ContinueSlotId() == -1 && !saves.MemoryOnly, "empty save session");

        var rewards = new RunRewards(compiled, 777u, CampaignRules.HeavyBladeGun, new[] { 3, 9, 10 });
        int hp = 100;
        for (int r = 1; r <= 4; r++)
        {
            var offer = rewards.Offer(r);
            Check(rewards.TryEnter(r, offer[0], ref hp), $"advance room {r}");
        }
        var room5Offer = rewards.Offer(5);
        var autoSlot = new RunSaveSlot {
            room = 5, tier = 1, seed = 777, phase = (int)RunPhase.Draft,
            hp = hp, maxHp = rewards.Stats.MaxHp, ammo = 4, kills = 22, counters = 5,
            sealsEarned = 1, elapsedTicks = 3200, tutorialStep = 4, awardMask = 1,
            overheatTicks = 15, sharpStacks = 2, bladeMomentumTicks = 45
        };
        rewards.ExportSave(autoSlot);
        Check(saves.SaveAuto(autoSlot, 1798214400) && saves.HasContinue() && saves.ContinueSlotId() == 0, "auto save");

        var manualSlot = autoSlot.Copy();
        manualSlot.phase = (int)RunPhase.Combat;
        manualSlot.room = 4;
        manualSlot.draftOffer = new int[3];
        Check(saves.SaveManual(2, manualSlot, 1798214500) && saves.ContinueSlotId() == 2, "manual save");

        // Reload fresh SaveSession from persisted JSON.
        var reloaded = new SaveSession(store, warnings.Add);
        Check(warnings.Count == 0, "unexpected warning");
        Check(reloaded.TryLoadSlot(0, out var loadedAuto) &&
              loadedAuto.phase == (int)RunPhase.Draft && loadedAuto.draftOffer.SequenceEqual(room5Offer),
              "reload draft slot");

        // Restore RunRewards deterministically from saved Draft slot.
        var restoredRewards = new RunRewards(compiled, loadedAuto, new[] { 3, 9, 10 });
        Check(restoredRewards.WeaponId == 3 && restoredRewards.Stats.Equals(rewards.Stats) &&
              restoredRewards.Offer(5).SequenceEqual(room5Offer), "restored rewards offer");
        int hpOrig = hp, hpRestored = hp;
        Check(rewards.TryEnter(5, room5Offer[1], ref hpOrig) &&
              restoredRewards.TryEnter(5, room5Offer[1], ref hpRestored) &&
              hpOrig == hpRestored && restoredRewards.Stats.Equals(rewards.Stats), "restored draft enter parity");

        Check(reloaded.ClearAutoSave() && !reloaded.TryLoadSlot(0, out _) && reloaded.ContinueSlotId() == 2,
            "clear auto save keeps manual");
        Check(reloaded.DeleteSlot(2) && !reloaded.HasContinue(), "delete manual slot");

        // Corrupt / newer version / stale storage must not overwrite store.Raw.
        foreach (string badRaw in new[] { "{", "{\"version\":2,\"slots\":[]}", "{\"version\":1,\"slots\":[{\"slotId\":0,\"occupied\":true,\"version\":1,\"room\":99}]}" })
        {
            var badStore = new MemorySaveStorage { Raw = badRaw };
            var badWarnings = new List<string>();
            var fallback = new SaveSession(badStore, badWarnings.Add);
            Check(fallback.MemoryOnly && badWarnings.Count == 1 && badStore.Writes == 0 && badStore.Raw == badRaw,
                "non-destructive corrupt save fallback");
            Check(fallback.SaveManual(1, manualSlot, 100) && badStore.Writes == 0 && fallback.HasContinue(),
                "memory fallback stays writable in memory");
        }

        // Cross-tab stale guard.
        var tabStore = new MemorySaveStorage();
        var tabA = new SaveSession(tabStore, warnings.Add);
        tabStore.Raw = "{\"version\":2,\"slots\":[]}";
        tabA.SaveManual(1, manualSlot, 200);
        Check(tabA.MemoryOnly && tabStore.Writes == 0 && tabStore.Raw == "{\"version\":2,\"slots\":[]}",
            "stale storage race guard");
    }
}
