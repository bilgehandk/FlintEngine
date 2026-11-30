using System;
using System.IO;
using System.Linq;
using Flint.Core;
using Flint.Host;
using Flint.Tools;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using Object = UnityEngine.Object;

namespace Flint.Studio
{
    /// <summary>
    /// Plays the scene that is open in Studio: enters play mode in an empty Unity scene and starts a
    /// <see cref="ScenePlayApp"/> there. The previous Unity scene is opened again afterwards.
    /// </summary>
    [InitializeOnLoad]
    public static class ScenePlayer
    {
        private const string SceneKey = "Flint.Studio.PlayScene";
        private const string ReturnKey = "Flint.Studio.ReturnScene";
        private const string SourceFolder = "Assets/Game/Source";
        private const string TextureFolder = "Assets/Game/Generated";
        private const string SceneSuffix = ".scene.bytes";

        /// <summary>A running (or runnable) player; disposing removes everything it created.</summary>
        public sealed class Player : IDisposable
        {
            private readonly GameObject[] objects;
            private readonly Material[] materials;
            // FlintHost changes these, and in the editor a quality setting stays changed in the project.
            private readonly int vSync = QualitySettings.vSyncCount;
            private readonly int frameRate = Application.targetFrameRate;

            internal Player(FlintHost host, ScenePlayApp app, GameObject[] objects, Material[] materials)
            {
                Host = host;
                App = app;
                this.objects = objects;
                this.materials = materials;
            }

            /// <summary>The host driving the scene.</summary>
            public FlintHost Host { get; }
            /// <summary>The app playing it.</summary>
            public ScenePlayApp App { get; }

            /// <inheritdoc />
            public void Dispose()
            {
                foreach (var item in objects)
                    if (item != null) Object.DestroyImmediate(item);
                App.Dispose();
                foreach (var material in materials)
                    if (material != null) Object.DestroyImmediate(material);
                QualitySettings.vSyncCount = vSync;
                Application.targetFrameRate = frameRate;
            }
        }

        private static Player running;

        static ScenePlayer() => EditorApplication.playModeStateChanged += OnPlayMode;

        /// <summary>Enters play mode with a compiled scene such as <c>arena.scene.bytes</c>.</summary>
        public static void Play(string sceneFile)
        {
            if (!EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo()) return;
            SessionState.SetString(SceneKey, sceneFile);
            SessionState.SetString(ReturnKey, EditorSceneManager.GetActiveScene().path);
            EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
            EditorApplication.EnterPlaymode();
        }

        /// <summary>
        /// Creates a host with a camera and one material per atlas of <paramref name="sourceFolder"/>, textured from
        /// <paramref name="textureFolder"/>, and runs the scene from <paramref name="content"/>.
        /// </summary>
        public static Player Build(string sceneFile, string sourceFolder, string textureFolder, IAssetProvider content)
        {
            var atlases = Directory.GetDirectories(sourceFolder, "*.atlas")
                .Select(Path.GetFileNameWithoutExtension).OrderBy(n => n, StringComparer.Ordinal).ToArray();
            var shader = Shader.Find(SpriteMeshRenderer.ShaderName);
            var textures = atlases.Select(name => AssetDatabase.LoadAssetAtPath<Texture2D>($"{textureFolder}/{name}.png")
                ?? throw new FlintAssetException($"There is no texture {textureFolder}/{name}.png: run Flint → Compile Game Content.")).ToArray();
            if (textures.Length == 0) throw new FlintAssetException($"There is no atlas in {sourceFolder}.");
            var materials = textures.Select(t => new Material(shader) { mainTexture = t, hideFlags = HideFlags.DontSave }).ToArray();

            var hostObject = new GameObject("Host");
            var cameraObject = new GameObject("Camera");
            var listener = new GameObject("AudioListener", typeof(AudioListener));
            var camera = cameraObject.AddComponent<Camera>();
            camera.orthographic = true;
            camera.clearFlags = CameraClearFlags.SolidColor;
            camera.backgroundColor = new Color32(22, 24, 31, 255);
            camera.transform.position = new Vector3(0, 0, -10);

            var host = hostObject.AddComponent<FlintHost>();
            host.ViewCamera = camera;
            host.SpriteMaterial = materials[0];
            host.AdditionalPageMaterials = materials.Skip(1).ToArray();
            // A scene's tilemap is the file of the same name.
            var stem = sceneFile.EndsWith(SceneSuffix, StringComparison.Ordinal) ? sceneFile.Substring(0, sceneFile.Length - SceneSuffix.Length) : sceneFile;
            var tilemap = File.Exists(Path.Combine(sourceFolder, stem + ".tilemap.json")) ? stem + ".tilemap.bytes" : null;
            var app = new ScenePlayApp(content, ContentSchemas.Create(), sceneFile, atlases.Select(n => n + ".atlas.bytes").ToArray(),
                tilemapFile: tilemap);
            var player = new Player(host, app, new[] { hostObject, cameraObject, listener }, materials);
            try
            {
                host.Run(app);
            }
            catch
            {
                player.Dispose();
                throw;
            }

            return player;
        }

        private static void OnPlayMode(PlayModeStateChange change)
        {
            var scene = SessionState.GetString(SceneKey, string.Empty);
            if (scene.Length == 0) return;
            if (change == PlayModeStateChange.EnteredPlayMode)
            {
                running = Build(scene, SourceFolder, TextureFolder, new StreamingAssetProvider());
            }
            else if (change == PlayModeStateChange.ExitingPlayMode)
            {
                running?.Dispose();
                running = null;
            }
            else if (change == PlayModeStateChange.EnteredEditMode)
            {
                var previous = SessionState.GetString(ReturnKey, string.Empty);
                SessionState.EraseString(SceneKey);
                SessionState.EraseString(ReturnKey);
                if (previous.Length > 0 && File.Exists(previous)) EditorSceneManager.OpenScene(previous);
            }
        }
    }
}
