using System.IO;
using Flint.Host;
using Flint.Tools;
using Game.Dash;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

namespace Game.Editor
{
    /// <summary>Writes the scene of Lane Dash, the hyper casual sample, and opens it in play mode with one menu click.</summary>
    public static class DashSetup
    {
        /// <summary>The scene of the game.</summary>
        public const string ScenePath = "Assets/Game/Scenes/Dash.unity";
        /// <summary>The app asset of the game.</summary>
        public const string AssetPath = "Assets/Game/Dash.asset";
        /// <summary>The sprite material of the game.</summary>
        public const string MaterialPath = "Assets/Game/Materials/Dash.mat";
        /// <summary>The generated atlas texture.</summary>
        public const string TexturePath = "Assets/Game/Generated/dash.png";
        private static readonly string[] SoundPaths = { "Assets/Game/Audio/burst.wav", "Assets/Game/Audio/pickup.wav" };

        private static readonly Color Background = new Color32(24, 40, 34, 255);

        /// <summary>Creates the scene, the material and the asset from the sources in Assets/Game/Source.</summary>
        [MenuItem("Flint/Set Up Lane Dash")]
        public static void Apply()
        {
            ContentCompiler.CompileGame();
            SceneBootstrap.Create(ScenePath, MaterialPath);
            var material = AssetDatabase.LoadAssetAtPath<Material>(MaterialPath);
            material.mainTexture = AssetDatabase.LoadAssetAtPath<Texture2D>(TexturePath);
            EditorUtility.SetDirty(material);

            var asset = AssetDatabase.LoadAssetAtPath<DashAsset>(AssetPath);
            if (asset == null)
            {
                asset = ScriptableObject.CreateInstance<DashAsset>();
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
            settings.FindProperty("entityCapacity").intValue = 128;
            settings.FindProperty("spriteCapacity").intValue = 1024;
            settings.ApplyModifiedPropertiesWithoutUndo();

            EditorSceneManager.MarkSceneDirty(scene);
            EditorSceneManager.SaveScene(scene);
            AssetDatabase.SaveAssets();
        }

        /// <summary>Opens the scene and enters play mode.</summary>
        [MenuItem("Flint/Play Lane Dash")]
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
