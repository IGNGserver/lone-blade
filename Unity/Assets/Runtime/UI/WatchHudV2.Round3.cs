using System;
using UnityEngine;
using Westward.Contracts;
using H = Westward.Contracts.HudSlots;
using V = Westward.Contracts.HudSlotsV4;

namespace Westward
{
    public sealed partial class WatchHudV2
    {
        static readonly Color Jade = new Color(.45f, .94f, .77f);
        static readonly Color Coral = new Color(1f, .58f, .47f);
        bool English => Round3 && meta.lang == "en";
        string T(string zh, string en) => English ? en : zh;

        // On the Web pass the M6 sender as an Action. Native draws the same model.
        public void PresentV4(HudModel model, Action<HudModel> send = null)
        {
            if (!GameEntry.Matches(V.Version, WatchReadV4.Count, model?.Slots))
                throw new ArgumentException("Expected a V4 HUD.", nameof(model));
#if UNITY_WEBGL && !UNITY_EDITOR
            visible = false;
            send?.Invoke(model);
#else
            Native(model);
#endif
        }

        string DraftEnglish(int id)
        {
            int rank = meta.ranks?.Length >= id ? meta.ranks[id - 1] : 0;
            return id switch {
                1 => $"Vigor\nMax HP {slots[H.MaxHp]} → {slots[H.MaxHp] + 15}\nHeal 15 HP",
                2 => $"Power\nDamage {10 + rank * 2} → {12 + rank * 2}",
                3 => "Tempo\nFire -2 ticks\nReload -6 ticks\nEmpty -9 ticks",
                4 => "Agility\nSlide -9 ticks\nMove +8 / +4",
                5 => "Bell\nCounter 0.8 → 1.1s", 6 => "Belt\nCounter hit +2 ammo",
                7 => "Wedge\nYour fire +10 damage", 8 => "Mirror\nFirst hit per room -8",
                9 => "Echo\nCounter ricochet\nHalf base damage",
                10 => "Boots\nPerfect sidestep\nSlide wait -0.4s",
                11 => "Salve\nHeal 20 HP", 12 => "Pouch\nNext room: first\nreload is instant",
                _ => "Ward\nNext hit -5 damage"
            };
        }

        string Guide(bool exit)
        {
            int step = meta.tutorialEnabled ? meta.tutorialStep : 0;
            if (slots[V.Interaction] == (int)InteractionKind.LockedDoor)
            {
                int left = Math.Max(0, slots[V.Required] - slots[V.Done]);
                string target = slots[V.Objective] switch {
                    (int)ObjectiveKind.Light => T($"靠近按 E / Y 点灯，还差 {left} 盏", $"E / Y · {left} lanterns left"),
                    (int)ObjectiveKind.Destroy => T($"E + F 射击，还差 {left} 处", $"E + F · {left} left"),
                    _ => objective
                };
                return T("门已上锁 · ", "Locked · ") + target;
            }
            if (step >= 1 && step <= 6) return (English ? Round2Text.GuideEn : Round2Text.Guide)[step - 1];
            if (exit) return T("门锁已解 · E / Y 出门", "Unlocked · E / Y to exit");
            if (!English) return ActionHint(false);
            int action = slots[V.Interaction];
            return action == 6 ? "E + F · Shoot prop" : action > 0 ? "E / Y · " + Round2Text.ActionsEn[action] :
                "Space / A Jump · Shift / B Slide";
        }

        string Effects(int bits, int start, StatusMeta[] entries)
        {
            string result = "";
            for (int i = 0; bits != 0 && start + i < 8; i++, bits >>= 1)
            {
                if ((bits & 1) == 0) continue;
                result += (result.Length > 0 ? " " : "") + (English ? Round2Text.EffectsEn : Round2Text.Effects)[start + i];
                if (entries == null) continue;
                foreach (var entry in entries)
                    if (entry != null && entry.kind == start + i + 1 && entry.stacks > 1)
                        result += "×" + entry.stacks;
            }
            return result;
        }

        void Accent(float x, float y, float width, string value, Color color, int size = 11)
        {
            label.fontSize = size;
            label.normal.textColor = color;
            GUI.Label(new Rect(x, y, width, 20), value, label);
        }

        void DrawStatus()
        {
            int aim = slots[V.LockState], melee = slots[V.MeleeReady];
            int target = V.UnpackLockTarget(aim);
            string mode = target == 0 ? "" : (V.IsManualLock(aim) ? T("手动", "Manual") : T("自动", "Auto")) + " #" + target;
            if (V.IsMeleeInRange(melee))
                mode += V.MeleeCooldown(melee) == 0 ? T(" 近身剑攻就绪", " Slash ready") : " " + Seconds(V.MeleeCooldown(melee)) + "s";
            Fill(new Rect(6, 82, 628, 21), Ink);
            Accent(8, 82, 170, Effects(slots[V.ActiveBuffs], 0, meta.buffs), Jade);
            Accent(178, 82, 198, mode, Gold);
            Accent(376, 82, 256, Effects(slots[V.ActiveDebuffs], 3, meta.debuffs), Coral);
        }

        static Rect MenuRect(WirePhase phase, int i)
        {
            if (phase == WirePhase.SaveLoad)
                return i == 12 ? new Rect(220, 292, 200, 36) :
                    new Rect(340 + 90 * (i % 3), 64 + 55 * (i / 3), 86, 44);
            if (phase == WirePhase.Loadout)
                return i < 4 ? new Rect(26 + 148 * i, 104, 144, 138) : new Rect(67 + 170 * (i - 4), 262, 162, 44);
            return new Rect(145, 72 + 43 * i, 350, 39);
        }

        bool Enabled(WirePhase phase, int i) => Round3Menu.Enabled(phase, Has(HudFlags.Paused), i,
            meta.hasSave, meta.saveSlots, meta.settingsReturnPhase);

        // Zero-based action index. Keep separate from the three Draft card picks.
        public int MenuIndexAt(Rect field, Vector2 screen)
        {
            if (!Round3 || !visible || !WatchViewport.TryAim(field, screen, out var point)) return -1;
            var phase = (WirePhase)slots[H.Phase];
            for (int i = 0; i < Round3Menu.Count(phase, Has(HudFlags.Paused)); i++)
                if (Enabled(phase, i) && MenuRect(phase, i).Contains(point)) return i;
            return -1;
        }

        string Option(int i)
        {
            string name = (English ? Round2Text.OptionsEn : Round2Text.Options)[i];
            if (i == 5) return name;
            if (i == 3) return name + T(" · 简体中文", " · English");
            bool value = i switch { 0 => meta.settings?.mute == true, 1 => meta.settings?.reducedFlash == true,
                2 => meta.settings?.noShake == true, _ => meta.tutorialEnabled };
            return name + " · " + (value ? T("开", "On") : T("关", "Off"));
        }

        string TierName(int tier) => English ? "Watch " + (tier + 1) : Tiers[Mathf.Clamp(tier, 0, 2)];
        string Weapon(int id) => (English ? Round2Text.WeaponsEn : Round2Text.Weapons)[Mathf.Clamp(id, 1, 3) - 1];

        string SaveLabel(int i)
        {
            if (i == 12) return Option(5);
            int id = i / 3;
            var s = meta.saveSlots?.Length == 4 ? meta.saveSlots[id] : null;
            if (i % 3 == 0)
            {
                string name = id == 0 ? T("自动存档", "Auto") : T("存档 ", "Slot ") + id;
                string summary = s?.occupied == true ?
                    $"{name} · {Room(s.room)} · {TierName(s.tier)}\n{Weapon(s.weaponId)} · HP {s.hp}/{s.maxHp} · {Clock(s.elapsedTicks)}" :
                    name + T(" · 空存档", " · Empty");
                Text(24, MenuRect(WirePhase.SaveLoad, i).y, 310, summary, 12, false, 44);
                return T("读取", "Load");
            }
            bool confirm = slots[H.Selection] == i + Round3Menu.Confirm;
            if (i % 3 == 2) return confirm ? T("确认删除", "Delete?") : T("删除", "Delete");
            return confirm ? T("确认覆盖", "Replace?") :
                s?.occupied == true ? T("覆盖保存", "Replace") : T("保存", "Save");
        }

        string GearLabel(int i, Rect r)
        {
            if (i >= 4) return i == 4 ? TierName(Tier) : i == 5 ? T("新游戏", "New game") : Option(5);
            int id = Round3Menu.GearIds[i], cost = Round3Menu.Prices[i];
            bool owned = Array.IndexOf(meta.unlocked ?? Array.Empty<int>(), id) >= 0;
            string state = !owned ? cost + T(" 关印", " seals") + (slots[H.Seals] < cost ? T(" · 不足", " · Low") : "") :
                i < 2 ? T("已入牌池", "Owned") : meta.weapon == id ? T("已装备", "Equipped") : T("可装备", "Equip");
            if (i < 2) return CardText(id) + "\n" + state;
            Accent(r.x, r.y + 18, r.width, Weapon(id), Gold, 15);
            Accent(r.x, r.y + 46, r.width, i == 2 ? T("+ 疾步", "+ Haste") : T("+ 破甲 · 剑意", "+ Break · Flow"), Jade);
            Accent(r.x, r.y + 68, r.width, i == 2 ? T("- 远射散逸", "- Spread") : T("- 沉重 · 过热", "- Heavy · Heat"), Coral);
            Accent(r.x, r.y + 98, r.width, state, Paper);
            return "";
        }

        void DrawMenuV4(WirePhase page)
        {
            Fill(new Rect(12, 10, 616, 340), Ink);
            string title = page switch {
                WirePhase.Title => T("孤锋出关", "Lone Blade"), WirePhase.Settings => T("设置", "Settings"),
                WirePhase.SaveLoad => T("存档", "Saves"), WirePhase.Loadout => T("整备", "Loadout"),
                _ => T("暂停", "Paused")
            };
            Text(0, 23, 640, title, 24, true);
            if (page == WirePhase.Loadout)
            {
                Text(0, 52, 640, $"{Weapon(meta.weapon)} · {slots[H.Seals]}" + T(" 关印", " seals"));
                string note = slots[H.Selection] switch {
                    2 => T("近战击杀加速 · 连续远射两次，装填变慢", "Close kills boost speed · Two long shots slow reload"),
                    3 => T("剑击回弹 · 移速降低 · 连击四次过热，滑铲散热", "Slash restores ammo · Slower movement · Four attacks heat up · Slide to cool"),
                    _ => T(DifficultyV3[Tier], "Select difficulty below · Clear a watch to unlock the next")
                };
                Text(0, 75, 640, note, 12);
            }
            int count = Round3Menu.Count(page, Has(HudFlags.Paused));
            for (int i = 0; i < count; i++)
            {
                var r = MenuRect(page, i);
                bool active = Enabled(page, i), focus = active && slots[H.Selection] % Round3Menu.Confirm == i;
                Fill(r, focus ? Red : Color.black);
                Fill(new Rect(r.x, r.y, r.width, 2), focus ? Gold : Color.gray);
                string name = page switch {
                    WirePhase.Title => (English ? Round2Text.TitleEn : Round2Text.Title)[i],
                    WirePhase.Settings => Option(i), WirePhase.SaveLoad => SaveLabel(i),
                    WirePhase.Loadout => GearLabel(i, r),
                    _ => (English ? Round2Text.PauseEn : Round2Text.Pause)[i]
                };
                if (!active) Accent(r.x, r.y + (r.height - 20) / 2, r.width, name, Color.gray, 13);
                else if (name.Length > 0) Text(r.x, r.y, r.width, name, page == WirePhase.Loadout ? 12 : 14, focus, r.height);
            }
            if (page == WirePhase.Title || count == 5)
            {
                if (page == WirePhase.Title && !meta.hasSave)
                    Text(0, 249, 640, T("暂无可用存档", "No saves available"), 12);
                Text(0, 291, 640, T("方向键选择 · E / Y 确认 · Esc / B 返回", "Arrows · E / Y confirm · Esc / B back"), 12);
            }
        }
    }
}
