using System;
using System.IO;
using System.Linq;

namespace Flint.Tools
{
    /// <summary>Finds the files that content names as <c>Packages/name/…</c>.</summary>
    internal static class PackagePaths
    {
        /// <summary>Where <paramref name="file"/> lies, for the project of the current directory.</summary>
        public static string Resolve(string file)
        {
#if UNITY_EDITOR
            return UnityEditor.FileUtil.GetPhysicalPath(file);
#else
            return Find(Directory.GetCurrentDirectory(), file);
#endif
        }

        /// <summary>
        /// Where <paramref name="file"/> lies in <paramref name="project"/> without asking Unity: in a package kept inside
        /// the project, or else in the copy Unity fetched into <c>Library/PackageCache</c>. A file that is in neither
        /// place gets the embedded path, which does not exist.
        /// </summary>
        public static string Find(string project, string file)
        {
            var embedded = Path.Combine(project, file);
            if (File.Exists(embedded)) return embedded;
            var parts = file.Split(new[] { '/' }, 3);
            var cache = Path.Combine(project, "Library", "PackageCache");
            if (parts.Length < 3 || !Directory.Exists(cache)) return embedded;
            // Unity appends the version or a hash of the commit to the folder's name.
            return Directory.GetDirectories(cache, parts[1] + "@*")
                       .OrderBy(folder => folder, StringComparer.Ordinal)
                       .Select(folder => Path.Combine(folder, parts[2]))
                       .FirstOrDefault(File.Exists)
                   ?? embedded;
        }
    }
}
