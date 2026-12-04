using System;
using System.IO;
using Flint.Host;
using Flint.Tools;
using UnityEditor;
using UnityEditor.Build;
using UnityEditor.Build.Reporting;
using UnityEditor.SceneManagement;
using UnityEngine;

namespace Game.Editor
{
    /// <summary>Writes the scene of the Jewels sample, opens it in play mode with one menu click, and builds a macOS app.</summary>
    public static class JewelsSetup
    {
        /// <summary>The scene of the game.</summary>
        public const string ScenePath = "Assets/Game/Scenes/Jewels.unity";
        /// <summary>The app asset of the game.</summary>
        public const string AssetPath = "Assets/Game/Jewels.asset";
        /// <summary>The sprite material of the game.</summary>
        public const string MaterialPath = "Assets/Game/Materials/Jewels.mat";
        /// <summary>The generated atlas texture.</summary>
        public const string TexturePath = "Assets/Game/Generated/jewels.png";
        /// <summary>Where the macOS application is built.</summary>
        public const string AppPath = "Builds/Jewels/Jewels.app";
        private static readonly string[] SoundPaths = { "Assets/Game/Audio/burst.wav", "Assets/Game/Audio/pickup.wav" };

        private static readonly Color Night = new Color32(28, 22, 48, 255);

        /// <summary>Creates the scene, the material and the asset of the game, from the sources in Assets/Game/Source.</summary>
        [MenuItem("Flint/Set Up Jewels")]
        public static void Apply() => Apply<JewelsAsset>(ScenePath, AssetPath, 256);

        // The scene of a form of the game: the 3D one differs in its asset and room for entities.
        internal static void Apply<T>(string scenePath, string assetPath, int entityCapacity) where T : FlintAppAsset
        {
            ContentCompiler.CompileGame();
            SceneBootstrap.Create(scenePath, MaterialPath);

            var material = AssetDatabase.LoadAssetAtPath<Material>(MaterialPath);
            material.mainTexture = AssetDatabase.LoadAssetAtPath<Texture2D>(TexturePath);
            EditorUtility.SetDirty(material);

            var asset = AssetDatabase.LoadAssetAtPath<T>(assetPath);
            if (asset == null)
            {
                asset = ScriptableObject.CreateInstance<T>();
                AssetDatabase.CreateAsset(asset, assetPath);
            }

            var scene = EditorSceneManager.GetActiveScene();
            FlintHost host = null;
            foreach (var root in scene.GetRootGameObjects())
            {
                if (root.TryGetComponent(out FlintHost found)) host = found;
                if (root.TryGetComponent(out Camera camera)) camera.backgroundColor = Night;
            }

            if (host == null) throw new FileNotFoundException("The bootstrapped scene has no FlintHost.");
            host.AppAsset = asset;
            var sounds = new AudioClip[SoundPaths.Length];
            for (var i = 0; i < sounds.Length; i++)
                sounds[i] = AssetDatabase.LoadAssetAtPath<AudioClip>(SoundPaths[i])
                            ?? throw new FileNotFoundException($"There is no sound at {SoundPaths[i]}.");
            host.Sounds = sounds;
            var settings = new SerializedObject(host);
            settings.FindProperty("entityCapacity").intValue = entityCapacity;
            settings.FindProperty("spriteCapacity").intValue = 1024;
            settings.ApplyModifiedPropertiesWithoutUndo();

            EditorSceneManager.MarkSceneDirty(scene);
            EditorSceneManager.SaveScene(scene);
            AssetDatabase.SaveAssets();
        }

        /// <summary>Opens the Jewels scene and starts play mode: the one-click way to try the game.</summary>
        [MenuItem("Flint/Play Jewels")]
        public static void Play() => Play(ScenePath, Apply);

        internal static void Play(string scenePath, Action apply)
        {
            if (EditorApplication.isPlaying) return;
            if (!File.Exists(scenePath)) apply();
            if (!EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo()) return;
            EditorSceneManager.OpenScene(scenePath);
            EditorApplication.EnterPlaymode();
        }

        /// <summary>Builds Builds/Jewels/Jewels.app, a program that opens with a double click (Mono, so no IL2CPP module is needed).</summary>
        [MenuItem("Flint/Build Jewels App (macOS)")]
        public static void BuildMacOS() => Build(Apply, ScenePath, AppPath, "Jewels", BuildTarget.StandaloneOSX);

        // Builds one scene alone for the Mac or the Web and puts the project's player settings back.
        internal static void Build(Action apply, string scenePath, string output, string name, BuildTarget player)
        {
            var code = 1;
            var target = NamedBuildTarget.Standalone;
            var backend = PlayerSettings.GetScriptingBackend(target);
            var mode = PlayerSettings.fullScreenMode;
            var width = PlayerSettings.defaultScreenWidth;
            var height = PlayerSettings.defaultScreenHeight;
            var product = PlayerSettings.productName;
            var scenes = EditorBuildSettings.scenes;
            var compression = PlayerSettings.WebGL.compressionFormat;
            try
            {
                apply();
                PlayerSettings.SetScriptingBackend(target, ScriptingImplementation.Mono2x);
                PlayerSettings.fullScreenMode = FullScreenMode.Windowed;
                PlayerSettings.defaultScreenWidth = 540;
                PlayerSettings.defaultScreenHeight = 960;
                PlayerSettings.productName = name;
                // As the project's own server and its build profiles expect it.
                PlayerSettings.WebGL.compressionFormat = WebGLCompressionFormat.Brotli;
                Directory.CreateDirectory(Path.GetDirectoryName(output));
                var report = BuildPipeline.BuildPlayer(new BuildPlayerOptions
                {
                    scenes = new[] { scenePath },
                    locationPathName = output,
                    target = player,
                    targetGroup = BuildPipeline.GetBuildTargetGroup(player),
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
                PlayerSettings.fullScreenMode = mode;
                PlayerSettings.defaultScreenWidth = width;
                PlayerSettings.defaultScreenHeight = height;
                PlayerSettings.productName = product;
                EditorBuildSettings.scenes = scenes;
                PlayerSettings.WebGL.compressionFormat = compression;
                AssetDatabase.SaveAssets();
            }

            Debug.Log($"{name} build finished with exit code {code}.");
            if (Application.isBatchMode) EditorApplication.Exit(code);
        }
    }
}
