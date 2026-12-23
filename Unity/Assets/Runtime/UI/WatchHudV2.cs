using UnityEngine;
using Westward.Contracts;
using H = Westward.Contracts.HudSlots;

namespace Westward
{
    // Presentation only. The input owner decides when to use PickAt and consumes the edge.
    public sealed class WatchHudV2 : MonoBehaviour
    {
        static readonly Color Ink = new Color(.035f, .06f, .11f, .91f);
        static readonly Color Gold = new Color(1f, .84f, .54f);
        static readonly Color Red = new Color(.63f, .21f, .13f);
        static readonly string[] Districts = { "Inner City", "Barracks", "West Gate" };
        // Keep the Editor fallback ASCII until an imported native font is available.
        static readonly string[] Rooms = { "Curfew", "Alley", "Lantern Market", "Barricade",
            "Muster", "Drill Yard", "Drum Lane", "Night Watch", "Barbican", "Arrow Tower", "Portcullis", "West Gate" };
        static readonly string[] Tiers = { "First watch", "Second watch", "Third watch" };
        static readonly string[] Difficulty = {
            "Escape to open the second watch.",
            "Rooms 3-11: extra axe in final waves. Escape to open the third watch.",
            "Extra axes, 15% shorter enemy recovery, falling fire every 7s."
        };
        static readonly string[] Causes = { "gunshot", "axe", "shield", "bayonet", "command shot", "falling fire", "brazier", "barrel" };
        static readonly string[] Rewards = {
            "-", "Vitality", "Firepower", "Tempo", "Agility",
            "Bell\nCounter 0.8 -> 1.1s", "Quickbelt\nCounter hit +2 rounds\nFull ends reload",
            "Fire wedge\nYour barrels / braziers\n+10 vs enemies", "Heart mirror\nFirst hit per room\n-8 damage, min 1",
            "Echo shot\nCounter echoes half base\nto a visible foe within 90",
            "Travel boots\nPerfect walking dodge\n-0.4s roll cooldown",
            "Medicine\n+20 HP now", "Ammo\nFirst reload instant\nnext room", "Ward\n-5 damage next hit"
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
            public Report result = null;
            public Options settings = null;
        }

        Meta meta = new Meta();
        int? revision;
        int gain, gainFrames;

        string CardText(int id)
        {
            if (id < 1 || id >= Rewards.Length) return "-";
            if (id > 4) return Rewards[id];
            int rank = meta.ranks?.Length >= id ? meta.ranks[id - 1] : 0;
            int hp = slots[H.MaxHp], damage = 10 + rank * 2, delay = 19 - rank * 2, roll = 81 - rank * 9;
            return Rewards[id] + "\n" + (id switch
            {
                1 => $"Max HP {hp} -> {hp + 15}\n+15 HP now",
                2 => $"Base damage\n{damage} -> {damage + 2}",
                3 => $"Shot ticks {delay} -> {delay - 2}\nReload -6 / empty -9",
                _ => $"Roll ticks {roll} -> {roll - 9}\nWalk +8 / depth +4"
            });
        }

        string Gear(int i)
        {
            string card = i == 2 ? "Short gun\n+3 within 100, else -2\nBefore counter bonus" : Rewards[Items[i]];
            bool owned = meta.unlocked != null && System.Array.IndexOf(meta.unlocked, Items[i]) >= 0;
            string state = owned ? (i < 2 ? "In draft" : meta.weapon == 2 ? "Equipped" : "Available") :
                $"{Costs[i]} seals" + (slots[H.Seals] < Costs[i] ? " (need more)" : "");
            return $"{card}\n\n{state}";
        }

        readonly int[] slots = new int[H.Count];
        readonly BrowserHudHost browser = new BrowserHudHost();
        bool visible;
        GUIStyle label;

        public void Present(HudModel model, bool hosted = false)
        {
            visible = model != null && !hosted && model.Slots[H.Ver] == H.Version;
            if (!hosted) browser.Reset();
            if (visible)
            {
                if (revision != model.MetaRevision && !string.IsNullOrEmpty(model.MetaJson))
                {
                    revision = model.MetaRevision;
                    meta = new Meta();
                    try { JsonUtility.FromJsonOverwrite(model.MetaJson, meta); }
                    catch (System.ArgumentException) { meta = new Meta(); }
                }
                if (slots[H.Ver] == H.Version && model.Slots[H.Seals] > slots[H.Seals])
                {
                    gain = model.Slots[H.Seals] - slots[H.Seals];
                    gainFrames = 36;
                }
                else if (gainFrames > 0) gainFrames--;
                System.Array.Copy(model.Slots, slots, H.Count);
            }
            else if (model != null && hosted) browser.Present(model);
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
            label ??= new GUIStyle(GUI.skin.label) { alignment = TextAnchor.MiddleCenter, padding = new RectOffset() };
            var previous = GUI.matrix;
            var tint = GUI.color;
            var field = WatchViewport.Field(Screen.width, Screen.height);
            float scale = field.width / 640f;
            GUI.matrix = Matrix4x4.TRS(new Vector3(field.x, field.y, 0), Quaternion.identity, new Vector3(scale, scale, 1));
            try
            {
                var phase = (WirePhase)slots[H.Phase];
                if (Has(HudFlags.Paused))
                {
                    Fill(new Rect(0, 0, 640, 360), Ink);
                    Text(0, 112, 640, "Paused", 28, true);
                    Text(0, 159, 640, Summary());
                    Text(0, 208, 640, "Esc / Start to resume", 16, true);
                    Settings();
                }
                else if (phase == WirePhase.Combat || phase == WirePhase.ExitReady) Play(phase);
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

        static void Bar(float x, float y, float width, int hp, int max)
        {
            Fill(new Rect(x, y, width, 5), Color.black);
            Fill(new Rect(x, y, width * Mathf.Clamp01((float)hp / Mathf.Max(1, max)), 5), Red);
        }

        void Text(float x, float y, float width, string text, int size = 13, bool gold = false, float height = 28)
        {
            label.fontSize = size;
            label.normal.textColor = gold ? Gold : Color.white;
            GUI.Label(new Rect(x, y, width, height), text, label);
        }

        static string Room(int number)
        {
            int index = Mathf.Clamp(number, 1, 12) - 1;
            return $"{Districts[index / 4]} {index % 4 + 1}/4 - {Rooms[index]}";
        }

        string Summary() => $"{Room(slots[H.Room])}     Kills {slots[H.Kills]}     HP {slots[H.Hp]}/{slots[H.MaxHp]}     Seals {slots[H.Seals]}";

        void Play(WirePhase phase)
        {
            bool exit = phase == WirePhase.ExitReady;
            Fill(new Rect(6, 6, 628, 69), Ink);
            Text(12, 6, 158, $"HP {slots[H.Hp]} / {slots[H.MaxHp]}");
            Bar(24, 32, 134, slots[H.Hp], slots[H.MaxHp]);
            int capacity = Mathf.Clamp(slots[H.Capacity], 1, 12);
            for (int i = 0; i < capacity; i++)
                Fill(new Rect(24 + i * 136f / capacity, 48, 136f / capacity - 4, 9), i < slots[H.Ammo] ? Gold : Color.black);
            if (Has(HudFlags.Reloading)) Text(12, 54, 158, "Reloading", 11);
            Text(165, 8, 310, Room(slots[H.Room]) + (exit ? " - Clear" : " - Fight"), 14, true);
            string action = exit ? (Has(HudFlags.NearExit) ? "Confirm to leave" : "Move right to exit") :
                $"Enemies {slots[H.Enemies]}" + (Has(HudFlags.HazardLock) ? "  /  Hazard locked" : "");
            if (!exit && Has(HudFlags.HazardLock))
            {
                Fill(new Rect(196, 39, 248, 22), Red);
                for (int i = 0; i < 5; i++)
                {
                    Fill(new Rect(197 + i * 2, 40 + i * 2, 4, 21 - i * 4), Gold);
                    Fill(new Rect(439 - i * 2, 40 + i * 2, 4, 21 - i * 4), Gold);
                }
            }
            Text(165, 36, 310, action);
            int roll = slots[H.RollTicks];
            Text(470, 8, 162, roll > 0 ? $"Roll {Mathf.Ceil(roll / 6f) / 10f:F1}s" : "Roll ready", 14, true);
            Text(470, 29, 162, $"Kills {slots[H.Kills]}   Esc pause", 12);
            string plus = gainFrames > 0 ? $"  +{gain}" : "";
            Text(470, 49, 162, $"Seals {slots[H.Seals]}{plus}", 12, plus.Length > 0 && meta.settings?.reducedFlash != true);
            bool boss = slots[H.BossMax] > 0;
            if (boss)
            {
                Fill(new Rect(174, 76, 292, 32), Ink);
                Text(174, 74, 292, $"Gate Commander  {slots[H.BossHp]} / {slots[H.BossMax]}");
                Bar(174, 103, 292, slots[H.BossHp], slots[H.BossMax]);
                Fill(new Rect(319, 102, 2, 7), Gold);
            }
            if (slots[H.CounterTicks] > 0)
            {
                int y = boss ? 110 : 77;
                Fill(new Rect(224, y, 192, 28), Ink);
                Text(224, y, 192, $"<> Counter x2  {Mathf.Ceil(slots[H.CounterTicks] / 6f) / 10f:F1}s", 16, true);
            }
        }

        int Tier => Mathf.Clamp(slots[H.Tier], 0, 2);
        string Heading() => $"{Tiers[Tier]}    {(meta.weapon == 2 ? "Short gun" : "Firelock")}    Seals {slots[H.Seals]}";
        static string Clock(int ticks) => $"{ticks / 3600}:{ticks / 60 % 60:00}";

        void Settings()
        {
            var s = meta.settings;
            if (s != null)
                Text(0, 299, 640, $"Sound {(s.mute ? "off" : "on")}    Flash {(s.reducedFlash ? "low" : "normal")}    Shake {(s.noShake ? "off" : "on")}");
        }

        void Menu(WirePhase phase)
        {
            bool loadout = phase == WirePhase.Loadout;
            if (loadout || phase == WirePhase.Draft)
            {
                Fill(new Rect(22, 24, 596, 312), Ink);
                Text(0, 35, 640, loadout ? "Loadout" : "Choose one", 25, true);
                int next = slots[H.Room] + 1;
                int floor = next == 5 || next == 9 || next == 12 ? 60 : 40;
                Text(0, 65, 640, loadout ? Heading() : $"Next: {Room(next)}    HP floor {floor}%    Seals {slots[H.Seals]}");
                if (loadout) Text(0, 84, 640, Difficulty[Tier], 12);
                for (int i = 0; i < 3; i++)
                {
                    var r = Card(i);
                    bool selected = slots[H.Selection] == i;
                    Fill(r, selected ? Red : Color.black);
                    Fill(new Rect(r.x, r.y, r.width, 2), selected ? Gold : Color.gray);
                    Text(r.x, r.y, r.width, loadout ? Gear(i) : CardText(slots[H.CardA + i]), 13, selected, r.height);
                }
                Text(0, 258, 640, loadout ? "Left / Right: gear or start    Esc / Start: difficulty" :
                    "Left / Right to choose    E / Y to confirm    or click a card");
                if (loadout) Text(0, 286, 640, slots[H.Selection] < 0 ? "E / Y: start" : "E / Y: confirm gear", 12, true);
                return;
            }
            bool title = phase == WirePhase.Title;
            Fill(new Rect(46, 44, 548, 290), Ink);
            Text(0, 60, 640, Heading());
            Text(0, 95, 640, title ? "Gu Feng Chu Guan" : phase == WirePhase.Won ? "Beyond the gate" : "Fallen", 28, true);
            Text(0, 138, 640, title ? "Escape through the west gate before dawn." : Summary());
            if (!title && meta.result != null)
            {
                var result = meta.result;
                Text(0, 165, 640, $"Time {Clock(result.timeTicks)}    Counters {result.counters}    Seals +{result.seals}", 14, true);
                string note = phase == WirePhase.Lost && meta.cause >= 0 && meta.cause < Causes.Length ?
                    "Fell to " + Causes[meta.cause] : "";
                if (meta.bestRoom > 0) note += $"    Best room {meta.bestRoom}";
                if (meta.best?.Length > Tier && meta.best[Tier] > 0) note += "    Best " + Clock(meta.best[Tier]);
                Text(0, 193, 640, note);
            }
            string action = slots[H.Selection] == 1 ? "Loadout" : title ? "Start" : "Retry";
            Text(0, 229, 640, $"E / Enter / Y    {action}", 17, true);
            Text(0, 264, 640, title ? "Left / Right: loadout    WASD move    F fire    Space roll" :
                slots[H.Selection] < 0 ? "New run from room 1" : "Left / Right    Retry or loadout", 12);
            if (title) Settings();
        }
    }

    // M0 connects this presenter only alongside the M4 V2 exports. The V1 path stays intact.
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
