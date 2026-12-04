using System;
using System.IO;
using System.Linq;
using Flint.Core;
using Flint.Host;
using Flint.Host3D;
using Flint.Tools;
#if UNITY_EDITOR
using UnityEditor;
using UnityEditor.SceneManagement;
#endif
using UnityEngine;
using Object = UnityEngine.Object;

namespace Flint.Studio
{
    /// <summary>
    /// Plays the scene that is open in Studio with a <see cref="ScenePlayApp"/>. In the Unity editor it enters play mode
    /// in an empty Unity scene and opens the previous one again afterwards; the application plays it where it stands.
    /// </summary>
#if UNITY_EDITOR
    [InitializeOnLoad]
#endif
    public static class ScenePlayer
    {
#if UNITY_EDITOR
        private const string SceneKey = "Flint.Studio.PlayScene";
        private const string ReturnKey = "Flint.Studio.ReturnScene";
#endif
        internal const string SourceFolder = "Assets/Game/Source";
        internal const string TextureFolder = "Assets/Game/Generated";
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

#if UNITY_EDITOR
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
#else
        /// <summary>Plays a compiled scene such as <c>arena.scene.bytes</c> over the application.</summary>
        public static void Play(string sceneFile) => StudioShell.Host.Play(sceneFile);
#endif

        /// <summary>
        /// Creates a host with a camera and one material per atlas of <paramref name="sourceFolder"/>, textured from
        /// <paramref name="textureFolder"/>, and runs the scene from <paramref name="content"/>.
        /// </summary>
        public static Player Build(string sceneFile, string sourceFolder, string textureFolder, IAssetProvider content)
        {
            var atlases = Directory.GetDirectories(sourceFolder, "*.atlas")
                .Select(Path.GetFileNameWithoutExtension).OrderBy(n => n, StringComparer.Ordinal).ToArray();
            var shader = Shader.Find(SpriteMeshRenderer.ShaderName);
            var textures = atlases.Select(name => LoadTexture(sourceFolder, textureFolder, name)).ToArray();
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
            // A scene's tilemap and timelines are the files of the same name.
            var stem = sceneFile.EndsWith(SceneSuffix, StringComparison.Ordinal) ? sceneFile.Substring(0, sceneFile.Length - SceneSuffix.Length) : sceneFile;
            ContentCompiler.ModelFiles(sourceFolder, out var meshes, out var meshMaterials);
            var app = new ScenePlayApp(content, ContentSchemas.Create(), sceneFile, atlases.Select(n => n + ".atlas.bytes").ToArray(),
                extension: meshes.Length > 0 ? new ScenePlay3D(meshes, meshMaterials) : null,
                tilemapFile: ContentCompiler.SceneSidecar(sourceFolder, stem, "tilemap"),
                timelineFile: ContentCompiler.SceneSidecar(sourceFolder, stem, "timeline"),
                inputFile: ContentCompiler.ProjectFile(sourceFolder, "input"));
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

#if UNITY_EDITOR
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

        private static Texture2D LoadTexture(string sourceFolder, string textureFolder, string atlas) =>
            AssetDatabase.LoadAssetAtPath<Texture2D>($"{textureFolder}/{atlas}.png")
            ?? throw new FlintAssetException($"There is no texture {textureFolder}/{atlas}.png: run Flint → Compile Game Content.");
#else
        // No importer here: the compiled picture is read as it is, filtered as its atlas says.
        private static Texture2D LoadTexture(string sourceFolder, string textureFolder, string atlas)
        {
            var file = $"{textureFolder}/{atlas}.png";
            if (!File.Exists(file)) throw new FlintAssetException($"There is no texture {file}.");
            var texture = new Texture2D(2, 2, TextureFormat.RGBA32, false)
                { filterMode = ContentCompiler.FilterOf($"{sourceFolder}/{atlas}.atlas"), wrapMode = TextureWrapMode.Clamp, hideFlags = HideFlags.DontSave };
            texture.LoadImage(File.ReadAllBytes(file));
            return texture;
        }
#endif
    }
}
