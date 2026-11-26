using System;
using System.IO;
using Flint.Host;
using UnityEditor;
using UnityEditor.Build;
using UnityEditor.Build.Reporting;
using UnityEditor.SceneManagement;
using UnityEngine;

namespace Flint.Benchmarks.Editor
{
    /// <summary>
    /// Generates the render benchmark scene and builds a standalone player that runs it.
    /// <c>-executeMethod Flint.Benchmarks.Editor.BenchmarkBuild.BuildMacOS</c>; the player then runs with
    /// <c>-flintBenchOut results.json</c>. Player settings touched by the build are restored afterwards.
    /// </summary>
    public static class BenchmarkBuild
    {
        /// <summary>Location of the generated scene.</summary>
        public const string ScenePath = "Assets/Benchmarks/Bench.unity";
        private const string MaterialFolder = "Assets/Benchmarks/Materials";
        private const string Output = "Builds/Bench/FlintBench.app";

        /// <summary>Writes the benchmark scene: a camera and the runner with both Flint materials.</summary>
        [MenuItem("Flint/Benchmarks/Create Scene")]
        public static void CreateScene()
        {
            var mesh = LoadOrCreateMaterial("FlintSprite", SpriteMeshRenderer.ShaderName);
            var instanced = LoadOrCreateMaterial("FlintSpriteInstanced", "Flint/SpriteInstanced");
            var scene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);

            var camera = new GameObject("Camera").AddComponent<Camera>();
            camera.orthographic = true;
            camera.orthographicSize = 60;
            camera.clearFlags = CameraClearFlags.SolidColor;
            camera.backgroundColor = Color.black;
            camera.transform.position = new Vector3(0, 0, -10);
            camera.allowHDR = false;
            camera.allowMSAA = false;

            new GameObject("Bench").AddComponent<BenchRunner>().Configure(mesh, instanced, camera);
            EditorSceneManager.SaveScene(scene, ScenePath);
        }

        /// <summary>Builds the macOS benchmark player with Mono (IL2CPP for macOS is not installed here).</summary>
        public static void BuildMacOS()
        {
            var code = 1;
            var target = NamedBuildTarget.Standalone;
            var backend = PlayerSettings.GetScriptingBackend(target);
            var frameTiming = PlayerSettings.enableFrameTimingStats;
            var mode = PlayerSettings.fullScreenMode;
            var width = PlayerSettings.defaultScreenWidth;
            var height = PlayerSettings.defaultScreenHeight;
            var development = EditorUserBuildSettings.development;
            var background = PlayerSettings.runInBackground;
            var stripping = PlayerSettings.GetManagedStrippingLevel(target);
            var strippingArgument = Environment.GetCommandLineArgs();
            var strippingOverride = Array.IndexOf(strippingArgument, "-flintStripping");
            try
            {
                CreateScene();
                PlayerSettings.SetScriptingBackend(target, ScriptingImplementation.Mono2x);
                PlayerSettings.enableFrameTimingStats = true;
                PlayerSettings.runInBackground = true;
                if (strippingOverride >= 0)
                    PlayerSettings.SetManagedStrippingLevel(target, (ManagedStrippingLevel)Enum.Parse(typeof(ManagedStrippingLevel), strippingArgument[strippingOverride + 1]));
                PlayerSettings.fullScreenMode = FullScreenMode.Windowed;
                PlayerSettings.defaultScreenWidth = 1280;
                PlayerSettings.defaultScreenHeight = 720;
                EditorUserBuildSettings.development = false;
                var report = BuildPipeline.BuildPlayer(new BuildPlayerOptions
                {
                    scenes = new[] { ScenePath },
                    locationPathName = Output,
                    target = BuildTarget.StandaloneOSX,
                    targetGroup = BuildTargetGroup.Standalone,
                    options = BuildOptions.StrictMode,
                });
                code = report.summary.result == BuildResult.Succeeded ? 0 : 1;
            }
            catch (Exception exception)
            {
                Debug.LogException(exception);
            }
            finally
            {
                PlayerSettings.SetScriptingBackend(target, backend);
                PlayerSettings.enableFrameTimingStats = frameTiming;
                PlayerSettings.runInBackground = background;
                PlayerSettings.SetManagedStrippingLevel(target, stripping);
                PlayerSettings.fullScreenMode = mode;
                PlayerSettings.defaultScreenWidth = width;
                PlayerSettings.defaultScreenHeight = height;
                EditorUserBuildSettings.development = development;
                AssetDatabase.SaveAssets();
            }

            Debug.Log($"Flint benchmark build finished with exit code {code}.");
            if (Application.isBatchMode) EditorApplication.Exit(code);
        }

        private static Material LoadOrCreateMaterial(string name, string shaderName)
        {
            var path = $"{MaterialFolder}/{name}.mat";
            var existing = AssetDatabase.LoadAssetAtPath<Material>(path);
            if (existing != null) return existing;
            var shader = Shader.Find(shaderName) ?? throw new FileNotFoundException($"Shader {shaderName} is missing.");
            Directory.CreateDirectory(MaterialFolder);
            var material = new Material(shader) { name = name };
            AssetDatabase.CreateAsset(material, path);
            return material;
        }
    }
}
