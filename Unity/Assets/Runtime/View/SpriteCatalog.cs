using System;
using System.Collections.Generic;
using UnityEngine;

namespace Westward
{
    [CreateAssetMenu(menuName = "Westward Watch/Sprite Catalog")]
    public sealed class SpriteCatalog : ScriptableObject
    {
        public TextAsset frames;
        public Texture2D[] sheets;

        // Frame coordinates in the source clips start at the upper left.
        public void Visit(Action<string, Texture2D, Rect> add)
        {
            var textures = new Dictionary<string, Texture2D>();
            foreach (var sheet in sheets) textures.Add(sheet.name, sheet);
            var names = new HashSet<string>();
            foreach (string line in frames.text.Split('\n'))
            {
                if (string.IsNullOrWhiteSpace(line)) continue;
                var f = line.Split(' ', StringSplitOptions.RemoveEmptyEntries);
                if (f.Length != 6 || !textures.TryGetValue(f[0], out var sheet) || !names.Add(f[1]))
                    throw new FormatException("Invalid or duplicate sprite: " + line);
                int x = int.Parse(f[2]), y = int.Parse(f[3]), w = int.Parse(f[4]), h = int.Parse(f[5]);
                if (x < 0 || y < 0 || w < 1 || h < 1 || x + w > sheet.width || y + h > sheet.height)
                    throw new FormatException("Outside texture: " + line);
                add(f[1], sheet, new Rect(x, sheet.height - y - h, w, h));
            }
        }
    }
}
