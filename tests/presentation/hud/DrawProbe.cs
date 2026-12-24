// A draw-call recorder, not an Editor or a font rasterizer. Compile only via verify.py.
using System;
using System.Collections.Generic;
using System.Reflection;
using System.Text.Json;

namespace UnityEngine
{
    class Object
    {
        static readonly Westward.WatchPlayer Player = new Westward.WatchPlayer();
        public static T FindAnyObjectByType<T>() where T : class => Player as T;
    }
    public class MonoBehaviour { public T GetComponent<T>() where T : new() => new T(); }
    public class RequireComponent : Attribute { public RequireComponent(Type t) { } }
    public class Camera { public Rect rect, pixelRect; public float aspect; }
    public struct Vector3 { public Vector3(float x, float y, float z) { } }
    public struct Vector2
    {
        public float x, y;
        public Vector2(float x, float y) { this.x = x; this.y = y; }
    }
    public struct Quaternion { public static Quaternion identity => default; }
    public struct Matrix4x4
    {
        public static Matrix4x4 TRS(Vector3 p, Quaternion q, Vector3 s) => default;
    }
    public struct Rect
    {
        public float x, y, width, height;
        public Rect(float x, float y, float width, float height)
        {
            this.x = x; this.y = y; this.width = width; this.height = height;
        }
        public float xMin => x;
        public float yMax => y + height;
        public bool Contains(Vector2 v) => v.x >= x && v.x < x + width && v.y >= y && v.y < yMax;
    }
    public struct Color
    {
        public Color(float r, float g, float b, float a = 1) { }
        public static Color white, black, gray;
    }
    public class Font { }
    public class RectOffset { }
    public enum TextAnchor { MiddleCenter }
    public class GUIStyle
    {
        public Font font;
        public int fontSize;
        public TextAnchor alignment;
        public RectOffset padding;
        public bool wordWrap, richText;
        public GUIStyle normal => this;
        public Color textColor;
        public GUIStyle(GUIStyle style) { }
    }
    public static class Texture2D { public static object whiteTexture; }
    public enum EventType { Layout, Repaint }
    public class Event { public static Event current = new Event(); public EventType type; }
    public static class Screen { public static int width = 1280, height = 720; }
    public static class Time { public static float unscaledTime; }
    public static class Mathf
    {
        public static float Clamp01(float n) => Math.Clamp(n, 0, 1);
        public static int Clamp(int n, int a, int b) => Math.Clamp(n, a, b);
        public static float Lerp(float a, float b, float t) => a + (b - a) * Clamp01(t);
        public static int Max(int a, int b) => Math.Max(a, b);
        public static float Min(float a, float b) => Math.Min(a, b);
        public static float Floor(float x) => MathF.Floor(x);
        public static float Abs(float x) => Math.Abs(x);
        public static int CeilToInt(float x) => (int)Math.Ceiling(x);
    }
    public class Skin { public GUIStyle label = new GUIStyle(null); }
    public static class GUI
    {
        public static Skin skin = new Skin();
        public static Matrix4x4 matrix;
        public static Color color;
        public static readonly List<(Rect box, string text, int size)> Labels = new();
        public static readonly HashSet<(int size, float width, float height, string text)> Samples = new();
        public static void Label(Rect box, string text, GUIStyle style)
        {
            if (style.font != Object.FindAnyObjectByType<Westward.WatchPlayer>().hudFont)
                throw new Exception("Missing bound font on native draw");
            if (box.x < 0 || box.x + box.width > 640 || box.y < 0 || box.yMax > 360 ||
                text == null || text.Contains("\u71e7") || text.Contains("\u9631"))
                throw new Exception("Invalid native label: " + text);
            Samples.Add((style.fontSize, box.width, box.height, text));
            Labels.Add((box, text, style.fontSize));
        }
        public static void DrawTexture(Rect box, object texture) { }
    }
    public static class JsonUtility
    {
        public static void FromJsonOverwrite(string json, object target)
        {
            var fields = target.GetType().GetFields(BindingFlags.Instance | BindingFlags.Public);
            var parsed = JsonSerializer.Deserialize(json, target.GetType(), new JsonSerializerOptions { IncludeFields = true });
            foreach (var field in fields) field.SetValue(target, field.GetValue(parsed));
        }
    }
}

namespace Westward
{
    public sealed class WatchPlayer { public readonly UnityEngine.Font hudFont = new UnityEngine.Font(); }
    public sealed class WatchInput
    {
        public bool Hosted;
        public int Sends;
        public Contracts.HudModel Last;
        public void PresentV3(Contracts.HudModel model) { Last = model; Sends++; }
    }
    public static class BrowserHost { public static void Present(GateRun run) { } }
}
