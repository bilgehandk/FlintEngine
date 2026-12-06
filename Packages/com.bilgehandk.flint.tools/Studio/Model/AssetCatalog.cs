using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using Flint.Core;
using Flint.Core3D;

namespace Flint.Studio
{
    /// <summary>The kinds of content a source folder holds, in listing order.</summary>
    public enum AssetKind
    {
        /// <summary>A picture of an atlas.</summary>
        Sprite,
        /// <summary>A scene file.</summary>
        Scene,
        /// <summary>An animation clip.</summary>
        Animation,
        /// <summary>A bitmap font.</summary>
        Font,
        /// <summary>The tiles of a scene.</summary>
        Tilemap,
        /// <summary>An interface layout.</summary>
        Interface,
        /// <summary>A particle effect.</summary>
        Effect,
        /// <summary>A data table.</summary>
        Table,
        /// <summary>An entity kept in a file of its own.</summary>
        Prefab,
        /// <summary>A model of a mesh, with its material.</summary>
        Model,
    }

    /// <summary>One thing the asset panel shows.</summary>
    public sealed class AssetEntry
    {
        internal AssetEntry(AssetKind kind, string name, string path, string atlas = null, string problem = null, string picture = null)
        {
            Picture = picture ?? (kind == AssetKind.Sprite ? name : null);
            Kind = kind;
            Name = name;
            Path = path;
            Atlas = atlas;
            Problem = problem;
        }

        /// <summary>The sprite that shows what it looks like, or null.</summary>
        public string Picture { get; }
        /// <summary>What it is.</summary>
        public AssetKind Kind { get; }
        /// <summary>The name content refers to it by.</summary>
        public string Name { get; }
        /// <summary>The source file.</summary>
        public string Path { get; }
        /// <summary>The atlas of a sprite, otherwise null.</summary>
        public string Atlas { get; }
        /// <summary>Why the file cannot be used, or null.</summary>
        public string Problem { get; }
    }

    /// <summary>The content sources of a game.</summary>
    public static class AssetCatalog
    {
        private static readonly byte[] PngSignature = { 137, 80, 78, 71, 13, 10, 26, 10 };

        /// <summary>Everything in a source folder, ordered by kind and name; empty when the folder is missing.</summary>
        public static IReadOnlyList<AssetEntry> Scan(string sourceFolder)
        {
            var entries = new List<AssetEntry>();
            if (!Directory.Exists(sourceFolder)) return entries;
            foreach (var folder in Directory.GetDirectories(sourceFolder, "*.atlas"))
            foreach (var file in Directory.GetFiles(folder))
            {
                if (!string.Equals(Path.GetExtension(file), ".png", StringComparison.OrdinalIgnoreCase)) continue;
                entries.Add(new AssetEntry(AssetKind.Sprite, Path.GetFileNameWithoutExtension(file), file,
                    Path.GetFileNameWithoutExtension(folder)));
            }

            foreach (var file in Directory.GetFiles(sourceFolder, "*.scene.json"))
                entries.Add(new AssetEntry(AssetKind.Scene, Stem(file, ".scene.json"), file));
            foreach (var file in Directory.GetFiles(sourceFolder, "*.tilemap.json"))
                entries.Add(new AssetEntry(AssetKind.Tilemap, Stem(file, ".tilemap.json"), file));
            foreach (var file in Directory.GetFiles(sourceFolder, "*.ui.json"))
                entries.Add(new AssetEntry(AssetKind.Interface, Stem(file, ".ui.json"), file));
            foreach (var file in Directory.GetFiles(sourceFolder, "*.font.json"))
                entries.Add(new AssetEntry(AssetKind.Font, Stem(file, ".font.json"), file));
            foreach (var file in Directory.GetFiles(sourceFolder, "*.table.json"))
            {
                try
                {
                    TableJson.Parse(File.ReadAllText(file));
                    entries.Add(new AssetEntry(AssetKind.Table, Stem(file, ".table.json"), file));
                }
                catch (FlintAssetException exception)
                {
                    entries.Add(new AssetEntry(AssetKind.Table, Stem(file, ".table.json"), file, problem: exception.Message));
                }
            }

            foreach (var file in Directory.GetFiles(sourceFolder, "*.prefab.json"))
            {
                try
                {
                    var text = File.ReadAllText(file);
                    // The scene format, read without knowing the components of the game.
                    var entities = JsonParser.Parse(text).Member("entities") ?? throw new FlintAssetException("It has no entities.");
                    var sprite = entities.Items.Count == 0 ? null
                        : entities.Items[0].Member("components")?.Member("flint.sprite")?.Member("Sprite")?.Text;
                    entries.Add(new AssetEntry(AssetKind.Prefab, Stem(file, ".prefab.json"), file, picture: sprite));
                }
                catch (FlintAssetException exception)
                {
                    entries.Add(new AssetEntry(AssetKind.Prefab, Stem(file, ".prefab.json"), file, problem: exception.Message));
                }
            }

            foreach (var file in Directory.GetFiles(sourceFolder, "*.glb"))
            {
                try
                {
                    GlbReader.Read(File.ReadAllBytes(file));
                    entries.Add(new AssetEntry(AssetKind.Model, Stem(file, ".glb"), file));
                }
                catch (FlintAssetException exception)
                {
                    entries.Add(new AssetEntry(AssetKind.Model, Stem(file, ".glb"), file, problem: exception.Message));
                }
            }

            foreach (var file in Directory.GetFiles(sourceFolder, "*.fx.json"))
            {
                try
                {
                    foreach (var effect in EffectJson.Parse(File.ReadAllText(file)).Effects)
                        entries.Add(new AssetEntry(AssetKind.Effect, effect.Name, file));
                }
                catch (FlintAssetException exception)
                {
                    entries.Add(new AssetEntry(AssetKind.Effect, Stem(file, ".fx.json"), file, problem: exception.Message));
                }
            }

            foreach (var file in Directory.GetFiles(sourceFolder, "*.anim.json"))
            {
                try
                {
                    foreach (var clip in AnimationAsset.Load(AnimationJson.Compile(File.ReadAllText(file))).Clips)
                        entries.Add(new AssetEntry(AssetKind.Animation, clip.Name, file));
                }
                catch (FlintAssetException exception)
                {
                    entries.Add(new AssetEntry(AssetKind.Animation, Stem(file, ".anim.json"), file, problem: exception.Message));
                }
            }

            return entries.OrderBy(e => e.Kind).ThenBy(e => e.Name, StringComparer.Ordinal).ToList();
        }

        /// <summary>The entries whose name contains the query, ignoring case, of one kind or of all.</summary>
        public static IReadOnlyList<AssetEntry> Filter(IReadOnlyList<AssetEntry> entries, string query, AssetKind? kind) =>
            entries.Where(e => (kind == null || e.Kind == kind)
                               && e.Name.IndexOf(query ?? string.Empty, StringComparison.OrdinalIgnoreCase) >= 0).ToList();

        /// <summary>
        /// Copies a PNG file into an atlas of the source folder and returns the new path. Characters a name should not
        /// have become dashes. Throws <see cref="FlintAssetException"/> for anything that would break the content, such
        /// as a name another sprite already has.
        /// </summary>
        public static string Import(string sourceFolder, string atlas, string file)
        {
            if (string.IsNullOrEmpty(atlas) || atlas.Any(c => !IsNameCharacter(c)))
                throw new FlintAssetException($"'{atlas}' is not an atlas name: use letters, digits, '-' and '_'.");
            if (!File.Exists(file)) throw new FlintAssetException($"There is no file {file}.");
            if (!string.Equals(Path.GetExtension(file), ".png", StringComparison.OrdinalIgnoreCase) || !IsPng(file))
                throw new FlintAssetException($"{Path.GetFileName(file)} is not a PNG picture.");

            var name = Clean(Path.GetFileNameWithoutExtension(file));
            if (name.Length == 0) throw new FlintAssetException($"{Path.GetFileName(file)} has no usable name.");
            // File systems may ignore case, so names must differ in more than that.
            var taken = Scan(sourceFolder).FirstOrDefault(e =>
                e.Kind == AssetKind.Sprite && string.Equals(e.Name, name, StringComparison.OrdinalIgnoreCase));
            if (taken != null) throw new FlintAssetException($"There already is a sprite called '{taken.Name}' in atlas '{taken.Atlas}'.");

            var folder = Path.Combine(sourceFolder, atlas + ".atlas");
            Directory.CreateDirectory(folder);
            var target = Path.Combine(folder, name + ".png");
            File.Copy(file, target);
            return target;
        }

        private static bool IsNameCharacter(char c) => char.IsLetterOrDigit(c) || c == '-' || c == '_';

        internal static string Clean(string name)
        {
            var clean = new StringBuilder();
            foreach (var c in name)
            {
                if (IsNameCharacter(c) && !(c == '-' && clean.Length > 0 && clean[clean.Length - 1] == '-')) clean.Append(c);
                else if (!IsNameCharacter(c) && clean.Length > 0 && clean[clean.Length - 1] != '-') clean.Append('-');
            }

            return clean.ToString().Trim('-');
        }

        private static bool IsPng(string file)
        {
            using var stream = File.OpenRead(file);
            foreach (var expected in PngSignature)
                if (stream.ReadByte() != expected) return false;
            return true;
        }

        private static string Stem(string file, string suffix)
        {
            var name = Path.GetFileName(file);
            return name.Substring(0, name.Length - suffix.Length);
        }
    }
}
