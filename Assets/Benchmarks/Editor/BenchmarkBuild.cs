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
    /// Generates the render benchmark scene and builds players that run it: <c>BuildMacOS</c> (Mono),
    /// <c>BuildAndroid</c> (an APK, IL2CPP, ARM64) and <c>BuildIOS</c> (an Xcode project, IL2CPP), and the sample game
    /// as a macOS Mono player for start-up and size (<c>BuildGameMacOS</c>). The argument
    /// <c>-flintDevelopment</c> makes a development build, which alone can count garbage. Player settings touched by a
    /// build are restored afterwards.
    /// </summary>
    public static class BenchmarkBuild
    {
        /// <summary>Location of the generated scene.</summary>
        public const string ScenePath = "Assets/Benchmarks/Bench.unity";
        /// <summary>The identifier of the benchmark app on phones, apart from the game's.</summary>
        public const string BundleId = "com.flint.bench";
        private const string MaterialFolder = "Assets/Benchmarks/Materials";

        /// <summary>Writes the benchmark scene: a camera and the runner with both Flint materials.</summary>
        [MenuItem("Flint/Benchmarks/Create Scene")]
        public static void CreateScene()
        {
            var mesh = LoadOrCreateMaterial("FlintSprite", SpriteMeshRenderer.ShaderName);
            var instanced = LoadOrCreateMaterial("FlintSpriteInstanced", "Flint/SpriteInstanced");
            var compact = LoadOrCreateMaterial("FlintSpriteCompact", SpriteInstanceRenderer.ShaderName);
            var scene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);

            var camera = new GameObject("Camera").AddComponent<Camera>();
            camera.orthographic = true;
            camera.orthographicSize = 60;
            camera.clearFlags = CameraClearFlags.SolidColor;
            camera.backgroundColor = Color.black;
            camera.transform.position = new Vector3(0, 0, -10);
            camera.allowHDR = false;
            camera.allowMSAA = false;

            new GameObject("Bench").AddComponent<BenchRunner>().Configure(mesh, instanced, compact, camera);
            EditorSceneManager.SaveScene(scene, ScenePath);
        }

        /// <summary>Builds the macOS benchmark player with Mono (IL2CPP for macOS is not installed here).</summary>
        public static void BuildMacOS() => Build(BuildTarget.StandaloneOSX, BuildTargetGroup.Standalone, NamedBuildTarget.Standalone,
            ScriptingImplementation.Mono2x, "Builds/Bench/FlintBench.app");

        /// <summary>Builds the macOS benchmark player with IL2CPP.</summary>
        public static void BuildMacOSIl2cpp() => Build(BuildTarget.StandaloneOSX, BuildTargetGroup.Standalone, NamedBuildTarget.Standalone,
            ScriptingImplementation.IL2CPP, "Builds/Bench/FlintBench.app");

        /// <summary>Builds the Web benchmark page; serve it with <c>tools/serve_web.py</c>, which also takes the report.</summary>
        public static void BuildWeb() => Build(BuildTarget.WebGL, BuildTargetGroup.WebGL, NamedBuildTarget.WebGL,
            ScriptingImplementation.IL2CPP, "Builds/BenchWeb");

        /// <summary>Builds the Android benchmark APK.</summary>
        public static void BuildAndroid() => Build(BuildTarget.Android, BuildTargetGroup.Android, NamedBuildTarget.Android,
            ScriptingImplementation.IL2CPP, "Builds/BenchAndroid/FlintBench.apk");

        /// <summary>Generates the Xcode project of the iOS benchmark app; sign and install it with Xcode's tools.</summary>
        public static void BuildIOS() => Build(BuildTarget.iOS, BuildTargetGroup.iOS, NamedBuildTarget.iOS,
            ScriptingImplementation.IL2CPP, "Builds/BenchIOS");

        /// <summary>Builds the sample game as a release macOS Mono player, to hold next to an empty project.</summary>
        public static void BuildGameMacOS() => Build(BuildTarget.StandaloneOSX, BuildTargetGroup.Standalone, NamedBuildTarget.Standalone,
            ScriptingImplementation.Mono2x, "Builds/Startup/Flint.app", game: true);

        private static void Build(BuildTarget target, BuildTargetGroup group, NamedBuildTarget named,
            ScriptingImplementation scripting, string output, bool game = false)
        {
            if (!BuildPipeline.IsBuildTargetSupported(group, target))
            {
                Debug.LogWarning($"Flint benchmark build: the Unity module for {target} is not installed.");
                if (Application.isBatchMode) EditorApplication.Exit(2);
                return;
            }

            var code = 1;
            var arguments = Environment.GetCommandLineArgs();
            var backend = PlayerSettings.GetScriptingBackend(named);
            var stripping = PlayerSettings.GetManagedStrippingLevel(named);
            var identifier = PlayerSettings.GetApplicationIdentifier(named);
            var product = PlayerSettings.productName;
            var frameTiming = PlayerSettings.enableFrameTimingStats;
            var mode = PlayerSettings.fullScreenMode;
            var width = PlayerSettings.defaultScreenWidth;
            var height = PlayerSettings.defaultScreenHeight;
            var background = PlayerSettings.runInBackground;
            var architectures = PlayerSettings.Android.targetArchitectures;
            var bundle = EditorUserBuildSettings.buildAppBundle;
            var development = EditorUserBuildSettings.development;
            var compression = PlayerSettings.WebGL.compressionFormat;
            var threads = PlayerSettings.WebGL.threadsSupport;
            try
            {
                if (!game) CreateScene();
                PlayerSettings.SetScriptingBackend(named, scripting);
                if (game)
                {
                    PlayerSettings.SetManagedStrippingLevel(named, ManagedStrippingLevel.High);
                    // A window opened from a script may not get the focus, and a paused player never draws.
                    PlayerSettings.runInBackground = true;
                }
                else
                {
                    PlayerSettings.SetApplicationIdentifier(named, BundleId);
                    PlayerSettings.productName = "FlintBench";
                    PlayerSettings.enableFrameTimingStats = true;
                    PlayerSettings.runInBackground = true;
                }
                var stripped = Array.IndexOf(arguments, "-flintStripping");
                if (stripped >= 0)
                    PlayerSettings.SetManagedStrippingLevel(named, (ManagedStrippingLevel)Enum.Parse(typeof(ManagedStrippingLevel), arguments[stripped + 1]));
                PlayerSettings.fullScreenMode = FullScreenMode.Windowed;
                PlayerSettings.defaultScreenWidth = 1280;
                PlayerSettings.defaultScreenHeight = 720;
                if (target == BuildTarget.Android)
                {
                    PlayerSettings.Android.targetArchitectures = AndroidArchitecture.ARM64;
                    EditorUserBuildSettings.buildAppBundle = false;
                }

                if (target == BuildTarget.WebGL)
                {
                    PlayerSettings.WebGL.compressionFormat = WebGLCompressionFormat.Brotli;
                    PlayerSettings.WebGL.threadsSupport = false;
                    PlayerSettings.SetManagedStrippingLevel(named, ManagedStrippingLevel.High);
                }

                var developing = Array.IndexOf(arguments, "-flintDevelopment") >= 0;
                EditorUserBuildSettings.development = developing;
                var report = BuildPipeline.BuildPlayer(new BuildPlayerOptions
                {
                    scenes = game
                        ? Array.ConvertAll(Array.FindAll(EditorBuildSettings.scenes, one => one.enabled), one => one.path)
                        : new[] { ScenePath },
                    locationPathName = output,
                    target = target,
                    targetGroup = group,
                    // Without this the player has no benchmarks: games do not carry them.
                    extraScriptingDefines = game ? null : new[] { "FLINT_BENCH" },
                    options = BuildOptions.StrictMode | (developing ? BuildOptions.Development : BuildOptions.None),
                });
                code = report.summary.result == BuildResult.Succeeded ? 0 : 1;
            }
            catch (Exception exception)
            {
                Debug.LogException(exception);
            }
            finally
            {
                PlayerSettings.SetScriptingBackend(named, backend);
                PlayerSettings.SetManagedStrippingLevel(named, stripping);
                PlayerSettings.SetApplicationIdentifier(named, identifier);
                PlayerSettings.productName = product;
                PlayerSettings.enableFrameTimingStats = frameTiming;
                PlayerSettings.runInBackground = background;
                PlayerSettings.fullScreenMode = mode;
                PlayerSettings.defaultScreenWidth = width;
                PlayerSettings.defaultScreenHeight = height;
                PlayerSettings.Android.targetArchitectures = architectures;
                EditorUserBuildSettings.buildAppBundle = bundle;
                EditorUserBuildSettings.development = development;
                PlayerSettings.WebGL.compressionFormat = compression;
                PlayerSettings.WebGL.threadsSupport = threads;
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
