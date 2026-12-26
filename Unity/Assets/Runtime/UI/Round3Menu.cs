using System;
using Westward.Contracts;

namespace Westward
{
    public enum MenuAction
    {
        None, NewGame, Continue, Loadout, Settings, Resume, SavePage, LoadPage, Title,
        Mute, ReduceFlash, NoShake, Language, Tutorial, Back, Load, Save, Delete, Gear, Tier
    }

    // The session owns page changes and persistence. Both pointer and directional
    // input go through this controller before the session executes a command.
    public sealed class Round3Menu
    {
        public const int Confirm = 16;
        public int Selection { get; private set; }
        public int Index => Selection % Confirm;
        public int Slot => Index / 3;
        public static readonly int[] GearIds = { 9, 10, 2, 3 };
        public static readonly int[] Prices = { 2, 3, 5, 6 };
        static readonly MenuAction[] Title = { MenuAction.NewGame, MenuAction.Continue,
            MenuAction.Loadout, MenuAction.Settings };
        static readonly MenuAction[] Pause = { MenuAction.Resume, MenuAction.SavePage,
            MenuAction.LoadPage, MenuAction.Settings, MenuAction.Title };
        static readonly MenuAction[] Options = { MenuAction.Mute, MenuAction.ReduceFlash,
            MenuAction.NoShake, MenuAction.Language, MenuAction.Tutorial, MenuAction.Back };

        WirePhase page;
        bool paused;
        public static int Count(WirePhase phase, bool pause) => phase switch {
            WirePhase.Settings => 6, WirePhase.SaveLoad => 13, WirePhase.Loadout => 7,
            _ when pause => 5, WirePhase.Title => 4, _ => 0
        };

        public static bool Enabled(WirePhase phase, bool pause, int i, bool hasSave,
            SaveSlotMeta[] slots, int returnPhase)
        {
            if (i < 0 || i >= Count(phase, pause)) return false;
            if (phase == WirePhase.Title) return i != 1 || hasSave;
            if (phase == WirePhase.ExitReady && pause && i == 1) return false;
            if (phase != WirePhase.SaveLoad || i == 12) return true;
            int slot = i / 3;
            if (i % 3 == 1) return slots?.Length == 4 && slots[slot] != null && slot > 0 &&
                (returnPhase == (int)WirePhase.Combat || returnPhase == (int)WirePhase.Draft);
            return slots?.Length == 4 && slots[slot]?.occupied == true;
        }

        public void Open(WirePhase phase, bool pause, int initial = 0)
        {
            page = phase;
            paused = pause;
            Selection = Math.Clamp(initial, 0, Math.Max(0, Count(page, paused) - 1));
        }

        public MenuAction Step(TickInput input, WatchMetaV4 data, int click = -1)
        {
            int count = Count(page, paused);
            if (count == 0) return MenuAction.None;
            bool EnabledAt(int i) => Enabled(page, paused, i, data.hasSave, data.saveSlots, data.settingsReturnPhase);
            if (input.Interrupt) { Selection = Index; return MenuAction.None; }
            if (input.PausePressed)
            {
                if (Selection >= Confirm) { Selection = Index; return MenuAction.None; }
                return page == WirePhase.Title ? MenuAction.None :
                    page == WirePhase.Settings || page == WirePhase.SaveLoad || !paused ? MenuAction.Back : MenuAction.Resume;
            }
            if (click >= 0)
            {
                if (!EnabledAt(click)) return MenuAction.None;
                if (Index != click) Selection = click;
            }
            else if (input.NavEdge != 0)
            {
                do Selection = (Index + count + Math.Sign(input.NavEdge)) % count;
                while (!EnabledAt(Index));
                return MenuAction.None;
            }
            else if (!input.UsePressed || !EnabledAt(Index)) return MenuAction.None;

            if (page == WirePhase.Settings) return Options[Index];
            if (page == WirePhase.Loadout) return Index switch {
                4 => MenuAction.Tier, 5 => MenuAction.NewGame, 6 => MenuAction.Back, _ => MenuAction.Gear
            };
            if (page != WirePhase.SaveLoad) return (paused ? Pause : Title)[Index];
            if (Index == 12) return MenuAction.Back;
            if (Index % 3 == 0) return MenuAction.Load;
            if (Selection < Confirm && data.saveSlots[Slot].occupied)
            {
                Selection += Confirm;
                return MenuAction.None;
            }
            Selection = Index;
            return Index % 3 == 1 ? MenuAction.Save : MenuAction.Delete;
        }
    }
}
