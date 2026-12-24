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
#if !UNITY_WEBGL || UNITY_EDITOR
            state = hosted ? null : run;
#else
            state = null; // No embedded TTF in a Web build. The host owns the error panel.
#endif
            if (hosted) BrowserHost.Present(run);
        }

        internal static GUIStyle MakeLabel()
        {
            // The HUD is a sibling of the controller. Resolve its scene binding
            // once on the first native repaint. Never load a second font.
            var player = Object.FindAnyObjectByType<WatchPlayer>();
            if (player == null || player.hudFont == null)
                throw new System.InvalidOperationException("Missing WatchPlayer.hudFont");
            return new GUIStyle(GUI.skin.label) {
                font = player.hudFont, alignment = TextAnchor.MiddleCenter,
                padding = new RectOffset(), wordWrap = false, richText = false
            };
        }

        void OnGUI()
        {
            if (state == null || Event.current.type != EventType.Repaint) return;
            label ??= MakeLabel();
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
            var title = state.Paused ? "暂停" : state.Stage == Phase.Won ? "顺利出关" :
                state.Stage == Phase.Lost ? "城门失守" : "孤锋出关";
            Text(100, 110, 440, title, 26, true);
            Text(100, 149, 440, state.Stage == Phase.Title ? "护送小满，守住城门 45 秒" :
                $"击败  {state.Kills}     体力  {state.Life}");
            var action = state.Paused ? "继续" : state.Stage == Phase.Title ? "开始" : "重试";
            Text(100, 182, 440, $"回车 / E / 点击{action}", 16, true);
            Text(100, 219, 440, "WASD 移动　鼠标 / F 开火　空格翻滚　Esc 暂停", 12);
        }

        void Play()
        {
            Panel(10, 10, 620, 66);
            string objective = state.Stage switch
            {
                Phase.Meet => "找到小满",
                Phase.Escort => state.Enemies.Count > 0 ? $"击败追兵　剩余 {state.Enemies.Count} 人" : "进入城门",
                Phase.Winch => "启动绞盘",
                Phase.Defend => $"守住城门 {Mathf.CeilToInt(state.Remaining)} 秒",
                _ => "出城突围"
            };
            Text(14, 14, 150, $"体力  {state.Life}");
            Text(160, 14, 320, objective, 16, true);
            Text(480, 14, 145, state.Reload > 0 ? "装填中" : $"弹药  {state.Ammo} / {GateRun.Magazine}");
            var hint = state.Warn ? "落火将至，离开红区" : state.CanSupply ? "E 取补给" :
                state.CanUse ? "E 交互" : state.Stage == Phase.Defend && !state.Supplied ?
                "右侧有补给" : "E 装填　F 持续开火";
            Text(14, 40, 150, $"击败  {state.Kills}", 12);
            Text(160, 40, 320, hint, 12);
            Text(480, 40, 145, state.Rest > 0 ? "翻滚冷却中" : "空格翻滚", 12);
        }
    }
}
