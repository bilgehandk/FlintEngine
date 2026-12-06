using System;
using System.IO;
using Flint.Host;
using Flint.Tools;
using Game.Lucky;
using UnityEditor;
using UnityEditor.Build;
using UnityEditor.Build.Reporting;
using UnityEditor.SceneManagement;
using UnityEngine;

namespace Game.Editor
{
    /// <summary>Writes the scene of the Lucky sample, opens it in play mode with one menu click, and builds a macOS app.</summary>
    public static class LuckySetup
    {
        /// <summary>The scene of the game.</summary>
        public const string ScenePath = "Assets/Game/Scenes/Lucky.unity";
        /// <summary>The app asset of the game.</summary>
        public const string AssetPath = "Assets/Game/Lucky.asset";
        /// <summary>The sprite material of the game.</summary>
        public const string MaterialPath = "Assets/Game/Materials/Lucky.mat";
        /// <summary>The generated atlas texture.</summary>
        public const string TexturePath = "Assets/Game/Generated/lucky.png";
        /// <summary>Where the macOS application is built.</summary>
        public const string AppPath = "Builds/Lucky/Lucky.app";
        private static readonly string[] SoundPaths = { "Assets/Game/Audio/burst.wav", "Assets/Game/Audio/pickup.wav" };

        private static readonly Color Felt = new Color32(22, 60, 44, 255);

        /// <summary>Creates the scene, the material and the asset of the game, from the sources in Assets/Game/Source.</summary>
        [MenuItem("Flint/Set Up Lucky Hands")]
        public static void Apply()
        {
            ContentCompiler.CompileGame();
            SceneBootstrap.Create(ScenePath, MaterialPath);

            var material = AssetDatabase.LoadAssetAtPath<Material>(MaterialPath);
            material.mainTexture = AssetDatabase.LoadAssetAtPath<Texture2D>(TexturePath);
            EditorUtility.SetDirty(material);

            var asset = AssetDatabase.LoadAssetAtPath<LuckyAsset>(AssetPath);
            if (asset == null)
            {
                asset = ScriptableObject.CreateInstance<LuckyAsset>();
                AssetDatabase.CreateAsset(asset, AssetPath);
            }

            var scene = EditorSceneManager.GetActiveScene();
            FlintHost host = null;
            foreach (var root in scene.GetRootGameObjects())
            {
                if (root.TryGetComponent(out FlintHost found)) host = found;
                if (root.TryGetComponent(out Camera camera)) camera.backgroundColor = Felt;
            }

            if (host == null) throw new FileNotFoundException("The bootstrapped scene has no FlintHost.");
            host.AppAsset = asset;
            var sounds = new AudioClip[SoundPaths.Length];
            for (var i = 0; i < sounds.Length; i++)
                sounds[i] = AssetDatabase.LoadAssetAtPath<AudioClip>(SoundPaths[i])
                            ?? throw new FileNotFoundException($"There is no sound at {SoundPaths[i]}.");
            host.Sounds = sounds;
            var settings = new SerializedObject(host);
            settings.FindProperty("entityCapacity").intValue = 128;
            settings.FindProperty("spriteCapacity").intValue = 1024;
            // A game of cards that mostly stands still: 15 pictures a second while nothing moves.
            settings.FindProperty("restingFrameInterval").intValue = 4;
            settings.ApplyModifiedPropertiesWithoutUndo();

            EditorSceneManager.MarkSceneDirty(scene);
            EditorSceneManager.SaveScene(scene);
            AssetDatabase.SaveAssets();
        }

        /// <summary>Opens the Lucky scene and starts play mode: the one-click way to try the game.</summary>
        [MenuItem("Flint/Play Lucky Hands")]
        public static void Play()
        {
            if (EditorApplication.isPlaying) return;
            if (!File.Exists(ScenePath)) Apply();
            if (!EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo()) return;
            EditorSceneManager.OpenScene(ScenePath);
            EditorApplication.EnterPlaymode();
        }

        /// <summary>Generates the Xcode project of the game in Builds/LuckyIOS (IL2CPP); sign and install it with Xcode's tools.</summary>
        public static void BuildIOS()
        {
            var code = 1;
            var target = NamedBuildTarget.iOS;
            var backend = PlayerSettings.GetScriptingBackend(target);
            var identifier = PlayerSettings.GetApplicationIdentifier(target);
            var product = PlayerSettings.productName;
            var scenes = EditorBuildSettings.scenes;
            try
            {
                Apply();
                PlayerSettings.SetScriptingBackend(target, ScriptingImplementation.IL2CPP);
                PlayerSettings.SetApplicationIdentifier(target, "com.flint.lucky");
                PlayerSettings.productName = "Lucky";
                var report = BuildPipeline.BuildPlayer(new BuildPlayerOptions
                {
                    scenes = new[] { ScenePath },
                    locationPathName = "Builds/LuckyIOS",
                    target = BuildTarget.iOS,
                    targetGroup = BuildTargetGroup.iOS,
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
                PlayerSettings.SetApplicationIdentifier(target, identifier);
                PlayerSettings.productName = product;
                EditorBuildSettings.scenes = scenes;
                AssetDatabase.SaveAssets();
            }

            Debug.Log($"Lucky iOS build finished with exit code {code}.");
            if (Application.isBatchMode) EditorApplication.Exit(code);
        }

        /// <summary>Builds Builds/Lucky/Lucky.app, a program that opens with a double click (Mono, so no IL2CPP module is needed).</summary>
        [MenuItem("Flint/Build Lucky Hands App (macOS)")]
        public static void BuildMacOS()
        {
            var code = 1;
            var target = NamedBuildTarget.Standalone;
            var backend = PlayerSettings.GetScriptingBackend(target);
            var mode = PlayerSettings.fullScreenMode;
            var width = PlayerSettings.defaultScreenWidth;
            var height = PlayerSettings.defaultScreenHeight;
            var product = PlayerSettings.productName;
            var scenes = EditorBuildSettings.scenes;
            try
            {
                Apply();
                PlayerSettings.SetScriptingBackend(target, ScriptingImplementation.Mono2x);
                PlayerSettings.fullScreenMode = FullScreenMode.Windowed;
                PlayerSettings.defaultScreenWidth = 540;
                PlayerSettings.defaultScreenHeight = 960;
                PlayerSettings.productName = "Lucky";
                Directory.CreateDirectory(Path.GetDirectoryName(AppPath));
                var report = BuildPipeline.BuildPlayer(new BuildPlayerOptions
                {
                    scenes = new[] { ScenePath },
                    locationPathName = AppPath,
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
                PlayerSettings.fullScreenMode = mode;
                PlayerSettings.defaultScreenWidth = width;
                PlayerSettings.defaultScreenHeight = height;
                PlayerSettings.productName = product;
                EditorBuildSettings.scenes = scenes;
                AssetDatabase.SaveAssets();
            }

            Debug.Log($"Lucky build finished with exit code {code}.");
            if (Application.isBatchMode) EditorApplication.Exit(code);
        }
    }
}
