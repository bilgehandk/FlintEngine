using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using Flint.Core;

namespace Flint.Studio
{
    /// <summary>
    /// Renaming, deleting and restoring the assets of a source folder that have a file of their own: sprites, scenes,
    /// prefabs, models, interfaces, tables and fonts. A rename changes the references of other content files in the same
    /// step and nothing else in them; the <c>.meta</c> file Unity keeps beside a file goes where the file goes.
    /// </summary>
    public static class AssetOperations
    {
        private const string Meta = ".meta";
        private const string AtlasFile = "atlas.json";

        /// <summary>
        /// Whether assets of a kind can be renamed and deleted. Clips and effects are parts of a file and are changed in
        /// their editors; a tilemap goes with its scene.
        /// </summary>
        public static bool HasOwnFile(AssetKind kind) =>
            kind != AssetKind.Animation && kind != AssetKind.Effect && kind != AssetKind.Tilemap;

        /// <summary>The content files that refer to an asset, and those that name it but cannot be read.</summary>
        public static IReadOnlyList<string> Uses(string sourceFolder, AssetEntry entry, ComponentSchema schema)
        {
            var users = new List<string>();
            foreach (var (file, where) in Referring(sourceFolder, entry, schema))
            {
                var text = File.ReadAllText(file);
                if (!Names(text, entry.Name)) continue;
                try
                {
                    if (JsonStrings.Replace(text, entry.Name, string.Empty, where) != text) users.Add(file);
                }
                catch (FlintAssetException)
                {
                    users.Add(file);
                }
            }

            return users;
        }

        /// <summary>
        /// The C# files under a folder that write the name of an asset in a string, alone or, for a file of content, as
        /// the start of a compiled file name. Nothing changes them.
        /// </summary>
        public static IReadOnlyList<string> CodeMentions(string codeFolder, AssetEntry entry)
        {
            if (!Directory.Exists(codeFolder)) return Array.Empty<string>();
            var alone = "\"" + entry.Name + "\"";
            var file = "\"" + entry.Name + ".";
            return Directory.GetFiles(codeFolder, "*.cs", SearchOption.AllDirectories).Where(path =>
            {
                var text = File.ReadAllText(path);
                return text.Contains(alone) || entry.Kind != AssetKind.Sprite && text.Contains(file);
            }).OrderBy(path => path, StringComparer.Ordinal).ToList();
        }

        /// <summary>
        /// Gives an asset another name, moves its files and changes what refers to it. Returns the new path. Throws
        /// <see cref="FlintAssetException"/>, with nothing changed, for a name that cannot be used or a file whose
        /// references cannot be changed.
        /// </summary>
        public static string Rename(string sourceFolder, AssetEntry entry, string name, ComponentSchema schema)
        {
            RequireOwnFile(entry);
            if (string.IsNullOrEmpty(name)) throw new FlintAssetException("The asset needs a name.");
            if (name != AssetCatalog.Clean(name))
                throw new FlintAssetException($"'{name}' cannot be a name: use letters, digits, '_' and single '-' inside it.");
            if (name == entry.Name) return entry.Path;

            var moves = OwnFiles(entry).Select(file => (from: file, to: Renamed(file, entry.Name, name))).ToList();
            RefuseTaken(sourceFolder, entry, name, moves);

            var changes = new List<(string file, string text)>();
            var referring = Referring(sourceFolder, entry, schema);
            if (entry.Kind == AssetKind.Sprite) referring = referring.Append((PivotFile(entry), PivotName));
            foreach (var (file, where) in referring)
            {
                if (!File.Exists(file)) continue;
                var text = File.ReadAllText(file);
                if (!Names(text, entry.Name)) continue;
                try
                {
                    var changed = JsonStrings.Replace(text, entry.Name, name, where);
                    if (changed != text) changes.Add((file, changed));
                }
                catch (FlintAssetException exception)
                {
                    throw new FlintAssetException($"{file} cannot be read, so its references cannot be changed. {exception.Message}", exception);
                }
            }

            foreach (var (file, text) in changes) File.WriteAllText(file, text);
            foreach (var (from, to) in moves) Move(from, to);
            return Renamed(entry.Path, entry.Name, name);
        }

        /// <summary>
        /// Moves the files of an asset into a folder of its own in <paramref name="trashFolder"/>, from which
        /// <see cref="Restore"/> brings it back. What refers to it is left as it is.
        /// </summary>
        public static void Delete(string sourceFolder, AssetEntry entry, string trashFolder)
        {
            RequireOwnFile(entry);
            var bin = Path.Combine(trashFolder, (Bins(trashFolder).Select(Number).DefaultIfEmpty(0).Max() + 1)
                .ToString("D6", CultureInfo.InvariantCulture));
            var files = OwnFiles(entry);
            Directory.CreateDirectory(bin);
            File.WriteAllText(Path.Combine(bin, "name"), entry.Name);

            // The compiler refuses an atlas that gives a pivot to a picture that is not there.
            if (entry.Kind == AssetKind.Sprite && File.Exists(PivotFile(entry)))
            {
                var before = File.ReadAllText(PivotFile(entry));
                var after = Names(before, entry.Name) ? JsonStrings.Remove(before, entry.Name, PivotName) : before;
                if (after != before)
                {
                    var relative = Relative(sourceFolder, PivotFile(entry));
                    Write(Path.Combine(bin, "before", relative), before);
                    Write(Path.Combine(bin, "after", relative), after);
                    File.WriteAllText(PivotFile(entry), after);
                }
            }

            foreach (var file in files)
            {
                var kept = Path.Combine(bin, "files", Relative(sourceFolder, file));
                Directory.CreateDirectory(Path.GetDirectoryName(kept));
                File.Move(file, kept);
            }
        }

        /// <summary>The name of the asset <see cref="Restore"/> would bring back, or null.</summary>
        public static string LatestDeleted(string trashFolder)
        {
            var bin = Bins(trashFolder).LastOrDefault();
            return bin == null ? null : File.ReadAllText(Path.Combine(bin, "name"));
        }

        /// <summary>
        /// Brings back the asset deleted last and returns its name. Throws <see cref="FlintAssetException"/> if there is
        /// none or something else has taken the place of one of its files.
        /// </summary>
        public static string Restore(string sourceFolder, string trashFolder)
        {
            var bin = Bins(trashFolder).LastOrDefault() ?? throw new FlintAssetException("There is no deleted asset to restore.");
            var name = File.ReadAllText(Path.Combine(bin, "name"));
            var kept = Path.Combine(bin, "files");
            var files = Directory.GetFiles(kept, "*", SearchOption.AllDirectories)
                .Select(file => (from: file, to: Path.Combine(sourceFolder, Relative(kept, file)))).ToList();
            var taken = files.Select(f => f.to).FirstOrDefault(File.Exists);
            if (taken != null) throw new FlintAssetException($"'{name}' cannot come back: there is a new {taken}.");

            foreach (var (from, to) in files)
            {
                Directory.CreateDirectory(Path.GetDirectoryName(to));
                File.Move(from, to);
            }

            var befores = Path.Combine(bin, "before");
            if (Directory.Exists(befores))
                foreach (var before in Directory.GetFiles(befores, "*", SearchOption.AllDirectories))
                {
                    var relative = Relative(befores, before);
                    var target = Path.Combine(sourceFolder, relative);
                    // A file somebody changed since is theirs.
                    if (File.Exists(target) && File.ReadAllText(target) == File.ReadAllText(Path.Combine(bin, "after", relative)))
                        File.Copy(before, target, true);
                }

            Directory.Delete(bin, true);
            return name;
        }

        private static void RequireOwnFile(AssetEntry entry)
        {
            if (!HasOwnFile(entry.Kind))
                throw new FlintAssetException($"'{entry.Name}' is a part of {entry.Path}: change it in the editor of that file.");
        }

        // The files that are the asset, each with its .meta.
        private static List<string> OwnFiles(AssetEntry entry)
        {
            var files = new List<string> { entry.Path };
            if (entry.Kind == AssetKind.Scene)
            {
                files.Add(StudioSession.TilesPathOf(entry.Path));
                files.Add(StudioSession.TimelinePathOf(entry.Path));
            }

            return files.SelectMany(file => new[] { file, file + Meta }).Where(File.Exists).ToList();
        }

        private static string Renamed(string file, string name, string replacement) =>
            Path.Combine(Path.GetDirectoryName(file), replacement + Path.GetFileName(file).Substring(name.Length));

        private static void RefuseTaken(string sourceFolder, AssetEntry entry, string name, List<(string from, string to)> moves)
        {
            // File systems may ignore case, so names must differ in more than that; the asset's own do not count.
            bool Same(string other) => string.Equals(other, name, StringComparison.OrdinalIgnoreCase);
            var taken = AssetCatalog.Scan(sourceFolder).Any(e => e.Kind == entry.Kind && e.Path != entry.Path && Same(e.Name));
            if (entry.Kind == AssetKind.Sprite || entry.Kind == AssetKind.Font)
                taken |= Directory.GetDirectories(sourceFolder, "*.atlas")
                    .Any(atlas => FontNames(Path.Combine(atlas, AtlasFile)).Any(Same));
            if (!string.Equals(entry.Name, name, StringComparison.OrdinalIgnoreCase)) taken |= moves.Any(m => File.Exists(m.to));
            if (taken) throw new FlintAssetException($"There already is something called '{name}'.");
        }

        private static IEnumerable<string> FontNames(string atlasFile)
        {
            if (!File.Exists(atlasFile)) return Array.Empty<string>();
            try
            {
                var fonts = JsonParser.Parse(File.ReadAllText(atlasFile)).Member("fonts");
                return fonts?.Items?.Select(f => f.Member("name")?.Text).ToList() ?? Enumerable.Empty<string>();
            }
            catch (FlintAssetException)
            {
                // The compiler says what is wrong with it.
                return Array.Empty<string>();
            }
        }

        private static void Move(string from, string to)
        {
            // A change of case alone is no move to a file system that ignores case.
            var between = from + ".renaming";
            File.Move(from, between);
            File.Move(between, to);
        }

        private static bool Names(string text, string name) => text.Contains("\"" + name + "\"");

        // Every content file that may refer to the asset, with where in it such a reference stands.
        private static IEnumerable<(string file, Func<IReadOnlyList<string>, bool> where)> Referring(string sourceFolder,
            AssetEntry entry, ComponentSchema schema)
        {
            IEnumerable<(string, Func<IReadOnlyList<string>, bool>)> All(string pattern, Func<IReadOnlyList<string>, bool> where) =>
                Directory.GetFiles(sourceFolder, pattern).OrderBy(f => f, StringComparer.Ordinal).Select(f => (f, where));

            if (entry.Kind == AssetKind.Sprite)
            {
                var fields = Fields(schema, FieldKind.Sprite);
                return All("*.scene.json", fields).Concat(All("*.prefab.json", fields))
                    .Concat(All("*.tilemap.json", At("tiles", JsonStrings.Item, "sprite")))
                    .Concat(All("*.anim.json", path => At("clips", JsonStrings.Item, "frames", JsonStrings.Item)(path)
                                                       || At("clips", JsonStrings.Item, "frames", JsonStrings.Item, "sprite")(path)))
                    .Concat(All("*.fx.json", At("effects", JsonStrings.Item, "sprite")))
                    .Concat(All("*.font.json", At("sheet")));
            }

            if (entry.Kind == AssetKind.Prefab) return All("*.scene.json", At("entities", JsonStrings.Item, "prefab"));
            if (entry.Kind == AssetKind.Model)
            {
                // A model is a mesh and the material of the same name.
                var fields = Fields(schema, FieldKind.Mesh, FieldKind.Material);
                return All("*.scene.json", fields).Concat(All("*.prefab.json", fields));
            }

            return Enumerable.Empty<(string, Func<IReadOnlyList<string>, bool>)>();
        }

        private static Func<IReadOnlyList<string>, bool> At(params string[] keys) => path => path.SequenceEqual(keys);

        // A field of one of the kinds in a component of an entity.
        private static Func<IReadOnlyList<string>, bool> Fields(ComponentSchema schema, params FieldKind[] kinds)
        {
            var found = new HashSet<(string, string)>();
            foreach (var component in ComponentDescription.Of(schema))
            foreach (var field in component.Fields)
                if (kinds.Contains(field.Kind)) found.Add((component.Key, field.Name));
            return path => path.Count == 5 && path[0] == "entities" && path[2] == "components" && found.Contains((path[3], path[4]));
        }

        private static string PivotFile(AssetEntry sprite) => Path.Combine(Path.GetDirectoryName(sprite.Path), AtlasFile);

        private static bool PivotName(IReadOnlyList<string> path) => At("sprites", JsonStrings.Item, "name")(path);

        private static IEnumerable<string> Bins(string trashFolder) => Directory.Exists(trashFolder)
            ? Directory.GetDirectories(trashFolder).Where(bin => Number(bin) > 0).OrderBy(Number)
            : Enumerable.Empty<string>();

        private static int Number(string bin) =>
            int.TryParse(Path.GetFileName(bin), NumberStyles.None, CultureInfo.InvariantCulture, out var number) ? number : 0;

        private static string Relative(string folder, string file) => Path.GetFullPath(file)
            .Substring(Path.GetFullPath(folder).TrimEnd(Path.DirectorySeparatorChar).Length + 1);

        private static void Write(string file, string text)
        {
            Directory.CreateDirectory(Path.GetDirectoryName(file));
            File.WriteAllText(file, text);
        }
    }
}
