using System;
using UnityEditor;
using UnityEditor.Build.Reporting;
using UnityEngine;

namespace Westward
{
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
