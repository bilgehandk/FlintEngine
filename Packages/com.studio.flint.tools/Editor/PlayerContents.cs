#if UNITY_EDITOR
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using UnityEditor;
using UnityEditor.Compilation;
using UnityEngine;

namespace Flint.Tools
{
    /// <summary>
    /// Decides which optional assemblies a player needs. An assembly is optional when its definition has the
    /// constraint <c>!FLINT_NO_3D</c>; unused Burst jobs and their types would otherwise be compiled into every game.
    /// </summary>
    internal static class PlayerContents
    {
        /// <summary>The define that leaves the 3D stage out of a player.</summary>
        public const string Without3D = "FLINT_NO_3D";

        [Serializable]
        private sealed class Definition
        {
            public string[] defineConstraints = Array.Empty<string>();
        }

        /// <summary>The extra defines of a player that shows <paramref name="scenes"/>.</summary>
        public static string[] Defines(string[] scenes)
        {
            var player = CompilationPipeline.GetAssemblies(AssembliesType.PlayerWithoutTestAssemblies);
            var optional = player.Select(a => a.name).Where(IsOptional).ToArray();
            var references = player.Select(a => (a.name, a.assemblyReferences.Select(r => r.name).ToArray())).ToArray();
            return Needs(optional, Used(scenes), references) ? Array.Empty<string>() : new[] { Without3D };
        }

        /// <summary>
        /// Whether the optional assemblies have to be built: when something that is shown comes from one, or when an
        /// assembly that is always built references one and would no longer compile without it.
        /// </summary>
        public static bool Needs(ICollection<string> optional, IEnumerable<string> used, IEnumerable<(string name, string[] references)> player) =>
            used.Any(optional.Contains) || player.Any(a => !optional.Contains(a.name) && a.references.Any(optional.Contains));

        // The assemblies of every script that the scenes, and whatever is loaded by name, lead to.
        private static IEnumerable<string> Used(string[] scenes)
        {
            var loaded = AssetDatabase.GetAllAssetPaths().Where(path => path.Contains("/Resources/"));
            var roots = scenes.Concat(loaded).ToArray();
            return AssetDatabase.GetDependencies(roots, true)
                .Where(path => path.EndsWith(".cs", StringComparison.Ordinal))
                .Select(path => Path.GetFileNameWithoutExtension(CompilationPipeline.GetAssemblyNameFromScriptPath(path) ?? ""))
                .Distinct().ToArray();
        }

        private static bool IsOptional(string assembly)
        {
            var path = CompilationPipeline.GetAssemblyDefinitionFilePathFromAssemblyName(assembly);
            if (string.IsNullOrEmpty(path)) return false;
            var definition = JsonUtility.FromJson<Definition>(File.ReadAllText(Path.GetFullPath(path)));
            return definition.defineConstraints != null && definition.defineConstraints.Contains("!" + Without3D);
        }
    }
}
#endif
