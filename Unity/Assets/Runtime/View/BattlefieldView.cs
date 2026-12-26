using System.Collections.Generic;
using UnityEngine;
using Westward.Contracts;

namespace Westward
{
    public sealed class BattlefieldView : MonoBehaviour
    {
        public SpriteCatalog catalog;
        public SpriteRenderer layerPrefab;

        readonly Dictionary<string, Sprite> art = new Dictionary<string, Sprite>();
        readonly List<SpriteRenderer> layers = new List<SpriteRenderer>();
        Draw draw;
        PixelPainter painter;
        int used;

        void Awake()
        {
            catalog.Visit(Add);
            Add("-", Texture2D.whiteTexture, new Rect(0, 0, 1, 1));
            draw = Place;
            painter = new PixelPainter(Place, art.ContainsKey);
        }

        void Add(string key, Texture2D texture, Rect rect)
        {
            var sprite = Sprite.Create(texture, rect, new Vector2(.5f, .5f), 1, 0, SpriteMeshType.FullRect);
            sprite.name = key;
            art.Add(key, sprite);
        }

        void OnDestroy()
        {
            foreach (var sprite in art.Values) Destroy(sprite);
        }

        public void Render(GateRun run)
        {
            used = 0;
            Battlefield.Paint(run, draw);
            HideUnused();
        }

        public void BeginRun() => painter.BeginRun();

        public void Render(Frame frame, IReadOnlyList<SimEvent> events = null,
            IReadOnlyList<Sim.CombatSim.Spawn> markers = null, bool reducedFlash = false,
            RoomBlueprint blueprint = null, bool noShake = false)
        {
            used = 0;
            painter.ReducedFlash = reducedFlash;
            painter.NoShake = noShake;
            painter.Blueprint = blueprint;
            painter.Paint(frame, events);
            if (frame.World == null && markers != null)
                foreach (var marker in markers)
                {
                    float reach = Mathf.Clamp(marker.At - frame.Tick, 0, 45) / 3f;
                    Place("-", marker.X, marker.Y, 24, 3, false, 0x381b19ff, 0);
                    Place("-", marker.X, marker.Y, 20, 1, false, 0xffcf73ff, 0);
                    Place("-", marker.X, marker.Y - 6 - reach, 6, 6, false, 0xffcf73ff, 45);
                }
            HideUnused();
        }

        void HideUnused()
        {
            for (int i = used; i < layers.Count; i++) layers[i].enabled = false;
        }

        void Place(string name, float x, float y, float w, float h, bool flip, uint color, float angle)
        {
            if (layers.Count == used)
            {
                var layer = Instantiate(layerPrefab, transform, false);
                layer.sortingOrder = layerPrefab.sortingOrder + used;
                layers.Add(layer);
            }
            var item = layers[used++];
            item.enabled = true;
            item.sprite = art[name];
            item.flipX = flip;
            item.color = new Color32((byte)(color >> 24), (byte)(color >> 16), (byte)(color >> 8), (byte)color);
            item.transform.SetLocalPositionAndRotation(new Vector3(x, -y, 0), Quaternion.Euler(0, 0, -angle));
            item.transform.localScale = new Vector3(w / item.sprite.rect.width, h / item.sprite.rect.height, 1);
        }
    }
}
