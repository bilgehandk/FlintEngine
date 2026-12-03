using System.IO;
using Flint.Host;
using Flint.Tools;
using Game.Ember;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

namespace Game.Editor
{
    /// <summary>Writes the scene of Ember Run written with behaviours, and opens it in play mode with one menu click.</summary>
    public static class EmberSetup
    {
        /// <summary>The scene of the game.</summary>
        public const string ScenePath = "Assets/Game/Scenes/Ember.unity";
        /// <summary>The app asset of the game.</summary>
        public const string AssetPath = "Assets/Game/Ember.asset";
        private static readonly string[] SoundPaths =
            { "Assets/Game/Audio/burst.wav", "Assets/Game/Audio/pickup.wav", "Assets/Game/Audio/theme.wav" };

        private static readonly Color Background = new Color32(14, 12, 20, 255);

        /// <summary>Creates the scene and the asset. The content, the material and the sounds are the arcade sample's.</summary>
        [MenuItem("Flint/Set Up Ember Run (Behaviours)")]
        public static void Apply()
        {
            SceneBootstrap.Create(ScenePath, ArcadeSetup.MaterialPath);

            var asset = AssetDatabase.LoadAssetAtPath<EmberAsset>(AssetPath);
            if (asset == null)
            {
                asset = ScriptableObject.CreateInstance<EmberAsset>();
                AssetDatabase.CreateAsset(asset, AssetPath);
            }

            var scene = EditorSceneManager.GetActiveScene();
            FlintHost host = null;
            foreach (var root in scene.GetRootGameObjects())
            {
                if (root.TryGetComponent(out FlintHost found)) host = found;
                if (root.TryGetComponent(out Camera camera)) camera.backgroundColor = Background;
            }

            if (host == null) throw new FileNotFoundException("The bootstrapped scene has no FlintHost.");
            host.AppAsset = asset;
            var sounds = new AudioClip[SoundPaths.Length];
            for (var i = 0; i < sounds.Length; i++)
                sounds[i] = AssetDatabase.LoadAssetAtPath<AudioClip>(SoundPaths[i])
                            ?? throw new FileNotFoundException($"There is no sound at {SoundPaths[i]}.");
            host.Sounds = sounds;
            var settings = new SerializedObject(host);
            settings.FindProperty("entityCapacity").intValue = 256;
            settings.FindProperty("spriteCapacity").intValue = 1024;
            settings.ApplyModifiedPropertiesWithoutUndo();

            EditorSceneManager.MarkSceneDirty(scene);
            EditorSceneManager.SaveScene(scene);
            AssetDatabase.SaveAssets();
        }

        /// <summary>Opens the scene and enters play mode.</summary>
        [MenuItem("Flint/Play Ember Run (Behaviours)")]
        public static void Play()
        {
            if (EditorApplication.isPlaying) return;
            if (!File.Exists(ScenePath)) Apply();
            if (!EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo()) return;
            EditorSceneManager.OpenScene(ScenePath);
            EditorApplication.EnterPlaymode();
        }
    }
}
