// Standalone .NET console check. Compile beside the UI sources and Unity references.
// Define UNITY_WEBGL for both the UI and test to check browser backing-store sizes.
using System;
using UnityEngine;
using Westward;

static class ViewportChecks
{
    static void Check(bool valid, string message)
    {
        if (!valid) throw new Exception(message);
    }

    static void Main()
    {
        int count = 0;
        foreach (int width in new[] { 320, 640, 720, 1280, 1365, 1920, 2560 })
        foreach (int height in new[] { 360, 720, 1080, 1280 })
        {
            var field = WatchViewport.Field(width, height);
            Check(Math.Abs(field.width / field.height - 16f / 9) < .0001f &&
                Math.Abs(field.center.x - width * .5f) < .001f &&
                Math.Abs(field.center.y - height * .5f) < .001f, "aspect or centering");
            foreach (float x in new[] { 0f, .25f, .5f, .999f })
            foreach (float y in new[] { 0f, .1f, .5f, .9f })
            {
                var screen = new Vector2(field.x + field.width * x, field.y + field.height * y);
                Check(WatchViewport.TryAim(field, screen, out var point) &&
                    Math.Abs(point.x - x * 640) < .001f && Math.Abs(point.y - (1 - y) * 360) < .001f, "aim");
                count++;
            }
            Check(!WatchViewport.TryAim(field, field.min - Vector2.one, out _) &&
                !WatchViewport.TryAim(field, field.max, out _), "letterbox");
        }
        foreach (var (w, h, expected) in new[] { (1190,710,640), (1280,720,1280), (568,320,568),
            (320,568,320), (1600,1000,1280) })
        {
            Rect field = WatchViewport.Field(w, h);
            Check(field.width == expected, "integer scale or fit");
            Vector2 At(float x) => new Vector2(field.x + x * field.width / 640, field.center.y);
            Check(WatchHudV2.PickAt(field, At(-1)) == 0 && WatchHudV2.PickAt(field, At(641)) == 0, "bar");
            for (int col = 0; col < 3; col++)
                Check(WatchHudV2.PickAt(field, At(128 + 192 * col)) == col + 1, "card");
            Check(WatchHudV2.PickAt(field, At(224)) == 0, "gap");
        }
#if UNITY_WEBGL && !UNITY_EDITOR
        Check(WatchViewport.Field(780, 439).width == 780 && WatchViewport.Field(960, 540).width == 960,
            "browser field snapped twice");
#else
        Check(WatchViewport.Field(960, 540).width == 640, "native must snap");
#endif
        Console.WriteLine($"PASS: {count} aim samples, native card hits, scaling and off-field rejection");
    }
}
