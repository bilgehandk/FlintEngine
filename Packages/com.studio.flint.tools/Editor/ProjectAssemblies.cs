using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;

namespace Flint.Tools
{
    /// <summary>
    /// The game's own compiled code, as Unity left it in <c>Library/ScriptAssemblies</c>. Flint Studio, the application,
    /// loads it to learn the game's components from its <see cref="IContentSchema"/> types.
    /// </summary>
    public static class ProjectAssemblies
    {
        private const string Folder = "Library/ScriptAssemblies";

        private static readonly List<Assembly> loaded = new List<Assembly>();

        /// <summary>What the latest <see cref="Load"/> loaded.</summary>
        public static IReadOnlyList<Assembly> Loaded => loaded;

        /// <summary>The assemblies of <paramref name="project"/> that are the game's: not Unity's, Flint's or tests.</summary>
        public static IReadOnlyList<string> Find(string project)
        {
            var folder = Path.Combine(project, Folder);
            if (!Directory.Exists(folder)) return Array.Empty<string>();
            return Directory.GetFiles(folder, "*.dll")
                .Where(file => IsTheGames(Path.GetFileNameWithoutExtension(file)))
                .OrderBy(file => file, StringComparer.Ordinal)
                .ToArray();
        }

        /// <summary>
        /// Loads them in place of those loaded before and returns what could not be loaded. The files are read whole, so
        /// Unity can write them again meanwhile.
        /// </summary>
        public static IReadOnlyList<string> Load(string project)
        {
            loaded.Clear();
            var failures = new List<string>();
            foreach (var file in Find(project))
            {
                try
                {
                    loaded.Add(Assembly.Load(File.ReadAllBytes(file)));
                }
                catch (Exception exception) when (exception is BadImageFormatException || exception is IOException)
                {
                    failures.Add($"{Path.GetFileName(file)}: {exception.Message}");
                }
            }

            return failures;
        }

        private static bool IsTheGames(string name) =>
            !name.StartsWith("Unity", StringComparison.Ordinal) && !name.StartsWith("Flint.", StringComparison.Ordinal)
            && !name.StartsWith("nunit", StringComparison.OrdinalIgnoreCase)
            && !name.EndsWith(".Tests", StringComparison.Ordinal) && !name.EndsWith("TestRunner", StringComparison.Ordinal);
    }
}
