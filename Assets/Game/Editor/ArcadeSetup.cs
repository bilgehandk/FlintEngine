using System.IO;
using Flint.Host;
using Flint.Tools;
using Game.Arcade;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

namespace Game.Editor
{
    /// <summary>Writes the scene of the sample game and makes it the one a build starts.</summary>
    public static class ArcadeSetup
    {
        /// <summary>The scene of the game.</summary>
        public const string ScenePath = "Assets/Game/Scenes/Arcade.unity";
        /// <summary>The app asset of the game.</summary>
        public const string AssetPath = "Assets/Game/Arcade.asset";
        /// <summary>The sprite material of the game.</summary>
        public const string MaterialPath = "Assets/Game/Materials/Arcade.mat";
        /// <summary>The generated atlas texture.</summary>
        public const string TexturePath = "Assets/Game/Generated/arcade.png";
        private static readonly string[] SoundPaths =
            { "Assets/Game/Audio/burst.wav", "Assets/Game/Audio/pickup.wav", "Assets/Game/Audio/theme.wav" };

        private static readonly Color Background = new Color32(14, 12, 20, 255);

        /// <summary>Compiles the content and writes the scene, asset and material.</summary>
        [MenuItem("Flint/Set Up Sample Game")]
        public static void Apply()
        {
            ContentCompiler.CompileGame();
            SceneBootstrap.Create(ScenePath, MaterialPath);

            var material = AssetDatabase.LoadAssetAtPath<Material>(MaterialPath);
            material.mainTexture = AssetDatabase.LoadAssetAtPath<Texture2D>(TexturePath);
            EditorUtility.SetDirty(material);

            var asset = AssetDatabase.LoadAssetAtPath<ArcadeAsset>(AssetPath);
            if (asset == null)
            {
                asset = ScriptableObject.CreateInstance<ArcadeAsset>();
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
            EditorBuildSettings.scenes = new[] { new EditorBuildSettingsScene(ScenePath, true) };
            AssetDatabase.SaveAssets();
        }
    }
}
