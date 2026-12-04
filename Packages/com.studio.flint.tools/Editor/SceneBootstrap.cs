#if UNITY_EDITOR
using System.IO;
using Flint.Host;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

namespace Flint.Tools
{
    /// <summary>Generates the minimal Flint scene: a host wired to its sprite material and orthographic camera, and an audio listener.</summary>
    public static class SceneBootstrap
    {
        /// <summary>Default location of the main scene.</summary>
        public const string MainScenePath = "Assets/Game/Scenes/Main.unity";
        /// <summary>Default location of the sprite material; referencing it from the scene keeps the shader in builds.</summary>
        public const string SpriteMaterialPath = "Assets/Game/Materials/FlintSprite.mat";

        /// <summary>Creates the main scene and registers it in the build settings.</summary>
        [MenuItem("Flint/Create Main Scene")]
        public static void CreateMainScene()
        {
            Create(MainScenePath);
            EditorBuildSettings.scenes = new[] { new EditorBuildSettingsScene(MainScenePath, true) };
        }

        /// <summary>
        /// Writes a minimal scene to <paramref name="path"/>, replacing the open scenes.
        /// The sprite material at <paramref name="materialPath"/> is created when missing and reused otherwise.
        /// </summary>
        public static void Create(string path, string materialPath = SpriteMaterialPath)
        {
            var material = LoadOrCreateSpriteMaterial(materialPath);
            var scene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
            var host = new GameObject("Host").AddComponent<FlintHost>();
            host.SpriteMaterial = material;

            var camera = new GameObject("Camera").AddComponent<Camera>();
            camera.orthographic = true;
            camera.orthographicSize = 5;
            camera.clearFlags = CameraClearFlags.SolidColor;
            camera.backgroundColor = Color.black;
            camera.transform.position = new Vector3(0, 0, -10);
            camera.allowHDR = false;
            camera.allowMSAA = false;
            host.ViewCamera = camera;

            new GameObject("AudioListener").AddComponent<AudioListener>();

            Directory.CreateDirectory(Path.GetDirectoryName(path));
            EditorSceneManager.SaveScene(scene, path);
        }

        internal static Material LoadOrCreateSpriteMaterial(string path)
        {
            var existing = AssetDatabase.LoadAssetAtPath<Material>(path);
            if (existing != null) return existing;

            var shader = Shader.Find(SpriteMeshRenderer.ShaderName);
            if (shader == null) throw new FileNotFoundException($"Shader {SpriteMeshRenderer.ShaderName} is missing.");
            Directory.CreateDirectory(Path.GetDirectoryName(path));
            var material = new Material(shader) { name = Path.GetFileNameWithoutExtension(path) };
            AssetDatabase.CreateAsset(material, path);
            return material;
        }
    }
}
#endif
