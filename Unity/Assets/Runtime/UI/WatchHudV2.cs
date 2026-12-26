using UnityEngine;
using Westward.Contracts;
using H = Westward.Contracts.HudSlots;
using V = Westward.Contracts.HudSlotsV3;

namespace Westward
{
    // One presenter on the scene's existing HUD. M6 owns input and V3 exports.
    public sealed partial class WatchHudV2 : MonoBehaviour
    {
        static readonly Color Ink = new Color(.035f, .06f, .11f, .93f);
        static readonly Color Gold = new Color(1f, .84f, .54f);
        static readonly Color Paper = new Color(.99f, .95f, .82f);
        static readonly Color Red = new Color(.63f, .21f, .13f);
        static readonly string[] Districts = { "内城", "军营", "西门" };
        static readonly string[] Rooms = { "封街", "巷口", "灯市", "闭坊", "点兵", "操场", "鼓巷", "夜鼓", "瓮城", "箭楼", "闸前", "西门" };
        static readonly string[] Tiers = { "初更", "二更", "三更" };
        static readonly string[] Difficulty = {
            "初更出关后开启二更",
            "第 3 至 11 关末波多一名斧手，出关后开启三更",
            "沿用二更加兵，普通敌人收招缩短 15%，每 7 秒落火"
        };
        static readonly string[] DifficultyV3 = {
            "初更出关后开启二更",
            "第 3 至 11 关增援更快，出关后开启三更",
            "增援更快，普通敌人收招缩短 15%，每 7 秒落火"
        };
        static readonly string[] Rewards = {
            "-", "体魄", "火力", "机簧", "身法",
            "铜铃\n反击时限\n0.8 → 1.1 秒", "快带\n反击命中补 2 发\n满 5 发即停装填",
            "火楔\n亲手引燃桶或火盆\n对敌伤害 +10", "护心镜\n每关首次受伤 -8\n至少受 1 点伤害",
            "回响弹\n反击弹射一人\n可见且横距 ≤90\n受一半基础伤害",
            "行靴\n走步完美闪避\n翻滚冷却 -0.4 秒",
            "药包\n立即恢复 20 体力", "弹袋\n下关首次装填\n立即完成", "护符\n下次受伤 -5\n仅生效一次"
        };
        static readonly int[] Items = { 9, 10, 2 }, Costs = { 2, 3, 5 };

        [System.Serializable]
        sealed class Report
        {
            public int timeTicks = 0, counters = 0, seals = 0;
        }

        [System.Serializable]
        sealed class Options
        {
            public bool mute = false, reducedFlash = false, noShake = false;
        }

        [System.Serializable]
        sealed class Meta
        {
            public int[] ranks = null, unlocked = null, best = null;
            public int weapon = 1, bestRoom = 0, cause = -1;
            public int pressure = 0, bossPhase = 0, teach = 0, mirrorSaved = 0, wardSaved = 0;
            public int tutorialStep = 0, settingsReturnPhase = 0;
            public bool tutorialEnabled = true, hasSave = false;
            public string lang = "zh";
            public SaveSlotMeta[] saveSlots = null;
            public StatusMeta[] buffs = null, debuffs = null;
            public Report result = null;
            public Options settings = null;
        }

        Meta meta = new Meta();
        int? revision;
        readonly int[] slots = new int[HudSlotsV4.Count];
        readonly BrowserHudHost browser = new BrowserHudHost();
        bool visible;
        GUIStyle label;
        bool Round2 => slots[H.Ver] >= V.Version;
        bool Round3 => slots[H.Ver] == HudSlotsV4.Version;
        bool Reduced => meta.settings?.reducedFlash == true;
        bool Still => Reduced || meta.settings?.noShake == true;
        int feedbackSeq, gain, spent, previousHp;
        float now, damaged, spentAt, fired, streak, counter, complete, earned, menuAt;
        string room, objective, hint, alert, boss, roll, combo, hp, stock, gold, seals, kills;
        const string Keys = "空格 / A 跳跃　Shift 或 C / B 滑铲　F / RT 开火　E / Y 交互　Esc / Start 暂停";

        string CardText(int id)
        {
            if (id < 1 || id >= Rewards.Length) return "-";
            if (English) return DraftEnglish(id);
            if (id == 10 && Round2) return "行靴\n走步完美闪避\n滑铲冷却 -0.4 秒";
            if (id > 4) return Rewards[id];
            int rank = meta.ranks?.Length >= id ? meta.ranks[id - 1] : 0;
            int life = slots[H.MaxHp], damage = 10 + rank * 2, delay = 19 - rank * 2, cooldown = 81 - rank * 9;
            return Rewards[id] + "\n" + (id switch
            {
                1 => $"体力上限 {life} → {life + 15}\n当前体力 +15",
                2 => $"每发基础伤害\n{damage} → {damage + 2}",
                3 => $"射击间隔 {delay} → {delay - 2} 帧\n主动装填 -6 帧\n空仓装填 -9 帧",
                _ => $"{(Round2 ? "滑铲" : "翻滚")}冷却 {cooldown} → {cooldown - 9} 帧\n横移 +8 纵移 +4"
            });
        }

        string Gear(int i)
        {
            string card = i == 2 ? "短铳\n横距 100 以内 +3\n更远 -2，反击前结算" : CardText(Items[i]);
            bool owned = meta.unlocked != null && System.Array.IndexOf(meta.unlocked, Items[i]) >= 0;
            string state = owned ? (i < 2 ? "已加入牌池" : meta.weapon == 2 ? "已装备" : "可装备") :
                $"{Costs[i]} 关印" + (slots[H.Seals] < Costs[i] ? "（不足）" : "");
            return $"{card}\n\n{state}";
        }

        public void Present(HudModel model, bool hosted = false)
        {
            if (!GameEntry.Matches(H.Version, WatchReadV2.Count, model?.Slots))
            {
                visible = false;
                browser.Reset();
                return;
            }
            if (hosted)
            {
                visible = false;
                browser.Present(model);
                return;
            }
            browser.Reset();
#if !UNITY_WEBGL || UNITY_EDITOR
            Native(model);
#endif
        }

        public void PresentV3(HudModel model, WatchInput input)
        {
            if (!GameEntry.Matches(V.Version, WatchReadV3.Count, model?.Slots))
                throw new System.ArgumentException("Expected a V3 HUD.", nameof(model));
#if UNITY_WEBGL && !UNITY_EDITOR
            // A failed read leaves the mismatch message and interrupt in M6.
            visible = false;
            if (input.Hosted) input.PresentV3(model);
#else
            Native(model);
#endif
        }

        void Native(HudModel model)
        {
            now = Time.unscaledTime;
            int[] next = model.Slots;
            bool v3 = next[H.Ver] >= V.Version;
            bool sync = !visible || slots[H.Ver] != next[H.Ver] || (v3 && slots[V.Run] != next[V.Run]);
            bool pause = (next[H.Flags] & (int)HudFlags.Paused) != 0;
            bool page = sync || slots[H.Phase] != next[H.Phase] || Has(HudFlags.Paused) != pause;
            bool reset = sync || slots[H.Room] != next[H.Room] || pause || Has(HudFlags.Paused) ||
                next[H.Phase] != (int)WirePhase.Combat && next[H.Phase] != (int)WirePhase.ExitReady;
            if (page) menuAt = now;
            bool changed = sync || revision != model.MetaRevision;
            if (changed)
            {
                revision = model.MetaRevision;
                meta = new Meta();
                if (!string.IsNullOrEmpty(model.MetaJson))
                {
                    try { JsonUtility.FromJsonOverwrite(model.MetaJson, meta); }
                    catch (System.ArgumentException) { meta = new Meta(); }
                }
            }
            if (reset)
            {
                damaged = spentAt = fired = streak = counter = complete = earned = float.NegativeInfinity;
                feedbackSeq = v3 ? next[V.FeedbackSeq] : 0;
            }
            else
            {
                if (next[H.Seals] > slots[H.Seals])
                {
                    gain = next[H.Seals] - slots[H.Seals];
                    earned = now;
                }
                if (v3 && next[V.FeedbackSeq] > feedbackSeq)
                {
                    feedbackSeq = next[V.FeedbackSeq];
                    var flags = (FeedbackFlags)next[V.Feedback];
                    if ((flags & FeedbackFlags.Damage) != 0 && next[H.Hp] < slots[H.Hp])
                    {
                        previousHp = slots[H.Hp];
                        damaged = now;
                    }
                    if ((flags & FeedbackFlags.DefenseSpent) != 0)
                    {
                        spent = slots[V.Defenses] & ~next[V.Defenses];
                        spentAt = now;
                    }
                    if ((flags & FeedbackFlags.AmmoSpent) != 0) fired = now;
                    if ((flags & FeedbackFlags.Combo) != 0) streak = now;
                    if ((flags & FeedbackFlags.Counter) != 0) counter = now;
                    if ((flags & FeedbackFlags.ObjectiveDone) != 0) complete = now;
                }
                if (next[H.Hp] > slots[H.Hp]) damaged = float.NegativeInfinity;
            }
            for (int i = 0; i < next.Length; i++)
            {
                // Numeric bars use raw values, text needs a refresh only at
                // the displayed tenth / second boundary or a label change.
                if (!changed && slots[i] != next[i])
                    changed = i switch {
                        H.RollTicks or H.CounterTicks => (slots[i] + 5) / 6 != (next[i] + 5) / 6,
                        V.RemainingTicks => (slots[i] + 59) / 60 != (next[i] + 59) / 60,
                        V.Feedback or V.FeedbackSeq or V.ComboTicks or V.Defenses => false,
                        _ => true
                    };
                slots[i] = next[i];
            }
            visible = true;
            if (changed && !pause && (slots[H.Phase] == (int)WirePhase.Combat || slots[H.Phase] == (int)WirePhase.ExitReady))
                PrepareCombat();
        }

        static Rect Card(int index) => new Rect(38 + index * 192, 114, 180, 130);

        // Screen position uses Unity's bottom-left origin, Card uses 640x360 top-left.
        public static byte PickAt(Rect field, Vector2 screen)
        {
            if (!WatchViewport.TryAim(field, screen, out var point)) return 0;
            for (byte i = 0; i < 3; i++)
                if (Card(i).Contains(point)) return (byte)(i + 1);
            return 0;
        }

        bool Has(HudFlags flag) => (slots[H.Flags] & (int)flag) != 0;

        void OnGUI()
        {
            if (!visible || Event.current.type != EventType.Repaint) return;
            label ??= WatchHud.MakeLabel();
            var previous = GUI.matrix;
            var tint = GUI.color;
            var field = WatchViewport.Field(Screen.width, Screen.height);
            float scale = field.width / 640f;
            GUI.matrix = Matrix4x4.TRS(new Vector3(field.x, field.y, 0), Quaternion.identity, new Vector3(scale, scale, 1));
            try
            {
                var phase = (WirePhase)slots[H.Phase];
                if (Round3 && Round3Menu.Count(phase, Has(HudFlags.Paused)) != 0) DrawMenuV4(phase);
                else if (Has(HudFlags.Paused))
                {
                    Fill(new Rect(0, 0, 640, 360), Ink);
                    Text(0, 72, 640, "暂停", 28, true);
                    Text(0, 119, 640, Summary());
                    if (Round2)
                    {
                        Text(0, 149, 640, Keys, 12);
                        Text(0, 173, 640, "按住跳跃可跳得更高　按住交互再开火可射击机关", 12);
                    }
                    Text(0, 218, 640, "Esc / Start 继续", 16, true);
                    Settings();
                }
                else if (phase == WirePhase.Combat || phase == WirePhase.ExitReady) Play();
                else Menu(phase);
            }
            finally
            {
                GUI.matrix = previous;
                GUI.color = tint;
            }
        }

        static void Fill(Rect rect, Color color)
        {
            GUI.color = color;
            GUI.DrawTexture(rect, Texture2D.whiteTexture);
            GUI.color = Color.white;
        }

        static void Bar(float x, float y, float width, int hp, int max, float trail = 0)
        {
            Fill(new Rect(x, y, width, 5), Color.black);
            if (trail > hp)
                Fill(new Rect(x, y, width * Mathf.Clamp01(trail / Mathf.Max(1, max)), 5), Gold);
            Fill(new Rect(x, y, width * Mathf.Clamp01((float)hp / Mathf.Max(1, max)), 5), Red);
        }

        void Text(float x, float y, float width, string text, int size = 13, bool gold = false, float height = 28)
        {
            label.fontSize = size;
            label.normal.textColor = gold ? Gold : Paper;
            GUI.Label(new Rect(x, y, width, height), text, label);
        }

        string Room(int number)
        {
            if (Round2) return Round2Text.Room(number, English);
            int i = Mathf.Clamp(number, 1, 12) - 1;
            return $"{Districts[i / 4]} {i % 4 + 1}/4 · {Rooms[i]}";
        }

        string Summary() => English ?
            $"{Room(slots[H.Room])} · Kills {slots[H.Kills]} · HP {slots[H.Hp]}/{slots[H.MaxHp]} · Seals {slots[H.Seals]}" : $"{Room(slots[H.Room])}　击败 {slots[H.Kills]}　体力 {slots[H.Hp]}/{slots[H.MaxHp]}　关印 {slots[H.Seals]}";

        void PrepareCombat()
        {
            bool exit = slots[H.Phase] == (int)WirePhase.ExitReady;
            room = Room(slots[H.Room]);
            hp = T("体力 ", "HP ") + $"{slots[H.Hp]} / {slots[H.MaxHp]}";
            stock = Has(HudFlags.Reloading) ? T("装填中", "Load") : $"{slots[H.Ammo]}/{slots[H.Capacity]}";
            int ticks = slots[H.RollTicks];
            roll = (Round2 ? T("滑铲", "Slide") : "翻滚") + (ticks > 0 ? " " + Seconds(ticks) + T(" 秒", "s") : T("就绪", " ready"));
            gold = slots[H.CounterTicks] > 0 ? T("金反击就绪 ×2　", "Counter ×2 ") + Seconds(slots[H.CounterTicks]) + T(" 秒", "s") : "";
            kills = English ? $"Kills {slots[H.Kills]} · Seals {slots[H.Seals]}" : $"击败 {slots[H.Kills]}　关印 {slots[H.Seals]}";
            seals = kills + $"  +{gain}";
            combo = !Round2 ? "Esc / Start 暂停" :
                slots[V.Combo] > 0 ? T("连杀 ×", "Chain ×") + slots[V.Combo] : T($"在场 {slots[H.Enemies]} 人", $"Enemies {slots[H.Enemies]}");
            boss = $"{(English ? Round2Text.BossEn : Round2Text.Boss)[Mathf.Clamp(meta.bossPhase, 0, 2)]}　{slots[H.BossHp]} / {slots[H.BossMax]}";
            if (Round2)
            {
                objective = Round2Text.Objective(slots, English);
                string context = (English ? Round2Text.PressureEn : Round2Text.Pressure)[Mathf.Clamp(meta.pressure, 0, 3)];
                if (context.Length != 0) room += "　" + context;
                hint = Round3 ? Guide(exit) : ActionHint(exit);
                alert = meta.teach is >= 1 and <= 3 ? (English ? Round2Text.SpecialEn : Round2Text.Special)[6 + meta.teach] : T("留意红区", "Avoid red zones");
            }
            else
            {
                objective = exit ? "通行" : $"击败追兵　剩余 {slots[H.Enemies]} 人";
                hint = exit ? (Has(HudFlags.NearExit) ? "E / Y 出门" : "向右走到门前") : "空格 / A 翻滚　F / RT 开火";
                alert = "落火将至，离开红区";
            }
        }

        static string Seconds(int ticks) => $"{(ticks + 5) / 60}.{(ticks + 5) / 6 % 10}";

        string ActionHint(bool exit)
        {
            var action = (InteractionKind)slots[V.Interaction];
            if (action == InteractionKind.Exit) return "E / Y 确认出门";
            if (action == InteractionKind.Lever || action == InteractionKind.Light)
                return "松开 E / Y " + Round2Text.Actions[(int)action];
            if (exit) return Round2Text.Special[5];
            if (action == InteractionKind.ShootProp) return "E + F 或 Y + RT 射击机关";
            if (action == InteractionKind.Pickup) return "走近拾取";
            if (slots[V.Objective] == (int)ObjectiveKind.Hold &&
                (slots[V.ObjectiveFlags] & (int)ObjectiveFlags.InZone) == 0) return Round2Text.Special[14];
            if (action == InteractionKind.Reload) return "E / Y 装填　F / RT 开火";
            return "空格 / A 跳跃　Shift 或 C / B 滑铲";
        }

        int Shake(float start)
        {
            float t = now - start;
            return Still || t >= .11f ? 0 : t < .055f ? -1 : 1;
        }

        void Defense(float x, DefenseFlags bit, string name, int saved)
        {
            bool held = (slots[V.Defenses] & (int)bit) != 0;
            bool broken = now - spentAt < .8f && (spent & (int)bit) != 0;
            if (broken) x += Shake(spentAt);
            Fill(new Rect(x, 58, 68, 19), broken ? Red : Color.black);
            Text(x, 58, 68, broken ? $"{name} -{saved}" : held ? name : "—", 11, held, 19);
        }

        void Play()
        {
            Fill(new Rect(6, 6, 628, 76), Ink);
            Fill(new Rect(6, 6, 628, 2), Red);
            int jitter = Shake(damaged);
            Text(8 + jitter, 8, 155, hp, 13, now - damaged < .2f && !Reduced, 22);
            float age = Mathf.Clamp01((now - damaged - .065f) / .14f);
            Bar(16 + jitter, 31, 140, slots[H.Hp], slots[H.MaxHp],
                Reduced ? 0 : Mathf.Lerp(previousHp, slots[H.Hp], age));
            int capacity = Mathf.Clamp(slots[H.Capacity], 1, 12);
            for (int i = 0; i < capacity; i++)
                Fill(new Rect(16 + i * 95f / capacity, 43 + Shake(fired), 95f / capacity - 3, 9),
                    i < slots[H.Ammo] ? Gold : Color.black);
            Text(110, 38, 48, stock, 11, false, 19);
            if (Round2)
            {
                Defense(16, DefenseFlags.Mirror, T("护心镜", "Mirror"), meta.mirrorSaved);
                Defense(88, DefenseFlags.Ward, T("护符", "Ward"), meta.wardSaved);
            }
            else Text(8, 56, 155, "E / Y 装填", 11, false, 20);

            Text(164, 8, 312, room, 12, false, 21);
            bool pulse = now - complete < .22f && !Reduced;
            if (now - complete < 1.02f) Fill(new Rect(205, 29, 230, 25), Red);
            Text(164, 27, 312, objective, pulse && !Still ? 18 : 16, true, 28);
            Text(164, 55, 312, hint, 12, false, 24);

            Text(478, 8, 154, roll, 14, true, 22);
            Text(478, 30, 154, combo, now - streak < .13f && !Still ? 15 : 13, false, 23);
            if (Round2 && slots[V.Combo] > 0)
                Fill(new Rect(503, 52, 104 * Mathf.Clamp01(slots[V.ComboTicks] / 150f), 2), Gold);
            bool reward = now - earned < .65f;
            Text(478, 55, 154, reward ? seals : kills, 12, reward && !Reduced, 24);

            if (Round3) DrawStatus();
            int y = Round3 ? 105 : 84;
            if (slots[H.BossMax] > 0 && slots[H.BossHp] > 0)
            {
                Fill(new Rect(174, y, 292, 26), Ink);
                Text(174, y, 292, boss, 13, true, 24);
                Bar(174, y + 24, 292, slots[H.BossHp], slots[H.BossMax]);
                Fill(new Rect(319, y + 23, 2, 7), Gold);
                y += 32;
            }
            if (Round3 && y > 105) y = 322;
            bool hit = now - counter < .42f;
            bool warning = Has(HudFlags.HazardLock);
            if (warning || hit || gold.Length != 0)
            {
                float width = warning && (hit || gold.Length != 0) ? 196 : 232;
                float x = width == 196 ? 122 : 204;
                if (warning)
                {
                    Fill(new Rect(x, y, width, 24), Red);
                    Text(x, y, width, alert, 12, false, 24);
                    x += width + 4;
                }
                if (hit || gold.Length != 0)
                {
                    Fill(new Rect(x, y, width, 24), Ink);
                    Text(x, y, width, hit ? T("金反击命中", "Counter hit") : gold, 13, true, 24);
                }
            }
        }

        int Tier => Mathf.Clamp(slots[H.Tier], 0, 2);
        string Heading() => $"{TierName(Tier)}　{Weapon(meta.weapon)}　" + T("关印 ", "Seals ") + slots[H.Seals];
        static string Clock(int ticks) => $"{ticks / 3600}:{ticks / 60 % 60:00}";

        void Settings()
        {
            var s = meta.settings;
            if (s != null)
                Text(0, 299, 640, $"声音 {(s.mute ? "关" : "开")}　闪光 {(s.reducedFlash ? "减弱" : "正常")}　震动 {(s.noShake ? "关" : "开")}");
        }

        void Menu(WirePhase phase)
        {
            bool loadout = phase == WirePhase.Loadout;
            if (loadout || phase == WirePhase.Draft)
            {
                Fill(new Rect(22, 24, 596, 312), Ink);
                Text(0, 35, 640, loadout ? "行装" : T("选一张带走", "Pick one"), 25, true);
                int next = slots[H.Room] + 1;
                int floor = next == 5 || next == 9 || next == 12 ? 60 : 40;
                Text(0, 65, 640, loadout ? Heading() : English ? $"Next · {Room(next)} · HP ≥ {floor}% · Seals {slots[H.Seals]}" : $"下一站　{Room(next)}　体力至少 {floor}%　关印 {slots[H.Seals]}");
                if (loadout) Text(0, 84, 640, (Round2 ? DifficultyV3 : Difficulty)[Tier], 12);
                for (int i = 0; i < 3; i++)
                {
                    var r = Card(i);
                    bool selected = slots[H.Selection] == i;
                    // Keep the frame and input rectangle fixed from the first draw.
                    float inset = Still ? 0 : 6 * (1 - Mathf.Clamp01((now - menuAt - .02f * i) / .16f));
                    Fill(r, selected ? Red : Color.black);
                    Fill(new Rect(r.x, r.y, r.width, 2), selected ? Gold : Color.gray);
                    Text(r.x, r.y + inset, r.width, loadout ? Gear(i) : CardText(slots[H.CardA + i]), 13, selected, r.height);
                }
                Text(0, 258, 640, loadout ? "左右选择行装或出发　Esc / Start 切换难度" :
                    T("左右选择　E / Y 确认　也可点击卡片", "Left / right · E / Y or click a card"));
                if (loadout) Text(0, 286, 640, slots[H.Selection] < 0 ? "E / Y 出发" : "E / Y 确认行装", 12, true);
                return;
            }
            bool title = phase == WirePhase.Title;
            Fill(new Rect(46, 44, 548, 290), Ink);
            Text(0, 60, 640, Heading());
            Text(0, 95, 640, title ? "孤锋出关" : phase == WirePhase.Won ? T("顺利出关", "Daybreak") : T("倒在关前", "Defeat"), 28, true);
            Text(0, 138, 640, title ? "天亮前，穿过长街，闯出西门。" : Summary());
            if (!title && meta.result != null)
            {
                var result = meta.result;
                Text(0, 165, 640, English ? $"Time {Clock(result.timeTicks)} · Counters {result.counters} · Seals +{result.seals}" : $"用时 {Clock(result.timeTicks)}　反击 {result.counters}　关印 +{result.seals}", 14, true);
                string note = phase == WirePhase.Lost && meta.cause >= 0 && meta.cause < Round2Text.Causes.Length ?
                    T("死于", "Fell to ") + (English ? Round2Text.CausesEn : Round2Text.Causes)[meta.cause] : "";
                if (meta.bestRoom > 0) note += T($"　最远第 {meta.bestRoom} 关", $" · Best room {meta.bestRoom}");
                if (meta.best?.Length > Tier && meta.best[Tier] > 0) note += T("　最快 ", " · Best ") + Clock(meta.best[Tier]);
                Text(0, 193, 640, note);
            }
            if (title && Round2)
            {
                Text(0, 166, 640, "WASD / 左杆移动　空格 / A 跳跃　Shift 或 C / B 滑铲", 12);
                Text(0, 190, 640, "鼠标左键、F / RT 开火　E / Y 交互　Esc / Start 暂停", 12);
            }
            string action = slots[H.Selection] == 1 ? T("行装", "Loadout") : title ? "出发" : T("重试", "Retry");
            Text(0, 229, 640, T("E / 回车 / Y　", "E / Enter / Y · ") + action, 17, true);
            Text(0, 264, 640, title ? (Round2 ? "左右选择出发或行装" : "左右选行装　WASD 移动　F 开火　空格翻滚") :
                slots[H.Selection] < 0 ? T("从第一关重新出发", "Restart in room 1") : T("左右选择重试或行装", "Left / right · Retry or Loadout"), 12);
            if (title) Settings();
        }
    }

    sealed class BrowserHudHost
    {
#if UNITY_WEBGL && !UNITY_EDITOR
        [System.Runtime.InteropServices.DllImport("__Internal")]
        static extern void WatchHudV2(int[] slots, int count);
        [System.Runtime.InteropServices.DllImport("__Internal")]
        static extern void WatchMetaV2(byte[] utf8, int length);
        int? revision;
#endif
        public void Reset()
        {
#if UNITY_WEBGL && !UNITY_EDITOR
            revision = null;
#endif
        }
        public void Present(HudModel model)
        {
#if UNITY_WEBGL && !UNITY_EDITOR
            WatchHudV2(model.Slots, H.Count);
            if (revision == model.MetaRevision || string.IsNullOrEmpty(model.MetaJson)) return;
            var bytes = System.Text.Encoding.UTF8.GetBytes(model.MetaJson);
            WatchMetaV2(bytes, bytes.Length);
            revision = model.MetaRevision;
#endif
        }
    }
}
