using UnityEngine;

namespace Westward
{
    // Draw in the same 640 x 360 space as the battlefield. Input stays in WatchInput.
    public sealed class WatchHud : MonoBehaviour
    {
        public Color accent = new Color(1f, .82f, .47f);
        public Color panel = new Color(.09f, .06f, .075f, .92f);
        GateRun state;
        GUIStyle label;

        public void Present(GateRun run, bool hosted)
        {
            state = hosted ? null : run;
            if (hosted) BrowserHost.Present(run);
        }

        void OnGUI()
        {
            if (state == null || Event.current.type != EventType.Repaint) return;
            label ??= new GUIStyle(GUI.skin.label) { alignment = TextAnchor.MiddleCenter };
            var previous = GUI.matrix;
            var tint = GUI.color;
            var field = WatchViewport.Field(Screen.width, Screen.height);
            float scale = field.width / 640f;
            var origin = new Vector3(field.x, field.y, 0);
            GUI.matrix = Matrix4x4.TRS(origin, Quaternion.identity, new Vector3(scale, scale, 1));
            try
            {
                if (state.Menu || state.Paused) Menu();
                else Play();
            }
            finally
            {
                GUI.matrix = previous;
                GUI.color = tint;
            }
        }

        void Panel(float x, float y, float w, float h)
        {
            GUI.color = panel;
            GUI.DrawTexture(new Rect(x, y, w, h), Texture2D.whiteTexture);
            GUI.color = accent;
            GUI.DrawTexture(new Rect(x, y, w, 2), Texture2D.whiteTexture);
            GUI.color = Color.white;
        }

        void Text(float x, float y, float w, string text, int size = 13, bool gold = false)
        {
            label.fontSize = size;
            label.normal.textColor = gold ? accent : Color.white;
            GUI.Label(new Rect(x, y, w, 36), text, label);
        }

        void Menu()
        {
            Panel(100, 92, 440, 176);
            var title = state.Paused ? "Paused" : state.Stage == Phase.Won ? "Beyond the gate" :
                state.Stage == Phase.Lost ? "The gate has fallen" : "Westward Watch";
            Text(100, 110, 440, title, 26, true);
            Text(100, 149, 440, state.Stage == Phase.Title ? "Escort Xiaoman. Hold the gate for 45 seconds." :
                $"Defeated  {state.Kills}     Health  {state.Life}");
            var action = state.Paused ? "resume" : state.Stage == Phase.Title ? "start" : "retry";
            Text(100, 182, 440, $"Enter / E / click to {action}", 16, true);
            Text(100, 219, 440, "WASD  move     Mouse / F  fire     Space  roll     Esc  pause", 12);
        }

        void Play()
        {
            Panel(10, 10, 620, 66);
            string objective = state.Stage switch
            {
                Phase.Meet => "Reach Xiaoman",
                Phase.Escort => state.Enemies.Count > 0 ? $"Defeat pursuers  {state.Enemies.Count}" : "Enter the gate",
                Phase.Winch => "Start the winch",
                Phase.Defend => $"Hold the gate  {Mathf.CeilToInt(state.Remaining)}s",
                _ => "Escape through the gate"
            };
            Text(14, 14, 150, $"Health  {state.Life}");
            Text(160, 14, 320, objective, 16, true);
            Text(480, 14, 145, state.Reload > 0 ? "Reloading..." : $"Ammo  {state.Ammo} / {GateRun.Magazine}");
            var hint = state.Warn ? "Incoming fire! Leave the red zone" : state.CanSupply ? "E  take supplies" :
                state.CanUse ? "E  interact" : state.Stage == Phase.Defend && !state.Supplied ?
                "Supplies on the right" : "E  reload   /   F  auto-fire";
            Text(14, 40, 150, $"Kills  {state.Kills}", 12);
            Text(160, 40, 320, hint, 12);
            Text(480, 40, 145, state.Rest > 0 ? "Roll cooling" : "Space  roll", 12);
        }
    }
}
