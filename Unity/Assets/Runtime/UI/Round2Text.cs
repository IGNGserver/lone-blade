using System;
using Westward.Contracts;
using H = Westward.Contracts.HudSlots;
using V = Westward.Contracts.HudSlotsV3;

namespace Westward
{
    // UTF-8 source for the Web projection. The numeric orders match EncounterContracts.
    internal static class Round2Text
    {
        internal static readonly string[] Districts = { "城墙", "集市", "瓮城" };
        internal static readonly string[] Rooms = { "点灯", "断锁", "守门", "夺钥", "取令", "粮车", "燃灯", "追将", "烽火台", "守门", "夺钥", "西门" };
        // AttackKind order, including the original eight causes for old campaigns.
        internal static readonly string[] Causes = { "铳击", "斧击", "盾击", "破阵", "督将铳击", "落火", "火盆", "火药桶", "低突进", "抛弹", "滚木", "飞箭", "落砖", "失足跌落" };
        internal static readonly string[] Actions = { "", "装填", "拉杆", "点灯", "拾取", "出门", "射击机关" };
        internal static readonly string[] Pressure = { "", "喘气窗口", "增援将至", "换相休整" };
        internal static readonly string[] Boss = { "西门督将", "西门督将 · 一阶段", "西门督将 · 二阶段" };
        internal static readonly string[] Objectives = { "", "守住城门", "毁掉烽火台", "收集令牌", "点亮灯火", "击败信使", "击败西门督将" };
        internal static readonly string[] Special = { "毁掉锁具", "毁掉粮车", "击败队长", "捡起钥匙", "目标完成", "走到门前", "确认", "机关区", "前后移步躲开红线", "跳过滚木", "跳跃", "滑铲", "开火", "暂停", "进入守区" };

        internal static readonly string[] DistrictsEn = { "City Wall", "Market", "Barbican" };
        internal static readonly string[] RoomsEn = { "Lanterns", "Locks", "Hold", "Courier", "Tokens", "Carts", "Lanterns", "Captain", "Beacons", "Hold", "Key", "West Gate" };
        internal static readonly string[] CausesEn = { "Gunshot", "Axe", "Shield", "Bayonet", "Commander", "Firefall", "Brazier", "Barrel", "Low charge", "Lob", "Rolling log", "Arrow", "Falling brick", "Pit" };
        internal static readonly string[] ActionsEn = { "", "Reload", "Lever", "Light", "Pick up", "Exit", "Shoot prop" };
        internal static readonly string[] PressureEn = { "", "Breather", "Reinforcements", "Phase break" };
        internal static readonly string[] BossEn = { "Gate Commander", "Commander · Phase 1", "Commander · Phase 2" };
        internal static readonly string[] ObjectivesEn = { "", "Hold the gate", "Destroy beacons", "Collect tokens", "Light lanterns", "Defeat the courier", "Defeat the commander" };
        internal static readonly string[] SpecialEn = { "Break locks", "Destroy carts", "Defeat the captain", "Pick up the key", "Objective complete", "Approach the gate", "Confirm", "Hazard zone", "Sidestep the red line", "Jump over logs", "Jump", "Slide", "Fire", "Pause", "Enter the zone" };

        internal static string Room(int number, bool en)
        {
            int i = Math.Clamp(number, 1, 12) - 1;
            return $"{(en ? DistrictsEn : Districts)[i / 4]} {i % 4 + 1}/4 · {(en ? RoomsEn : Rooms)[i]}";
        }

        internal static string Objective(int[] s, bool en)
        {
            var kind = (ObjectiveKind)s[V.Objective];
            var flags = (ObjectiveFlags)s[V.ObjectiveFlags];
            var words = en ? SpecialEn : Special;
            if ((flags & ObjectiveFlags.Completed) != 0 || s[H.Phase] == (int)WirePhase.ExitReady)
                return s[V.Interaction] == (int)InteractionKind.Exit ? (en ? ActionsEn : Actions)[5] : words[4];
            if (s[V.Objective] <= 0 || s[V.Objective] >= Objectives.Length) return Room(s[H.Room], en);
            string text = (en ? ObjectivesEn : Objectives)[(int)kind];
            if (kind == ObjectiveKind.Hold)
            {
                int seconds = 1 + Math.Max(0, s[V.RemainingTicks] - 1) / 60;
                return en ? $"{text} {seconds}s" : $"{text} {seconds} 秒";
            }
            if (kind == ObjectiveKind.Key)
                return (flags & ObjectiveFlags.KeyDropped) != 0 ? words[3] : s[H.Room] == 8 ? words[2] : text;
            if (kind == ObjectiveKind.Boss) return text;
            if (kind == ObjectiveKind.Destroy)
                text = s[H.Room] == 2 ? words[0] : s[H.Room] == 6 ? words[1] : text;
            return $"{text} {s[V.Done]}/{s[V.Required]}";
        }
    }
}
