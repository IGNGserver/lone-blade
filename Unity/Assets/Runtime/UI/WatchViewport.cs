using UnityEngine;

namespace Westward
{
    [RequireComponent(typeof(Camera))]
    public sealed class WatchViewport : MonoBehaviour
    {
        const float Width = 640, Height = 360;
        Camera view;
        int width, height;

        void Awake() => view = GetComponent<Camera>();

        public void Fit()
        {
            if (width == Screen.width && height == Screen.height) return;
            width = Screen.width;
            height = Screen.height;
            if (width <= 0 || height <= 0) return;
            var field = Field(width, height);
            view.rect = new Rect(field.x / width, field.y / height, field.width / width, field.height / height);
            view.aspect = Width / Height;
        }

        public static Rect Field(float width, float height)
        {
#if UNITY_WEBGL && !UNITY_EDITOR
            // The page already snapped the CSS field. A fractional devicePixelRatio or a
            // fit-down phone can produce a non-integral backing scale. Do not box it twice.
            if (Mathf.Abs(width * Height / Width - height) <= 1f)
                return new Rect(0, 0, width, height);
#endif
            float scale = Mathf.Min(width / Width, height / Height);
            if (scale >= 1f) scale = Mathf.Floor(scale);
            float w = Width * scale, h = Height * scale;
            return new Rect((width - w) / 2, (height - h) / 2, w, h);
        }

        public bool TryAim(Vector2 screen, out Vector2 point) => TryAim(view.pixelRect, screen, out point);

        public static bool TryAim(Rect rect, Vector2 screen, out Vector2 point)
        {
            point = default;
            if (!rect.Contains(screen)) return false;
            point = new Vector2((screen.x - rect.xMin) * Width / rect.width,
                (rect.yMax - screen.y) * Height / rect.height);
            return true;
        }
    }
}
