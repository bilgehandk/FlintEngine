using System;
using System.IO;
using System.Linq;
using Flint.Core;
using Flint.Tools;

namespace Flint.Studio
{
    /// <summary>
    /// A game folder as the application knows it: a Unity project, which Unity opens only to build.
    /// </summary>
    internal static class StudioProject
    {
        /// <summary>The engine's packages, which a new project gets its own copy of.</summary>
        public static readonly string[] Packages = { "com.bilgehandk.flint.core", "com.bilgehandk.flint.core3d", "com.bilgehandk.flint.host", "com.bilgehandk.flint.host3d", "com.bilgehandk.flint.tools" };

        private const string VersionFile = "ProjectSettings/ProjectVersion.txt";
        private const string VersionKey = "m_EditorVersion:";
        /// <summary>The template a new project starts with unless another is chosen.</summary>
        public const string FirstScene = "platformer";

        // The physics SDK "None": the tool package switches Unity's physics module on, and Flint uses none of it,
        // so without this a game would carry PhysX. Unity fills in the rest of the file when it opens the project.
        private const string NoPhysics = "%YAML 1.1\n%TAG !u! tag:unity3d.com,2011:\n--- !u!55 &1\nPhysicsManager:\n  serializedVersion: 23\n  m_CurrentBackendId: 3737844653\n";

        /// <summary>Whether <paramref name="folder"/> holds a project.</summary>
        public static bool IsProject(string folder) =>
            !string.IsNullOrEmpty(folder) && Directory.Exists(Path.Combine(folder, "Assets")) && UnityVersionOf(folder) != null;

        /// <summary>The Unity version the project is for, or null.</summary>
        public static string UnityVersionOf(string folder)
        {
            var file = Path.Combine(folder, VersionFile);
            if (!File.Exists(file)) return null;
            var line = File.ReadLines(file).FirstOrDefault(l => l.StartsWith(VersionKey, StringComparison.Ordinal));
            return line?.Substring(VersionKey.Length).Trim();
        }

        /// <summary>
        /// Makes a project in <paramref name="folder"/>, which must be empty or missing: the packages copied from
        /// <paramref name="packagesFolder"/>, a first scene of <paramref name="template"/> and the art it uses. Nothing here needs Unity.
        /// </summary>
        public static void Create(string folder, string unityVersion, string packagesFolder, string template = FirstScene)
        {
            if (Directory.Exists(folder) && Directory.EnumerateFileSystemEntries(folder).Any())
                throw new FlintAssetException($"{folder} is not empty: a new project needs a folder of its own.");
            foreach (var package in Packages)
                if (!File.Exists(Path.Combine(packagesFolder, package, "package.json")))
                    throw new FlintAssetException($"The package {package} is missing from {packagesFolder}.");

            foreach (var package in Packages) Copy(Path.Combine(packagesFolder, package), Path.Combine(folder, "Packages", package));
            // The embedded packages bring their own dependencies.
            Write(folder, "Packages/manifest.json", "{\n  \"dependencies\": {}\n}\n");
            Write(folder, VersionFile, $"{VersionKey} {unityVersion}\n");
            Write(folder, "ProjectSettings/DynamicsManager.asset", NoPhysics);
            Write(folder, ".gitignore", "/Library/\n/Temp/\n/Logs/\n/Builds/\n/UserSettings/\n/obj/\n");
            var source = Path.Combine(folder, ScenePlayer.SourceFolder);
            Directory.CreateDirectory(source);
            StarterArt.Ensure(source);
            SceneTemplates.Create(source, template, ContentSchemas.Create());
        }

        /// <summary>The folder as a person reads it: with ~ for <paramref name="home"/>.</summary>
        public static string ShortPath(string folder, string home)
        {
            if (string.IsNullOrEmpty(home) || !folder.StartsWith(home, StringComparison.Ordinal)) return folder;
            if (folder.Length == home.Length) return "~";
            var next = folder[home.Length];
            return next == '/' || next == '\\' ? "~" + folder.Substring(home.Length) : folder;
        }

        /// <summary>When something of the game was last written, or the folder itself without one.</summary>
        public static DateTime LastEdit(string folder)
        {
            var source = Path.Combine(folder, ScenePlayer.SourceFolder);
            var files = Directory.Exists(source) ? Directory.GetFiles(source) : new string[0];
            return files.Length == 0 ? Directory.GetLastWriteTime(folder) : files.Max(File.GetLastWriteTime);
        }

        private static void Write(string folder, string file, string text)
        {
            var path = Path.Combine(folder, file);
            Directory.CreateDirectory(Path.GetDirectoryName(path));
            File.WriteAllText(path, text);
        }

        private static void Copy(string from, string to)
        {
            Directory.CreateDirectory(to);
            foreach (var file in Directory.GetFiles(from)) File.Copy(file, Path.Combine(to, Path.GetFileName(file)));
            foreach (var folder in Directory.GetDirectories(from)) Copy(folder, Path.Combine(to, Path.GetFileName(folder)));
        }
    }
}
