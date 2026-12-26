using System;
using System.Collections.Generic;
using System.IO;
using System.Globalization;
using System.Linq;
using System.Reflection;
using System.Text.Json;
using System.Text.Json.Nodes;
using UnityEngine;
using Westward;
using Westward.Content;
using Westward.Contracts;
using Westward.Sim;
using H = Westward.Contracts.HudSlots;
using V = Westward.Contracts.HudSlotsV3;

// Reuse the M4/M5 public-input campaign driver. No modification to Core or to its tests.
static partial class Round2Checks
{
    static WatchMetaV3 Data(int run = 1) => new WatchMetaV3 {
        rev = 18, run = run, weapon = 1, bestRoom = 3, clearedTier = 0, cause = -1,
        ranks = new[] { 0, 0, 0, 0 }, best = new[] { 74000, 0, 0 },
        relics = Array.Empty<int>(), unlocked = new[] { 2, 9, 10 },
        settings = new WatchMetaV3.Options { mute = true }
    };

    static int Number(HudModel model, string name) =>
        JsonNode.Parse(model.MetaJson)[name].GetValue<int>();

    static string Draw(MonoBehaviour ui)
    {
        GUI.Labels.Clear();
        var draw = ui.GetType().GetMethod("OnGUI", BindingFlags.Instance | BindingFlags.NonPublic);
        Event.current.type = EventType.Layout;
        draw.Invoke(ui, null);
        Check(GUI.Labels.Count == 0, "layout must not draw");
        Event.current.type = EventType.Repaint;
        draw.Invoke(ui, null);
        return string.Join(" / ", GUI.Labels.Select(a => a.text));
    }

    static void NativeChecks(string file)
    {
        Check(Round2Text.Causes.Length == Enum.GetValues<AttackKind>().Length &&
            Round2Text.Causes[(int)AttackKind.LowCharge] == "低突进" &&
            Round2Text.Causes[(int)AttackKind.RollingLog] == "滚木" &&
            Round2Text.Causes[(int)AttackKind.Pit] == "失足跌落", "death report vocabulary");
        var native = new WatchHudV2();
        var input = new WatchInput();
        var data = Data();
        var hud = new Round2Hud();
        var title = hud.Menu(data, false, 0, 3, 0, 100);
        bool rejected = false;
        try { native.PresentV3(new HudModel(), input); } catch (ArgumentException) { rejected = true; }
        Check(rejected, "mixed HUD version rejected");
        native.PresentV3(title, input);
#if UNITY_WEBGL && !UNITY_EDITOR
        Check(input.Sends == 0 && Draw(native) == "", "disconnect has no native fallback");
        input.Hosted = true;
        native.PresentV3(title, input);
        Check(input.Sends == 1 && input.Last == title && Draw(native) == "", "single M6 dispatch");
        Console.WriteLine("PASS M8 WebGL presenter dispatch via M6 port, disconnect and mixed-version refusal");
#else
        string first = Draw(native);
        Check(first.Contains("孤锋出关") && first.Contains("跳跃") && first.Contains("滑铲"), "first draw");
        var legacy = new WatchHud();
        legacy.Present(new GateRun(), false);
        Check(Draw(legacy).Contains("小满"), "V1 first draw");
        var campaign = new HudModel();
        native.Present(campaign);
        Check(Draw(native).Contains("翻滚"), "V2 first draw");
        native.Present(hud.Menu(data, true, 1, 3, -1, 100));
        Check(Draw(native) == "", "V2 presenter cannot send a 32-slot HUD");
        native.PresentV3(hud.Menu(data, true, 1, 3, -1, 100), input);
        var gear = Draw(native);
        Check(gear.Contains("增援") && gear.Contains("短铳") && !gear.Contains("翻滚"), "V3 gear");
        for (int id = 1; id <= 13; id++)
        {
            var draft = new HudModel(3) { MetaJson = title.MetaJson, MetaRevision = title.MetaRevision };
            draft.Slots[H.Room] = 8;
            draft.Slots[H.MaxHp] = 145;
            draft.Slots[H.Phase] = (int)WirePhase.Draft;
            draft.Slots[V.Run] = data.run;
            for (int i = 0; i < 3; i++) draft.Slots[H.CardA + i] = id;
            native.PresentV3(draft, input);
            Check(!Draw(native).Contains("翻滚"), "no V2 roll labels in V3 draft");
        }
        var sample = JsonNode.Parse(File.ReadAllText(file));
        foreach (var item in sample["Samples"].AsArray())
        {
            var model = new HudModel(3) { MetaJson = sample["Meta"].ToJsonString(), MetaRevision = 7 };
            int[] s = item["Slots"].Deserialize<int[]>();
            s.CopyTo(model.Slots, 0);
            string expected = item["Text"].GetValue<string>();
            Check(Round2Text.Objective(s, false) == expected &&
                  Round2Text.Objective(s, true).All(c => c < 128), "localized objective " + expected);
            native.PresentV3(model, input);
            var text = Draw(native);
            Check(text.Contains(expected), "draw objective " + expected);
            Check(GUI.Labels.All(part => part.box.yMax <= 145), "combat labels must stay above feet");
            Check(Draw(native) == text, "repeated IMGUI repaint is stable");
        }
        Check(input.Sends == 0, "Editor never dispatches into web");
        Console.WriteLine("PASS M8 draw probe: V1/V2/V3, bound first font, four Chinese goldens, no foot labels");
#endif
    }

    static void Signals()
    {
        var hud = new Round2Hud();
        Check(Round2Text.Causes.Length == Enum.GetValues<AttackKind>().Length &&
            Round2Text.Causes[(int)AttackKind.LowCharge] == "低突进" &&
            Round2Text.Causes[(int)AttackKind.RollingLog] == "滚木" &&
            Round2Text.Causes[(int)AttackKind.Pit] == "失足跌落", "death report vocabulary");
        var native = new WatchHudV2();
        var input = new WatchInput();
        var data = Data();
        var sim = Gun();
        HudModel Show()
        {
            var h = hud.Build(sim, data, sim.Seals);
            Time.unscaledTime += 1f / 60;
            native.PresentV3(h, input);
            return h;
        }
        sim.Armor();
        sim.Step(default);
        var model = Show();
        Check(model.Slots[V.Defenses] == 3 && Number(model, "teach") == 2 &&
            Draw(native).Contains("前后移步躲开红线"), "gun tell and defenses");
        string old = model.MetaJson;
        Check(ReferenceEquals(old, Show().MetaJson), "hot path keeps the same meta");
        Steps(sim, 15);
        model = Show();
        int seq = model.Slots[V.FeedbackSeq];
        Check(model.Slots[V.Feedback] == (int)(FeedbackFlags.DefenseSpent | FeedbackFlags.Damage) &&
            model.Slots[H.Hp] == 98 && model.Slots[V.Defenses] == 0 && Number(model, "pressure") == 1 &&
            Number(model, "mirrorSaved") == 8 && Number(model, "wardSaved") == 5, "uncapped damage and breath");
        var after = Draw(native);
        Check(after.Contains("护心镜 -8") && after.Contains("护符 -5"), "individual break values");
        Check(Show().Slots[V.Feedback] == 0 && Show().Slots[V.FeedbackSeq] == seq, "same batch dedup");
        Time.unscaledTime += 1;
        Show();
        Check(!Draw(native).Contains("护心镜 -8"), "no replay on duplicate");
        sim.Step(new TickInput { PausePressed = true });
        Check(Number(Show(), "pressure") == 1 && Draw(native).Contains("继续"), "pause keeps pressure");
        sim.Step(new TickInput { PausePressed = true });
        Steps(sim, 74);
        Check(Number(Show(), "pressure") == 1 && sim.Frame.Tick + 1 == sim.Rest, "75-tick breath");
        sim.Step(default);
        Check(Number(Show(), "pressure") == 0, "breath ends at Rest");
        data.rev++;
        data.settings.noShake = true;
        var options = JsonNode.Parse(Show().MetaJson);
        Check(options["settings"]["noShake"].GetValue<bool>() && options["settings"]["mute"].GetValue<bool>() &&
            options["unlocked"].AsArray().Count == 3 && options["bestRoom"].GetValue<int>() == 3,
            "metadata refresh preserves profile fields");

        data.run++;
        sim = Gun();
        Check(Show().Slots[V.FeedbackSeq] == 0, "retry starts a new event stream");
        Steps(sim, 5);
        Steps(sim, 11, Back);
        Check(Show().Slots[H.CounterTicks] == 48 && Draw(native).Contains("金反击就绪"), "armed");
        sim.ClearEvents();
        sim.EmptyGun();
        sim.Step(Shoot);
        Check(Show().Slots[V.Feedback] == (int)FeedbackFlags.Counter &&
            Draw(native).Contains("金反击命中"), "gold hit never spends ammo");
        var restored = new Round2Hud().Build(sim, data, 0);
        Check(restored.Slots[V.FeedbackSeq] > 0 && restored.Slots[V.Feedback] == 0, "late attach is state only");

        data.run++;
        sim = Arena(4);
        var courier = sim.Add(EnemyKind.Gunner, 520, floor: 11, critical: true);
        Show();
        sim.Lifted(courier, -70);
        Steps(sim, 5);
        Check(Number(Show(), "pressure") == 1 && Draw(native).Contains("捡起钥匙"), "carrier drop");
        Steps(sim, 86);
        Check(Number(Show(), "pressure") == 0 && sim.Rest == sim.Frame.Tick, "drop tick in five-step display");

        data.run++;
        sim = Arena(4);
        Show();
        courier = sim.Add(EnemyKind.Gunner, 520, floor: 11, critical: true);
        sim.Lifted(courier, -70);
        Steps(sim, 5);
        Check(Number(Show(), "pressure") == 1, "carrier spawned and died between displays");

        data.run++;
        sim = Arena(12);
        sim.Stand(178, 8, 32, 12);
        var boss = sim.Add(EnemyKind.Boss, 240, 8, 0, 10, true);
        sim.Force(boss, 1, 6, 22);
        boss.Hp = 825;
        Steps(sim, 15);
        Check(Number(Show(), "bossPhase") == 1 && Draw(native).Contains("一阶段"), "finish thrust before phase");
        sim.Step(default);
        Check(Number(Show(), "bossPhase") == 2 && Number(Show(), "pressure") == 3 &&
            Draw(native).Contains("二阶段"), "published phase transition and rest");
        Steps(sim, 60);
        Check(Number(Show(), "pressure") == 0 && Number(Show(), "bossPhase") == 2, "phase remains after rest");
        Console.WriteLine("PASS M8 damage, 8+5 absorption, 75/90/60 ticks, replay, retry, pause and boss commitment");
    }

    static void Trace(int batch)
    {
        var sim = New();
        var hud = new Round2Hud();
        var data = Data();
        var versions = new HashSet<int>();
        var latch = new InputLatch(WatchReadV3.Version);
        var pressure = new HashSet<int>();
        var stages = new HashSet<int>();
        string path = Environment.GetEnvironmentVariable("HUD_TRACE");
        using var output = batch == 1 && !string.IsNullOrEmpty(path) ? new StreamWriter(path) : null;
        int displays = 0, doors = 0, withEnemies = 0, pending = 0, lines = 0;
        int lastMeta = -1, lastUse = -1, lastSeq = 0, currentPressure = 0;
        Check(Round2Text.Causes.Length == Enum.GetValues<AttackKind>().Length &&
            Round2Text.Causes[(int)AttackKind.LowCharge] == "低突进" &&
            Round2Text.Causes[(int)AttackKind.RollingLog] == "滚木" &&
            Round2Text.Causes[(int)AttackKind.Pit] == "失足跌落", "death report vocabulary");
        var native = new WatchHudV2();
        var input = new WatchInput();
        void Display()
        {
            displays++;
            // Synthetic options and ledger projection in place of a persisted
            // profile. The selected cards, awards and result all come from Sim.
            foreach (var e in sim.Events)
            {
                if (e.Kind == SimEventKind.RewardTaken)
                {
                    if (e.A <= 4) data.ranks[e.A - 1]++;
                    else if (e.A <= 10) data.relics = data.relics.Append(e.A).ToArray();
                    data.rev++;
                }
                if (e.Kind == SimEventKind.ProfileAward)
                {
                    data.bestRoom = sim.Frame.Room;
                    data.rev++;
                }
            }
            var model = hud.Build(sim, data, sim.Seals);
            var f = sim.Frame;
            var w = f.World;
            var s = model.Slots;
            bool changed = lastMeta != model.MetaRevision;
            versions.Add(model.MetaRevision);
            Check(s.Length == 32 && s[0] == 3 && s[H.Room] == f.Room && s[H.Enemies] == f.RemainingEnemies &&
                s[V.Run] == data.run && s[V.Objective] == (int)w.Objective.Kind && s[V.Done] == w.Objective.Done &&
                s[V.Required] == w.Objective.Required && s[V.RemainingTicks] == w.Objective.RemainingTicks &&
                s[V.ObjectiveFlags] == (int)w.Objective.Flags && s[V.Interaction] == (int)w.Interaction.Kind &&
                s[V.SlideCooldown] == sim.CooldownTicks && s[V.ComboTicks] == w.ComboTicks &&
                s[V.Combo] == w.Combo && s[V.Defenses] == (int)w.Defenses, "32-slot world " + Where(sim));
            Check(s[V.FeedbackSeq] >= lastSeq && (s[V.Feedback] == 0 || s[V.FeedbackSeq] > lastSeq),
                "feedback monotonic");
            lastSeq = s[V.FeedbackSeq];
            if ((s[V.Feedback] & (int)FeedbackFlags.ObjectiveDone) != 0)
            {
                doors++;
                if (f.RemainingEnemies > 0) withEnemies++;
            }
            if (changed)
            {
                currentPressure = Number(model, "pressure");
                pressure.Add(currentPressure);
                stages.Add(Number(model, "bossPhase"));
                Check(Number(model, "rev") == model.MetaRevision && Number(model, "room") == f.Room,
                    "metadata identity");
            }
            bool duel = w.Objective.Kind == ObjectiveKind.Boss;
            int expected = f.Phase != RunPhase.Combat ? 0 : f.Tick < sim.Rest ? (duel ? 3 : 1) :
                w.SpawnCount > 0 && !duel ? 2 : 0;
            Check(currentPressure == expected, "director window at " + Where(sim));
            Time.unscaledTime += batch / 60f;
            native.PresentV3(model, input);
            if (changed || f.Tick % 60 == 0 || f.Exit.CanUse && s[V.Interaction] != lastUse ||
                (s[V.Feedback] & (int)(FeedbackFlags.Counter | FeedbackFlags.DefenseSpent)) != 0)
            {
                lines++;
                output?.WriteLine("{\"slots\":" + JsonSerializer.Serialize(s) + ",\"meta\":" + model.MetaJson + "}");
                Check(Draw(native).Length != 0, "native snapshot");
            }
            lastUse = s[V.Interaction];
            lastMeta = model.MetaRevision;
            sim.ClearEvents();
            pending = 0;
        }
        Display();
        foreach (var intent in Pilot(sim))
        {
            var previous = sim.Frame.Phase;
            bool menu = previous == RunPhase.Draft;
            latch.CanExit = sim.Frame.Exit.CanUse;
            latch.Push(new InputFrame {
                X = intent.X, Y = intent.Y, AimX = intent.AimX, AimY = intent.AimY, Point = intent.Point,
                Fire = intent.FireHeld, Use = intent.UsePressed, UseHeld = intent.UseHeld, Pick = intent.Pick,
                JumpPressed = intent.JumpPressed, JumpHeld = intent.JumpHeld, SlidePressed = intent.SlidePressed
            }, false);
            Check(latch.TryTick(sim.Frame.Tick + 1, menu, out var tick), "input budget");
            var frame = sim.Step(tick);
            if (frame.Phase == RunPhase.Draft && !menu) latch.EnterOverlay();
            if (menu && frame.Phase == RunPhase.Combat)
            {
                latch.LeaveOverlay();
                latch.Push(default, false);
            }
            if (++pending == batch || frame.Phase != previous) Display();
        }
        if (pending > 0) Display();
        var end = JsonNode.Parse(hud.Build(sim, data, sim.Seals).MetaJson);
        Check(end["result"]["seals"].GetValue<int>() == 5 && doors == 12 && withEnemies > 0 &&
            pressure.SetEquals(new[] { 0, 1, 2, 3 }) && stages.SetEquals(new[] { 0, 1, 2 }),
            "all pressure, phase and result states");
        Check(lines < 1000 && versions.Count < displays / 5, "bounded trace and low-frequency metadata");
        Console.WriteLine($"PASS M8 batch {batch}: {displays} displays, {versions.Count} meta edits, {lines} samples, " +
            $"{doors} doors, {withEnemies} live exits, 5 seals");
    }

    static void Metadata()
    {
        var hud = new Round2Hud();
        var data = Data();
        data.clearedTier = -1;
        var culture = (CultureInfo)CultureInfo.InvariantCulture.Clone();
        culture.NumberFormat.NegativeSign = "minus";
        var before = CultureInfo.CurrentCulture;
        try
        {
            CultureInfo.CurrentCulture = culture;
            var model = hud.Menu(data, false, 0, 0, 0, 100);
            Check(Number(model, "cause") == -1 && Number(model, "clearedTier") == -1,
                "JSON sentinels are locale independent");
        }
        finally { CultureInfo.CurrentCulture = before; }
        var sim = New();
        for (int i = 0; i < 2048; i++) hud.Build(sim, data, 0);
        long start = GC.GetAllocatedBytesForCurrentThread();
        for (int i = 0; i < 36000; i++) hud.Build(sim, data, 0);
        long bytes = GC.GetAllocatedBytesForCurrentThread() - start;
        Check(bytes == 0, "idle HUD projection allocations " + bytes);
        Console.WriteLine("PASS M8 locale-independent metadata, 36,000 unchanged HUD builds allocated 0 bytes");
    }

    static void Round3Checks()
    {
        var data = new WatchMetaV4 { weapon = 3, rev = 1, settings = new WatchMetaV3.Options(),
            saveSlots = Array.ConvertAll(RunSaveCatalog.CreateEmpty().slots, s => s.ToSummary()) };
        var menu = new Round3Menu();
        var confirm = new TickInput { UsePressed = true };
        menu.Open(WirePhase.Title, false);
        Check(menu.Step(confirm, data, 1) == MenuAction.None, "disabled continue");
        menu.Step(new TickInput { NavEdge = 1 }, data);
        Check(menu.Step(confirm, data) == MenuAction.Loadout, "skip disabled");
        menu.Open(WirePhase.Settings, false);
        Check(menu.Step(confirm, data, 3) == MenuAction.Language, "language");
        menu.Open(WirePhase.SaveLoad, false);
        data.settingsReturnPhase = (int)WirePhase.ExitReady;
        Check(!Round3Menu.Enabled(WirePhase.ExitReady, true, 1, false, data.saveSlots, 2) &&
            menu.Step(confirm, data, 4) == MenuAction.None, "cannot export ExitReady");
        data.settingsReturnPhase = (int)WirePhase.Combat;
        data.saveSlots[1].occupied = data.hasSave = true;
        data.saveSlots[1].weaponId = 3;
        Check(menu.Step(confirm, data, 1) == MenuAction.None, "auto read only");
        Check(menu.Step(confirm, data, 4) == MenuAction.None && menu.Selection == 20, "arm overwrite");
        Check(menu.Step(confirm, data) == MenuAction.Save && menu.Slot == 1, "overwrite");
        Check(menu.Step(confirm, data, 5) == MenuAction.None &&
            menu.Step(new TickInput { PausePressed = true }, data) == MenuAction.None &&
            menu.Step(confirm, data) == MenuAction.None && menu.Step(confirm, data) == MenuAction.Delete, "delete cancel and confirm");
        var hud = new Round2Hud(4);
        var native = new WatchHudV2();
        foreach (string lang in new[] { "zh", "en" })
        {
            data.lang = lang;
            data.rev++;
            foreach (var phase in new[] { WirePhase.Title, WirePhase.Loadout, WirePhase.Settings, WirePhase.SaveLoad })
            {
                var model = hud.MenuV4(data, phase, 1, 5, menu.Selection, 100);
                Check(Number(model, "weapon") == 3 && model.Slots.Length == 36, "V4 model");
#if UNITY_WEBGL && !UNITY_EDITOR
                HudModel sent = null;
                native.PresentV4(model, m => sent = m);
                Check(sent == model && Draw(native) == "", "hosted V4 dispatch");
#else
                native.PresentV4(model);
                Check(Draw(native).Length > 0, "V4 menu");
                if (phase == WirePhase.Settings)
                    Check(native.MenuIndexAt(new Rect(0, 0, 1280, 720), new Vector2(640, 300)) == 3, "language rect");
#endif
            }
#if !UNITY_WEBGL || UNITY_EDITOR
            var gear = hud.MenuV4(data, WirePhase.Loadout, 0, 0, 3, 100);
            native.PresentV4(gear);
            Check(Draw(native).Contains(lang == "en" ? "Slide to cool" : "滑铲散热"), "heat hint");
            var play = hud.MenuV4(data, WirePhase.Title, 0, 0, 0, 100);
            var s = play.Slots;
            s[1] = 1; s[20] = 4; s[22] = 2; s[25] = 7;
            s[32] = HudSlotsV4.PackLockState(21, true, true);
            s[33] = HudSlotsV4.PackMeleeState(true, 0);
            s[34] = 7; s[35] = 31;
            native.PresentV4(play);
            var text = Draw(native);
            Check(text.Contains(lang == "en" ? "Locked" : "门已上锁") &&
                text.Contains(lang == "en" ? "Slash ready" : "近身剑攻就绪"), "V4 combat");
            s[2] = 1;
            native.PresentV4(play);
            Check(Draw(native).Contains(lang == "en" ? "Main menu" : "返回主菜单"), "pause menu");
            s[2] = 0; s[1] = 3;
            for (int id = 1; id <= 13; id++)
            {
                s[15] = s[16] = s[17] = id;
                native.PresentV4(play);
                Check(Draw(native).Contains(lang == "en" ? "Pick one" : "选一张"), "V4 draft");
            }
#endif
        }
        Console.WriteLine("PASS V4 menu actions, save confirmations, HUD and dispatch");
    }

    public static void Main(string[] args)
    {
        NativeChecks(args[0]);
        Round3Checks();
#if !UNITY_WEBGL || UNITY_EDITOR
        rules = new RulesCompiler().Compile(CampaignRules.CreateRound2());
        Metadata();
        Signals();
        Trace(1);
        Trace(2);
        Trace(5);
        File.WriteAllText("labels.json", JsonSerializer.Serialize(GUI.Samples
            .Select(s => new { s.size, s.width, s.height, s.text })));
#endif
    }
}
