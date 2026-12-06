#if UNITY_EDITOR
using System;
using System.Linq;
using UnityEditor;
using UnityEditor.Build.Reporting;
using UnityEngine;

namespace Flint.Tools
{
    /// <summary>
    /// Command line entry points, for example
    /// <c>-executeMethod Flint.Tools.BuildScript.BuildAndroid [-flintOutput path]</c>.
    /// Unity exits with 0 on success, 1 on a failed build, 2 when the platform module is not installed
    /// and 3 when no scene is enabled.
    /// </summary>
    public static class BuildScript
    {
        private const string OutputArgument = "-flintOutput";

        /// <summary>Builds the Windows x64 player.</summary>
        public static void BuildWindows() => Execute(BuildTarget.StandaloneWindows64);
        /// <summary>Builds the macOS player.</summary>
        public static void BuildMacOS() => Execute(BuildTarget.StandaloneOSX);
        /// <summary>Builds the Android app bundle.</summary>
        public static void BuildAndroid() => Execute(BuildTarget.Android);
        /// <summary>Generates the iOS Xcode project.</summary>
        public static void BuildIOS() => Execute(BuildTarget.iOS);
        /// <summary>Generates the Xcode project for the iOS Simulator and puts the device settings back.</summary>
        public static void BuildIOSSimulator()
        {
            var sdk = PlayerSettings.iOS.sdkVersion;
            var architecture = PlayerSettings.iOS.simulatorSdkArchitecture;
            Execute(BuildProfile.IOSSimulator(), () =>
            {
                PlayerSettings.iOS.sdkVersion = sdk;
                PlayerSettings.iOS.simulatorSdkArchitecture = architecture;
                AssetDatabase.SaveAssets();
            });
        }

        /// <summary>Builds the Web player.</summary>
        public static void BuildWeb() => Execute(BuildTarget.WebGL);

        internal static string ReadOutput(string[] arguments, string fallback)
        {
            var at = Array.IndexOf(arguments, OutputArgument);
            if (at < 0) return fallback;
            if (at + 1 >= arguments.Length) throw new ArgumentException($"{OutputArgument} needs a path.");
            return arguments[at + 1];
        }

        internal static int Run(BuildTarget target, string[] scenes, string output, Func<BuildPlayerOptions, bool> build, Func<BuildTarget, bool> isSupported) =>
            Run(BuildProfile.For(target), scenes, output, build, isSupported);

        internal static int Run(BuildProfile profile, string[] scenes, string output, Func<BuildPlayerOptions, bool> build, Func<BuildTarget, bool> isSupported)
        {
            var target = profile.Target;
            if (!isSupported(target))
            {
                Debug.LogWarning($"Flint build: the Unity module for {target} is not installed.");
                return 2;
            }

            if (scenes.Length == 0)
            {
                Debug.LogWarning("Flint build: no scene is enabled in the build settings.");
                return 3;
            }

            try
            {
                profile.Apply();
                var options = new BuildPlayerOptions
                {
                    scenes = scenes,
                    locationPathName = output,
                    target = target,
                    targetGroup = BuildPipeline.GetBuildTargetGroup(target),
                    extraScriptingDefines = PlayerContents.Defines(scenes),
                    options = BuildOptions.StrictMode,
                };
                return build(options) ? 0 : 1;
            }
            catch (Exception exception)
            {
                Debug.LogException(exception);
                return 1;
            }
        }

        private static void Execute(BuildTarget target) => Execute(BuildProfile.For(target), null);

        // Exiting ends the process, so whatever has to be restored runs before.
        private static void Execute(BuildProfile profile, Action restore)
        {
            var target = profile.Target;
            int code;
            try
            {
                var scenes = EditorBuildSettings.scenes.Where(s => s.enabled).Select(s => s.path).ToArray();
                var output = ReadOutput(Environment.GetCommandLineArgs(), profile.DefaultOutput);
                code = Run(profile, scenes, output,
                    options => BuildPipeline.BuildPlayer(options).summary.result == BuildResult.Succeeded,
                    t => BuildPipeline.IsBuildTargetSupported(BuildPipeline.GetBuildTargetGroup(t), t));
            }
            catch (Exception exception)
            {
                Debug.LogException(exception);
                code = 1;
            }

            restore?.Invoke();
            Debug.Log($"Flint build {target} finished with exit code {code}.");
            EditorApplication.Exit(code);
        }
    }
}
#endif
