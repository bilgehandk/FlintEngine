using System.IO;
using Flint.Host;
using Flint.Tools;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

namespace Game.Editor
{
    /// <summary>Writes the main scene that runs the playground.</summary>
    public static class PlaygroundSetup
    {
        /// <summary>The app asset of the sample.</summary>
        public const string AssetPath = "Assets/Game/Playground.asset";
        /// <summary>The sprite material of the sample.</summary>
        public const string MaterialPath = "Assets/Game/Materials/Playground.mat";
        /// <summary>The generated atlas texture.</summary>
        public const string TexturePath = "Assets/Game/Generated/playground.png";
        private static readonly string[] SoundPaths = { "Assets/Game/Audio/burst.wav", "Assets/Game/Audio/pickup.wav" };

        private static readonly Color Background = new Color32(22, 24, 31, 255);

        /// <summary>Writes the asset, the material and the texture of the sample.</summary>
        [MenuItem("Flint/Set Up Playground")]
        public static void Apply()
        {
            ContentCompiler.CompileGame();
            SceneBootstrap.Create(SceneBootstrap.MainScenePath, MaterialPath);

            var material = AssetDatabase.LoadAssetAtPath<Material>(MaterialPath);
            material.mainTexture = AssetDatabase.LoadAssetAtPath<Texture2D>(TexturePath);
            EditorUtility.SetDirty(material);

            var asset = AssetDatabase.LoadAssetAtPath<PlaygroundAsset>(AssetPath);
            if (asset == null)
            {
                asset = ScriptableObject.CreateInstance<PlaygroundAsset>();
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
            settings.FindProperty("entityCapacity").intValue = 4096;
            settings.FindProperty("spriteCapacity").intValue = 4096;
            settings.ApplyModifiedPropertiesWithoutUndo();

            EditorSceneManager.MarkSceneDirty(scene);
            EditorSceneManager.SaveScene(scene);
            EditorBuildSettings.scenes = new[] { new EditorBuildSettingsScene(SceneBootstrap.MainScenePath, true) };
            AssetDatabase.SaveAssets();
        }
    }
}
