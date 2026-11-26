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
        public const string AssetPath = "Assets/Game/Playground.asset";
        public const string MaterialPath = "Assets/Game/Materials/Playground.mat";
        public const string TexturePath = "Assets/Game/Textures/PlaygroundLogo.png";

        private static readonly Color Background = new Color32(22, 24, 31, 255);

        [MenuItem("Flint/Set Up Playground")]
        public static void Apply()
        {
            ImportTexture();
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
            var settings = new SerializedObject(host);
            settings.FindProperty("entityCapacity").intValue = 4096;
            settings.FindProperty("spriteCapacity").intValue = 4096;
            settings.ApplyModifiedPropertiesWithoutUndo();

            EditorSceneManager.MarkSceneDirty(scene);
            EditorSceneManager.SaveScene(scene);
            EditorBuildSettings.scenes = new[] { new EditorBuildSettingsScene(SceneBootstrap.MainScenePath, true) };
            AssetDatabase.SaveAssets();
        }

        private static void ImportTexture()
        {
            var importer = (TextureImporter)AssetImporter.GetAtPath(TexturePath);
            importer.alphaIsTransparency = true;
            importer.wrapMode = TextureWrapMode.Clamp;
            importer.mipmapEnabled = true;
            importer.SaveAndReimport();
        }
    }
}
