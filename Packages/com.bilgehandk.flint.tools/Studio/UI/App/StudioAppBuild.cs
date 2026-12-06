#if UNITY_EDITOR
using System;
using System.IO;
using System.Linq;
using Flint.Host;
using UnityEditor;
using UnityEditor.Build;
using UnityEditor.Build.Reporting;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.UIElements;

namespace Flint.Studio
{
    /// <summary>
    /// Builds Flint Studio as an application of its own:
    /// <c>-executeMethod Flint.Studio.StudioAppBuild.BuildMacOS</c> or <c>BuildWindows</c>, or the <b>Flint</b> menu.
    /// </summary>
    public static class StudioAppBuild
    {
        /// <summary>The scripting define that makes player builds compile the Studio assemblies.</summary>
        public const string Define = "FLINT_STUDIO_APP";

        internal const string Folder = "Assets/FlintStudioAppBuild";
        private const string UiFolder = "Packages/com.bilgehandk.flint.tools/Studio/UI/";

        // FLINT_STUDIO_OUT builds elsewhere, for example while the application built before is running.
        private static string Root
        {
            get
            {
                var chosen = Environment.GetEnvironmentVariable("FLINT_STUDIO_OUT");
                return string.IsNullOrEmpty(chosen) ? "Builds/Studio" : chosen;
            }
        }

        /// <summary>Builds <c>Builds/Studio/macOS/Flint Studio.app</c>, or under the folder FLINT_STUDIO_OUT names.</summary>
        [MenuItem("Flint/Build Studio App/macOS")]
        public static void BuildMacOS() => Finish(Build(BuildTarget.StandaloneOSX, Root + "/macOS/Flint Studio.app",
            "Contents/Resources/Data/StreamingAssets"));

        /// <summary>Builds <c>Builds/Studio/Windows/Flint Studio.exe</c>.</summary>
        [MenuItem("Flint/Build Studio App/Windows")]
        public static void BuildWindows() => Finish(Build(BuildTarget.StandaloneWindows64, Root + "/Windows/Flint Studio.exe",
            "../Flint Studio_Data/StreamingAssets"));

        private static void Finish(bool built)
        {
            if (Application.isBatchMode) EditorApplication.Exit(built ? 0 : 1);
        }

        // streaming is the StreamingAssets folder of the built application, seen from its output path.
        private static bool Build(BuildTarget target, string output, string streaming)
        {
            if (!BuildPipeline.IsBuildTargetSupported(BuildTargetGroup.Standalone, target))
            {
                Debug.LogWarning($"Flint build: the Unity module for {target} is not installed.");
                return false;
            }

            var restore = Settings();
            try
            {
                var scene = WriteScene();
                if (Directory.Exists(output)) Directory.Delete(output, true);
                var report = BuildPipeline.BuildPlayer(new BuildPlayerOptions
                {
                    scenes = new[] { scene },
                    locationPathName = output,
                    target = target,
                    targetGroup = BuildTargetGroup.Standalone,
                    extraScriptingDefines = new[] { Define },
                });
                if (report.summary.result != BuildResult.Succeeded) return false;
                CopyPackages(Path.GetFullPath(Path.Combine(output, streaming, "FlintPackages")));
                Debug.Log($"Flint build: Studio is at {output}.");
                return true;
            }
            finally
            {
                EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
                AssetDatabase.DeleteAsset(Folder);
                restore();
                AssetDatabase.SaveAssets();
            }
        }

        // Sets what the application needs and returns what puts the project's settings back.
        internal static Action Settings()
        {
            var named = NamedBuildTarget.Standalone;
            var product = PlayerSettings.productName;
            var mode = PlayerSettings.fullScreenMode;
            var resizable = PlayerSettings.resizableWindow;
            var width = PlayerSettings.defaultScreenWidth;
            var height = PlayerSettings.defaultScreenHeight;
            var background = PlayerSettings.runInBackground;
            var retina = PlayerSettings.macRetinaSupport;
            var backend = PlayerSettings.GetScriptingBackend(named);
            var stripping = PlayerSettings.GetManagedStrippingLevel(named);

            PlayerSettings.productName = "Flint Studio";
            PlayerSettings.fullScreenMode = FullScreenMode.Windowed;
            PlayerSettings.resizableWindow = true;
            PlayerSettings.defaultScreenWidth = 1440;
            PlayerSettings.defaultScreenHeight = 900;
            PlayerSettings.runInBackground = true;
            PlayerSettings.macRetinaSupport = true;
            // Mono with nothing stripped can load the game's own assemblies for their component schemas.
            PlayerSettings.SetScriptingBackend(named, ScriptingImplementation.Mono2x);
            PlayerSettings.SetManagedStrippingLevel(named, ManagedStrippingLevel.Disabled);

            return () =>
            {
                PlayerSettings.productName = product;
                PlayerSettings.fullScreenMode = mode;
                PlayerSettings.resizableWindow = resizable;
                PlayerSettings.defaultScreenWidth = width;
                PlayerSettings.defaultScreenHeight = height;
                PlayerSettings.runInBackground = background;
                PlayerSettings.macRetinaSupport = retina;
                PlayerSettings.SetScriptingBackend(named, backend);
                PlayerSettings.SetManagedStrippingLevel(named, stripping);
            };
        }

        // The application's one scene, with the assets it must carry; all of it is removed after the build.
        internal static string WriteScene()
        {
            Directory.CreateDirectory(Folder);
            var themeFile = Folder + "/Runtime.tss";
            File.WriteAllText(themeFile, "@import url(\"unity-theme://default\");\n");
            AssetDatabase.Refresh();

            var scene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
            var panel = ScriptableObject.CreateInstance<PanelSettings>();
            panel.themeStyleSheet = Load<ThemeStyleSheet>(themeFile);
            AssetDatabase.CreateAsset(panel, Folder + "/Panel.asset");
            var material = new Material(Shader.Find(SpriteMeshRenderer.ShaderName)
                                        ?? throw new FileNotFoundException($"Shader {SpriteMeshRenderer.ShaderName} is missing."));
            AssetDatabase.CreateAsset(material, Folder + "/Sprite.mat");

            var setup = new GameObject("Studio").AddComponent<StudioAppSetup>();
            setup.panel = panel;
            setup.studioStyle = Load<StyleSheet>(UiFolder + "Studio.uss");
            setup.appStyle = Load<StyleSheet>(UiFolder + "App/StudioApp.uss");
            setup.spriteMaterial = material;
            new GameObject("AudioListener").AddComponent<AudioListener>();
            var path = Folder + "/Studio.unity";
            EditorSceneManager.SaveScene(scene, path);
            return path;
        }

        private static T Load<T>(string path) where T : UnityEngine.Object =>
            AssetDatabase.LoadAssetAtPath<T>(path) ?? throw new FileNotFoundException($"There is no asset {path}.");

        // New projects get their own copy of the engine, so they need neither git nor the network.
        internal static void CopyPackages(string to)
        {
            // A Windows build leaves the folder of the last one where it was.
            if (Directory.Exists(to)) Directory.Delete(to, true);
            foreach (var package in StudioProject.Packages)
                Copy(UnityEditor.PackageManager.PackageInfo.FindForAssetPath("Packages/" + package).resolvedPath, Path.Combine(to, package));
        }

        private static void Copy(string from, string to)
        {
            Directory.CreateDirectory(to);
            var tests = Directory.GetDirectories(from).Where(HoldsTests).ToArray();
            foreach (var file in Directory.GetFiles(from))
                // The .meta file of a folder that is left behind stays with it.
                if (!tests.Any(folder => file == folder + ".meta")) File.Copy(file, Path.Combine(to, Path.GetFileName(file)));
            foreach (var folder in Directory.GetDirectories(from).Except(tests)) Copy(folder, Path.Combine(to, Path.GetFileName(folder)));
        }

        // A folder whose assembly exists only for tests.
        private static bool HoldsTests(string folder) =>
            Directory.GetFiles(folder, "*.asmdef").Any(file => File.ReadAllText(file).Contains("UNITY_INCLUDE_TESTS"));
    }
}
#endif
