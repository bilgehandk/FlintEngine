using System.IO;
using Flint.Host;
using Flint.Tools;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

namespace Game.Editor
{
    /// <summary>What the setup menus of the samples share: compiled content, a scene, a material and an app asset.</summary>
    internal static class SampleSetup
    {
        private static readonly string[] SoundPaths = { "Assets/Game/Audio/burst.wav", "Assets/Game/Audio/pickup.wav" };

        /// <summary>Writes the scene of a sample whose app asset is a <typeparamref name="TAsset"/>.</summary>
        public static void Apply<TAsset>(string scenePath, string assetPath, string materialPath, string texturePath,
            Color background, int entityCapacity) where TAsset : FlintAppAsset
        {
            ContentCompiler.CompileGame();
            SceneBootstrap.Create(scenePath, materialPath);
            var material = AssetDatabase.LoadAssetAtPath<Material>(materialPath);
            material.mainTexture = AssetDatabase.LoadAssetAtPath<Texture2D>(texturePath);
            EditorUtility.SetDirty(material);

            var asset = AssetDatabase.LoadAssetAtPath<TAsset>(assetPath);
            if (asset == null)
            {
                asset = ScriptableObject.CreateInstance<TAsset>();
                AssetDatabase.CreateAsset(asset, assetPath);
            }

            var scene = EditorSceneManager.GetActiveScene();
            FlintHost host = null;
            foreach (var root in scene.GetRootGameObjects())
            {
                if (root.TryGetComponent(out FlintHost found)) host = found;
                if (root.TryGetComponent(out Camera camera)) camera.backgroundColor = background;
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

        /// <summary>Opens a sample's scene, writing it first when it is missing, and enters play mode.</summary>
        public static void Play(string scenePath, System.Action apply)
        {
            if (EditorApplication.isPlaying) return;
            if (!File.Exists(scenePath)) apply();
            if (!EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo()) return;
            EditorSceneManager.OpenScene(scenePath);
            EditorApplication.EnterPlaymode();
        }
    }
}
