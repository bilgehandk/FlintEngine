using System.Collections.Generic;
using System.IO;
using System.Linq;

namespace Flint.Studio
{
    /// <summary>The projects opened lately, newest first, kept in a text file with one folder per line.</summary>
    internal sealed class RecentProjects
    {
        private const int Most = 8;
        private readonly string file;

        public RecentProjects(string file) => this.file = file;

        /// <summary>The folders that are still there.</summary>
        public IReadOnlyList<string> Folders => Remembered().Where(Directory.Exists).ToList();

        /// <summary>Puts <paramref name="folder"/> first.</summary>
        public void Add(string folder) => Keep(new[] { folder }.Concat(Remembered().Where(f => f != folder)));

        /// <summary>Takes <paramref name="folder"/> off the list; the folder itself is not touched.</summary>
        public void Remove(string folder) => Keep(Remembered().Where(f => f != folder));

        private void Keep(IEnumerable<string> folders)
        {
            var kept = folders.Take(Most).ToArray();
            Directory.CreateDirectory(Path.GetDirectoryName(file));
            File.WriteAllLines(file, kept);
        }

        private IEnumerable<string> Remembered() =>
            File.Exists(file) ? File.ReadAllLines(file).Where(line => line.Length > 0) : Enumerable.Empty<string>();
    }
}
