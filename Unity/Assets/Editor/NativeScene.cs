using System;
using System.Collections.Generic;
using System.Linq;
using UnityEditor;
using Westward.Data;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;
using Object = UnityEngine.Object;

namespace Westward
{
    public static class NativeScene
    {
        public const string Entry = "Assets/Watch.unity";
        const string Layer = "Assets/Prefabs/SpriteLayer.prefab";
        const string Rig = "Assets/Prefabs/AudioRig.prefab";
        const string Art = "Assets/Config/SpriteCatalog.asset";
        const string Audio = "Assets/Config/SoundBank.asset";
        const string Rules = "Assets/Config/GameRules.asset";
        const string HudFont = "Assets/Config/lxgw-neo-zhisong.ttf";
        const string Enemies = "Assets/Config/EnemyBook.asset";
        const string Rooms = "Assets/Config/RoomBook.asset";
        const string Rewards = "Assets/Config/RewardBook.asset";
        const string ResourcesPath = "Assets/Resources/";
        const string Menu = "Westward Watch/Rebuild/";
        static readonly string[] CueNames = {
            "actor_hit", "campaign_failed", "enemy_warn", "gate_slam", "gate_winch_start",
            "prop_break", "reload_solved", "segment_clear", "shot"
        };

        static void Check(bool ok, string detail)
        {
            if (!ok) throw new InvalidOperationException("Westward Watch: " + detail);
        }

        static T Load<T>(string path) where T : Object
        {
            var asset = AssetDatabase.LoadAssetAtPath<T>(path);
            Check(asset != null, $"Missing {typeof(T).Name} at {path}");
            return asset;
        }

        static T Single<T>(Scene scene) where T : Component
        {
            var found = scene.GetRootGameObjects().SelectMany(root =>
                root.GetComponentsInChildren<T>(true)).ToArray();
            Check(found.Length == 1 && found[0].gameObject.activeInHierarchy,
                "Expected one active " + typeof(T).Name);
            return found[0];
        }

        [MenuItem(Menu + "Validate Native Scene")]
        public static void Validate()
        {
            Check(!EditorApplication.isPlayingOrWillChangePlaymode, "Exit Play mode first.");
            Check(Application.unityVersion == "6000.7.1f1", "Use Unity 6000.7.1f1.");
#if !ENABLE_INPUT_SYSTEM
            throw new InvalidOperationException("Enable Input System Package (New) and restart Unity.");
#else
            var scene = SceneManager.GetSceneByPath(Entry);
            bool opened = !scene.isLoaded;
            if (opened) scene = EditorSceneManager.OpenScene(Entry, OpenSceneMode.Additive);
            try
            {
                ValidateScene(scene);
                Debug.Log("Westward Watch: native scene validation passed.");
            }
            finally
            {
                if (opened) EditorSceneManager.CloseScene(scene, true);
            }
#endif
        }

        static void ValidateScene(Scene scene)
        {
            foreach (var size in new[] { new Vector2(1920, 1080), new Vector2(1600, 720), new Vector2(720, 1280) })
            {
                var rect = WatchViewport.Field(size.x, size.y);
                Check(WatchViewport.TryAim(rect, size / 2, out var middle) && middle == new Vector2(320, 180) &&
                    WatchViewport.TryAim(rect, rect.min, out var corner) && corner == new Vector2(0, 360) &&
                    !WatchViewport.TryAim(rect, rect.min - Vector2.one, out _), "Check pointer projection.");
            }
            Check(scene.isLoaded && EditorBuildSettings.scenes.Any(s => s.enabled && s.path == Entry),
                "Enable Watch.unity in Build Settings.");
            foreach (var root in scene.GetRootGameObjects())
                foreach (var t in root.GetComponentsInChildren<Transform>(true))
                    Check(GameObjectUtility.GetMonoBehavioursWithMissingScriptCount(t.gameObject) == 0,
                        "Missing script on " + t.name);

            var camera = Single<Camera>(scene);
            var view = Single<WatchViewport>(scene);
            var player = Single<WatchPlayer>(scene);
            Check(camera.enabled && camera.CompareTag("MainCamera") && camera.orthographic &&
                Mathf.Approximately(camera.orthographicSize, 180) &&
                camera.transform.position == new Vector3(320, -180, -10) &&
                camera.transform.rotation == Quaternion.identity && camera.cullingMask != 0 &&
                view.gameObject == camera.gameObject && Single<AudioListener>(scene).enabled,
                "Check the 640 x 360 camera and listener.");
            Check(player.name == "GameController" && player.enabled && player.input == Single<WatchInput>(scene) &&
                player.input.viewport == view && player.battlefield == Single<BattlefieldView>(scene) &&
                player.sound == Single<WatchAudio>(scene) && player.hud == Single<WatchHud>(scene) &&
                player.hud.enabled && player.battlefield.enabled && player.sound.enabled,
                "Check GameController references and enabled components.");
            Check(player.hudFont == Load<Font>(HudFont) && player.hudFont.dynamic &&
                "孤锋出关烽火台机关区跳跃滑铲".All(player.hudFont.HasCharacter),
                "Check the dynamic LXGW Neo ZhiSong HUD font and its glyphs.");

            var field = player.battlefield;
            Check(field.layerPrefab != null && field.layerPrefab.sharedMaterial != null &&
                field.layerPrefab == Load<GameObject>(Layer).GetComponent<SpriteRenderer>(),
                "Check SpriteLayer renderer and material.");
            Check(field.catalog == Load<SpriteCatalog>(Art) && field.catalog.frames != null &&
                field.catalog.sheets?.Length == 9 && field.catalog.sheets.All(t => t != null &&
                    t.filterMode == FilterMode.Point && t.mipmapCount == 1), "Check sprite catalog and imports.");
            var names = new HashSet<string> { "-" };
            field.catalog.Visit((key, texture, region) => names.Add(key));
            Battlefield.Paint(new GateRun(), (key, x, y, w, h, flip, color, angle) =>
                Check(names.Contains(key), "Missing initial frame " + key));

            // WatchPlayer adds a single campaign presenter to the existing HUD at runtime.
            var painter = new PixelPainter((key, x, y, w, h, flip, color, angle) =>
                Check(names.Contains(key), "Missing slice frame " + key), names.Contains);
            Check(names.Count == 79, "Expected 78 frames plus the solid pixel.");
            Check(!player.useLegacy && player.campaign == Load<GameRulesAsset>(Rules) &&
                player.Mode == Contracts.CampaignMode.Round2 &&
                player.campaign.Enemies == Load<EnemyBookAsset>(Enemies) &&
                player.campaign.Rooms == Load<RoomBookAsset>(Rooms) &&
                player.campaign.Rewards == Load<RewardBookAsset>(Rewards), "Check campaign references.");
            var report = player.campaign.Validate();
            Check(report.Ok, string.Join("\n", report.Errors));
            var slice = new SliceSession(20261222, player.campaign.Compile());
            slice.Display(new Contracts.InputFrame { Use = true }, false, 0);
            Check(slice.Sim.Frame.World != null && slice.Sim.Blueprint?.RoomId == 1 &&
                Contracts.GameEntry.Matches(Contracts.WatchReadV3.Version, Contracts.WatchReadV3.Count,
                    slice.Hud.Slots), "Expected the first Round 2 room and V3 HUD.");
            painter.Blueprint = slice.Sim.Blueprint;
            painter.Paint(slice.Sim.Frame, slice.Sim.Events);

            var sound = player.sound;
            Check(PrefabUtility.GetPrefabAssetPathOfNearestInstanceRoot(sound.gameObject) == Rig &&
                sound.music != null && sound.effects != null && sound.music != sound.effects &&
                sound.music.enabled && sound.effects.enabled && sound.music.gameObject.activeInHierarchy &&
                sound.effects.gameObject.activeInHierarchy &&
                !sound.music.playOnAwake && !sound.effects.playOnAwake, "Check AudioRig sources.");
            var bank = sound.bank;
            Check(bank == Load<SoundBank>(Audio) && bank.siege != null && bank.cues != null &&
                bank.cues.All(c => c != null) && bank.cues.Length == CueNames.Length &&
                new HashSet<string>(bank.cues.Select(c => c.name)).SetEquals(CueNames),
                "Check siege music and combat clips.");
            foreach (string key in WatchAudio.Wave2Keys)
            {
                var clip = Load<AudioClip>("Assets/Runtime/Audio/Resources/Wave2/" + key + ".ogg");
                Check(clip == Resources.Load<AudioClip>("Wave2/" + key) && clip.channels == 2 &&
                    clip.frequency == 48000 && !bank.cues.Contains(clip), "Check Wave2/" + key);
            }
        }

        static T Config<T>(string path, Action<T> initialize = null) where T : ScriptableObject
        {
            var asset = AssetDatabase.LoadAssetAtPath<T>(path);
            if (asset == null)
            {
                asset = ScriptableObject.CreateInstance<T>();
                initialize?.Invoke(asset);
                AssetDatabase.CreateAsset(asset, path);
            }
            EditorUtility.SetDirty(asset);
            return asset;
        }

        static GameObject SavePrefab(GameObject root, string path)
        {
            var prefab = PrefabUtility.SaveAsPrefabAsset(root, path);
            Object.DestroyImmediate(root);
            Check(prefab != null, "Could not save " + path);
            return prefab;
        }

        static AudioSource Source(Transform parent, string name)
        {
            var source = new GameObject(name).AddComponent<AudioSource>();
            source.transform.SetParent(parent, false);
            source.playOnAwake = false;
            return source;
        }

        [MenuItem(Menu + "Rebuild Native Scene")]
        public static void Rebuild()
        {
            Check(!EditorApplication.isPlayingOrWillChangePlaymode, "Exit Play mode first.");
            Check(Application.unityVersion == "6000.7.1f1", "Use Unity 6000.7.1f1.");
            if (!EditorUtility.DisplayDialog("Rebuild Westward Watch",
                "Replace Watch.unity, SpriteLayer and AudioRig, and relink the config assets? " +
                "Back up any custom edits first.", "Rebuild", "Cancel")) return;
            if (!EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo()) return;

            var frames = Load<TextAsset>(ResourcesPath + "frames.txt");
            var sheets = frames.text.Split('\n').Where(s => !string.IsNullOrWhiteSpace(s))
                .Select(s => s.Split(' ')[0]).Distinct().OrderBy(s => s)
                .Select(name => Load<Texture2D>(ResourcesPath + name + ".png")).ToArray();
            var siege = Load<AudioClip>(ResourcesPath + "gate_siege_45s.ogg");
            var cues = CueNames.Select(name => Load<AudioClip>(ResourcesPath + "Combat/" + name + ".ogg")).ToArray();

            foreach (string folder in new[] { "Config", "Prefabs" })
                if (!AssetDatabase.IsValidFolder("Assets/" + folder)) AssetDatabase.CreateFolder("Assets", folder);
            var defaults = Content.CampaignRules.CreateRound2();
            var campaign = Config<GameRulesAsset>(Rules, x => x.Load(defaults));
            campaign.Enemies = Config<EnemyBookAsset>(Enemies, x => x.Load(defaults));
            campaign.Rooms = Config<RoomBookAsset>(Rooms, x => x.Load(defaults));
            campaign.Rewards = Config<RewardBookAsset>(Rewards, x => x.Load(defaults));
            AssetDatabase.SaveAssetIfDirty(campaign.Enemies);
            AssetDatabase.SaveAssetIfDirty(campaign.Rooms);
            AssetDatabase.SaveAssetIfDirty(campaign.Rewards);
            AssetDatabase.SaveAssetIfDirty(campaign);
            var catalog = Config<SpriteCatalog>(Art);
            catalog.frames = frames;
            catalog.sheets = sheets;
            var bank = Config<SoundBank>(Audio);
            bank.siege = siege;
            bank.cues = cues;
            AssetDatabase.SaveAssetIfDirty(catalog);
            AssetDatabase.SaveAssetIfDirty(bank);

            var scene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
            var layer = SavePrefab(new GameObject("SpriteLayer", typeof(SpriteRenderer)), Layer);
            var rig = new GameObject("AudioRig").AddComponent<WatchAudio>();
            rig.music = Source(rig.transform, "Music");
            rig.effects = Source(rig.transform, "Effects");
            rig.bank = bank;
            var audioPrefab = SavePrefab(rig.gameObject, Rig);

            var camera = new GameObject("Main Camera").AddComponent<Camera>();
            camera.tag = "MainCamera";
            camera.orthographic = true;
            camera.orthographicSize = 180;
            camera.transform.position = new Vector3(320, -180, -10);
            camera.clearFlags = CameraClearFlags.SolidColor;
            camera.backgroundColor = Color.black;
            camera.allowHDR = camera.allowMSAA = false;
            camera.gameObject.AddComponent<AudioListener>();
            var player = new GameObject("GameController").AddComponent<WatchPlayer>();
            player.campaign = campaign;
            player.hudFont = Load<Font>(HudFont);
            player.input = player.gameObject.AddComponent<WatchInput>();
            player.input.viewport = camera.gameObject.AddComponent<WatchViewport>();
            player.battlefield = new GameObject("Battlefield").AddComponent<BattlefieldView>();
            player.battlefield.catalog = catalog;
            player.battlefield.layerPrefab = layer.GetComponent<SpriteRenderer>();
            player.hud = new GameObject("HUD").AddComponent<WatchHud>();
            player.sound = ((GameObject)PrefabUtility.InstantiatePrefab(audioPrefab, scene)).GetComponent<WatchAudio>();

            Check(EditorSceneManager.SaveScene(scene, Entry), "Cannot save " + Entry);
            EditorBuildSettings.scenes = new[] { new EditorBuildSettingsScene(Entry, true) }
                .Concat(EditorBuildSettings.scenes.Where(s => s.path != Entry)).ToArray();
            EditorSceneManager.OpenScene(Entry, OpenSceneMode.Single);
            Validate();
        }
    }
}
