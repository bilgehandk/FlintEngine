using System;
using System.Collections.Generic;
using System.Linq;

namespace Flint.Studio
{
    /// <summary>What a game can be built for.</summary>
    internal enum BuildPlatform
    {
        MacOS,
        Windows,
        Android,
        IOS,
        Web,
    }

    /// <summary>Finds the Unity installation that builds a project.</summary>
    internal static class UnityInstall
    {
        /// <summary>The environment variable that names the Unity executable to use.</summary>
        public const string Variable = "UNITY_EDITOR";

        /// <summary>
        /// The Unity executable of <paramref name="version"/>: <paramref name="named"/> if there is one, otherwise where
        /// Unity Hub installs it. Null when there is none.
        /// </summary>
        public static string Find(string version, bool windows, string named, Func<string, bool> exists)
        {
            var path = !string.IsNullOrEmpty(named) ? named
                : windows ? $@"C:\Program Files\Unity\Hub\Editor\{version}\Editor\Unity.exe"
                : $"/Applications/Unity/Hub/Editor/{version}/Unity.app/Contents/MacOS/Unity";
            return exists(path) ? path : null;
        }
    }

    /// <summary>The one thing the application asks Unity for: a build, without a window.</summary>
    internal static class UnityBuild
    {
        private const int MostErrors = 8;

        /// <summary>Where a build of <paramref name="platform"/> goes, inside the project.</summary>
        public static string Output(BuildPlatform platform) => platform switch
        {
            BuildPlatform.MacOS => "Builds/macOS/Game.app",
            BuildPlatform.Windows => "Builds/Windows/Game.exe",
            BuildPlatform.Android => "Builds/Android/Game.aab",
            BuildPlatform.IOS => "Builds/iOS",
            _ => "Builds/Web",
        };

        /// <summary>Unity's command line for a build of the project, playing <paramref name="scene"/> if it has no scene of its own.</summary>
        public static string[] Arguments(string project, BuildPlatform platform, string scene, string output, string log)
        {
            var target = platform switch
            {
                BuildPlatform.MacOS => "OSXUniversal",
                BuildPlatform.Windows => "Win64",
                BuildPlatform.Android => "Android",
                BuildPlatform.IOS => "iOS",
                _ => "WebGL",
            };
            return new[]
            {
                "-batchmode", "-quit", "-projectPath", project, "-buildTarget", target,
                "-executeMethod", "Flint.Tools.StudioBuild.Build", "-flintPlatform", platform.ToString(), "-flintScene", scene,
                "-flintOutput", output, "-logFile", log,
            };
        }

        /// <summary>The lines of a build log that say what went wrong.</summary>
        public static IReadOnlyList<string> Errors(string log) => log.Split('\n')
            .Select(line => line.Trim())
            .Where(line => line.Contains("error CS") || line.StartsWith("Flint build:", StringComparison.Ordinal)
                           || line.StartsWith("Error building", StringComparison.Ordinal)
                           || line.Contains("another Unity instance is running"))
            .Distinct()
            .Take(MostErrors)
            .ToList();
    }
}
