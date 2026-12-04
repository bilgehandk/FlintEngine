#if UNITY_EDITOR
using System;
using System.IO;
using System.Linq;
using Flint.Core;
using Flint.Host;
using Flint.Host3D;
using UnityEditor;
using UnityEditor.Build.Reporting;
using UnityEditor.SceneManagement;
using UnityEngine;

namespace Flint.Tools
{
    /// <summary>
    /// What Flint Studio, the application, has Unity run without a window:
    /// <c>-executeMethod Flint.Tools.StudioBuild.Build -flintPlatform MacOS -flintScene arena -flintOutput path</c>.
    /// The scenes of the build settings are built; a project that has none gets one that plays the Studio scene.
    /// Unity exits as <see cref="BuildScript"/> says.
    /// </summary>
    public static class StudioBuild
    {
        private const string PlayFolder = "Assets/FlintStudio";
        private const string Source = "Assets/Game/Source";
        private const string Textures = "Assets/Game/Generated";

        /// <summary>Compiles the content, builds and ends Unity.</summary>
        public static void Build()
        {
            int code;
            try
            {
                var arguments = Environment.GetCommandLineArgs();
                var profile = BuildProfile.For(Target(Argument(arguments, "-flintPlatform")));
                var output = BuildScript.ReadOutput(arguments, profile.DefaultOutput);
                ContentCompiler.CompileGame();
                var scenes = EditorBuildSettings.scenes.Where(s => s.enabled).Select(s => s.path).ToArray();
                if (scenes.Length == 0)
                    scenes = new[] { WritePlayScene(PlayFolder, Source, Textures, Argument(arguments, "-flintScene")) };
                code = BuildWithWhatIsInstalled(profile, scenes, output);
            }
            catch (Exception exception)
            {
                Debug.LogException(exception);
                Debug.Log($"Flint build: {exception.Message}");
                code = 1;
            }

            EditorApplication.Exit(code);
        }

        // Unlike the command line builds, which insist on IL2CPP, a desktop game is still built where only Mono is
        // installed; the log says so, and the project keeps the backend it had.
        private static int BuildWithWhatIsInstalled(BuildProfile profile, string[] scenes, string output)
        {
            var group = BuildPipeline.GetBuildTargetGroup(profile.Target);
            bool Supported(BuildTarget t) => BuildPipeline.IsBuildTargetSupported(group, t);
            if (Supported(profile.Target))
                profile.FallingBackToMono(Directory.GetDirectories(Path.Combine(
                    BuildPipeline.GetPlaybackEngineDirectory(profile.Target, BuildOptions.None), "Variations")));
            var before = PlayerSettings.GetScriptingBackend(profile.NamedTarget);
            if (profile.Backend == ScriptingImplementation.Mono2x)
                Debug.LogWarning($"Flint build: IL2CPP for {profile.Target} is not installed, so the game is built with Mono.");
            try
            {
                return BuildScript.Run(profile, scenes, output,
                    options => BuildPipeline.BuildPlayer(options).summary.result == BuildResult.Succeeded, Supported);
            }
            finally
            {
                PlayerSettings.SetScriptingBackend(profile.NamedTarget, before);
                AssetDatabase.SaveAssets();
            }
        }

        internal static BuildTarget Target(string platform) => platform switch
        {
            "MacOS" => BuildTarget.StandaloneOSX,
            "Windows" => BuildTarget.StandaloneWindows64,
            "Android" => BuildTarget.Android,
            "IOS" => BuildTarget.iOS,
            "Web" => BuildTarget.WebGL,
            _ => throw new ArgumentException($"There is no platform '{platform}'."),
        };

        /// <summary>
        /// Writes into <paramref name="folder"/> a Unity scene that plays <paramref name="scene"/> of the compiled
        /// content, with one material per atlas, and returns its path.
        /// </summary>
        internal static string WritePlayScene(string folder, string sourceFolder, string textureFolder, string scene)
        {
            if (!File.Exists($"{sourceFolder}/{scene}.scene.json"))
                throw new FlintAssetException($"There is no scene {sourceFolder}/{scene}.scene.json.");
            var atlases = Directory.GetDirectories(sourceFolder, "*.atlas")
                .Select(Path.GetFileNameWithoutExtension).OrderBy(n => n, StringComparer.Ordinal).ToArray();
            if (atlases.Length == 0) throw new FlintAssetException($"There is no atlas in {sourceFolder}.");

            var path = folder + "/Play.unity";
            // Makes the scene first: opening a new one would unload materials made before it.
            SceneBootstrap.Create(path, $"{folder}/{atlases[0]}.mat");
            var materials = atlases.Select(atlas =>
            {
                var material = SceneBootstrap.LoadOrCreateSpriteMaterial($"{folder}/{atlas}.mat");
                material.mainTexture = AssetDatabase.LoadAssetAtPath<Texture2D>($"{textureFolder}/{atlas}.png")
                                       ?? throw new FlintAssetException($"There is no texture {textureFolder}/{atlas}.png.");
                EditorUtility.SetDirty(material);
                return material;
            }).ToArray();

            ContentCompiler.ModelFiles(sourceFolder, out var meshes, out var meshMaterials);
            ScenePlay3DAsset models = null;
            if (meshes.Length > 0)
            {
                models = ScriptableObject.CreateInstance<ScenePlay3DAsset>();
                models.Set(meshes, meshMaterials);
                AssetDatabase.CreateAsset(models, $"{folder}/Play3D.asset");
            }

            var asset = ScriptableObject.CreateInstance<ScenePlayAsset>();
            asset.Set(scene + ".scene.bytes", atlases.Select(a => a + ".atlas.bytes").ToArray(),
                ContentCompiler.SceneSidecar(sourceFolder, scene, "tilemap"), ContentCompiler.SceneSidecar(sourceFolder, scene, "timeline"),
                ContentCompiler.ProjectFile(sourceFolder, "input"), models);
            AssetDatabase.CreateAsset(asset, $"{folder}/Play.asset");

            var host = UnityEngine.Object.FindAnyObjectByType<FlintHost>();
            host.SpriteMaterial = materials[0];
            host.AdditionalPageMaterials = materials.Skip(1).ToArray();
            host.AppAsset = asset;
            host.ViewCamera.backgroundColor = new Color32(22, 24, 31, 255);
            EditorUtility.SetDirty(host);
            AssetDatabase.SaveAssets();
            EditorSceneManager.SaveScene(host.gameObject.scene, path);
            return path;
        }

        private static string Argument(string[] arguments, string name)
        {
            var at = Array.IndexOf(arguments, name);
            return at >= 0 && at + 1 < arguments.Length ? arguments[at + 1] : throw new ArgumentException($"{name} is missing.");
        }
    }
}
#endif
