using System;
using UnityEditor;
using UnityEditor.Build;
using UnityEditor.Build.Reporting;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace Westward
{
    // The browser loads the same TTF from the site. Drop only the native reference
    // on Unity's transient WebGL build scene, never from Play or the authored scene.
    internal sealed class WebHudFont : IProcessSceneWithReport
    {
        public int callbackOrder => 0;

        public void OnProcessScene(Scene scene, BuildReport report)
        {
            if (report == null || report.summary.platform != BuildTarget.WebGL || scene.path != NativeScene.Entry)
                return;
            foreach (var root in scene.GetRootGameObjects())
                foreach (var player in root.GetComponentsInChildren<WatchPlayer>(true))
                    player.hudFont = null;
        }
    }

    internal sealed class PixelArt : AssetPostprocessor
    {
        void OnPreprocessTexture()
        {
            if (!assetPath.StartsWith("Assets/Resources/")) return;
            var texture = (TextureImporter)assetImporter;
            texture.textureType = TextureImporterType.Default;
            texture.npotScale = TextureImporterNPOTScale.None;
            texture.maxTextureSize = 2048;
            texture.mipmapEnabled = false;
            texture.textureCompression = TextureImporterCompression.Uncompressed;
            texture.filterMode = FilterMode.Point;
        }
    }

    public static class WebBuild
    {
        public static void Build()
        {
            if (Application.unityVersion != "6000.7.1f1" ||
                EditorUserBuildSettings.activeBuildTarget != BuildTarget.WebGL ||
                !BuildPipeline.IsBuildTargetSupported(BuildTargetGroup.WebGL, BuildTarget.WebGL))
                throw new InvalidOperationException("Use Unity 6000.7.1f1 with Web Build Support.");

            NativeScene.Validate();

            PlayerSettings.productName = "孤锋出关";
            PlayerSettings.companyName = "IGNGserver";
            PlayerSettings.WebGL.compressionFormat = WebGLCompressionFormat.Disabled;
            PlayerSettings.WebGL.threadsSupport = false;
            PlayerSettings.runInBackground = false;
            var report = BuildPipeline.BuildPlayer(new BuildPlayerOptions {
                target = BuildTarget.WebGL, scenes = new[] { NativeScene.Entry },
                locationPathName = Environment.GetEnvironmentVariable("WATCH_OUTPUT"),
                options = BuildOptions.None
            });
            if (report.summary.result != BuildResult.Succeeded)
                throw new InvalidOperationException("Web build failed: " + report.summary.result);
        }
    }
}
