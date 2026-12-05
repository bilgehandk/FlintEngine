using System;
using System.Collections.Generic;
using System.IO;
using Flint.Core;
using Flint.Core3D;
using Unity.Mathematics;
#if UNITY_EDITOR
using UnityEditor;
#endif
using UnityEngine;

namespace Flint.Tools
{
    /// <summary>
    /// Turns source content into what the player loads. In the source folder every <c>name.atlas</c> directory of PNG files
    /// becomes a texture <c>name.png</c> and <c>name.atlas.bytes</c>, and every <c>name.scene.json</c> becomes
    /// <c>name.scene.bytes</c>. A prefab, <c>name.prefab.json</c>, is a scene of one entity and becomes
    /// <c>name.prefab.bytes</c>. Both may name the sorting layers of <c>layers.json</c>. A project has at most one
    /// <c>mixer.json</c> and one <c>input.json</c>. A model <c>name.glb</c> becomes <c>name.mesh.bytes</c> and, when it is
    /// textured, <c>name.material.bytes</c>; see <see cref="GlbReader"/> for what a model may hold.
    /// </summary>
    public static class ContentCompiler
    {
        private const string GameSource = "Assets/Game/Source";
        private const string GameTextures = "Assets/Game/Generated";
        private const string GameBinaries = "Assets/StreamingAssets/Flint";

        [Serializable]
        private sealed class AtlasOptions
        {
            public float pixelsPerUnit = 16;
            public int padding = 2;
            public int maxSize = 4096;
            public SpriteOptions[] sprites;
            public string mobileCompression = "none";
            public string filter = "point";
            public FontOptions[] fonts;
        }

        [Serializable]
        private sealed class FontOptions
        {
            public string name;
            public string file;
            public int size;
            public string characters;
        }

        private const int DefaultFontSize = 48;
        private const int MinFontSize = 8;
        private const int MaxFontSize = 256;

        private static readonly Dictionary<string, FilterMode> Filters = new Dictionary<string, FilterMode>(StringComparer.Ordinal)
        {
            { "point", FilterMode.Point },
            { "bilinear", FilterMode.Bilinear },
        };

        // What atlas.json may ask for; the editor turns a name into an import format.
        private static readonly string[] Compressions = { "none", "astc4x4", "astc6x6", "astc8x8" };

#if UNITY_EDITOR
        private static readonly string[] PhonePlatforms = { "Android", "iPhone" };

        private static TextureImporterFormat? PhoneFormat(string compression) => compression switch
        {
            "astc4x4" => TextureImporterFormat.ASTC_4x4,
            "astc6x6" => TextureImporterFormat.ASTC_6x6,
            "astc8x8" => TextureImporterFormat.ASTC_8x8,
            _ => null,
        };
#endif

        [Serializable]
        private sealed class SpriteOptions
        {
            public string name;
            public float[] pivot;
        }

        /// <summary>
        /// Compiles the sample game's content; in the Unity editor it also applies pixel art import settings to its
        /// textures.
        /// </summary>
#if UNITY_EDITOR
        [MenuItem("Flint/Compile Game Content")]
#endif
        public static void CompileGame()
        {
            CompileFolder(GameSource, GameTextures, GameBinaries);
#if UNITY_EDITOR
            ImportAtlasTextures(GameSource, GameTextures);
#endif
        }

#if UNITY_EDITOR
        /// <summary>
        /// Imports the atlas textures that were compiled into <paramref name="textureFolder"/>, a folder inside the
        /// project: filtered as the atlas says, without mip maps, at their full size and uncompressed, except for the phone
        /// platforms of atlases that ask for <c>mobileCompression</c>.
        /// </summary>
        public static void ImportAtlasTextures(string sourceFolder, string textureFolder)
        {
            AssetDatabase.Refresh();
            foreach (var folder in Sorted(Directory.GetDirectories(sourceFolder, "*.atlas")))
            {
                var options = ReadOptions(Path.Combine(folder, "atlas.json"));
                var texture = textureFolder.TrimEnd('/') + "/" + Path.GetFileNameWithoutExtension(folder) + ".png";
                ImportAtlasTexture(texture, Filters[options.filter], PhoneFormat(options.mobileCompression));
            }
        }

#endif

        /// <summary>How the textures of an atlas folder are to be filtered, as its <c>atlas.json</c> says.</summary>
        public static FilterMode FilterOf(string atlasFolder) => Filters[ReadOptions(Path.Combine(atlasFolder, "atlas.json")).filter];

        /// <summary>Compiles only the atlases of a source folder, for previews.</summary>
        public static void CompileAtlases(string sourceFolder, string textureFolder, string binaryFolder)
        {
            if (!Directory.Exists(sourceFolder)) throw new DirectoryNotFoundException($"There is no folder {sourceFolder}.");
            RefuseFontsWrittenTwice(sourceFolder);
            foreach (var folder in Sorted(Directory.GetDirectories(sourceFolder, "*.atlas")))
                CompileAtlas(folder, textureFolder, binaryFolder);
        }

        /// <summary>
        /// Compiles a source folder. Textures go to <paramref name="textureFolder"/>, binaries to
        /// <paramref name="binaryFolder"/>. Files whose content would not change are left untouched.
        /// An atlas folder may contain <c>atlas.json</c> with <c>pixelsPerUnit</c> (default 16), <c>padding</c> (default 2),
        /// <c>maxSize</c> (default 4096), <c>sprites</c>, a list of <c>{ "name": "a", "pivot": [0.5, 0] }</c>,
        /// <c>filter</c> (<c>point</c> by default or <c>bilinear</c>), <c>mobileCompression</c> (<c>none</c> by default,
        /// <c>astc4x4</c>, <c>astc6x6</c> or <c>astc8x8</c>) and <c>fonts</c>, a list of
        /// <c>{ "name": "menu", "file": "../font.ttf", "size": 48, "characters": "ABC" }</c>. Each TrueType file becomes a
        /// sheet sprite <c>name</c> of the atlas and a proportional font <c>name.font.bytes</c>. A file path is relative
        /// to the atlas folder unless it starts with <c>Packages/</c>; without <c>characters</c> the font holds ASCII,
        /// western European and Turkish letters.
        /// </summary>
        public static void CompileFolder(string sourceFolder, string textureFolder, string binaryFolder, ComponentSchema schema = null)
        {
            if (!Directory.Exists(sourceFolder)) throw new DirectoryNotFoundException($"There is no folder {sourceFolder}.");
            schema ??= ContentSchemas.Create();

            CompileAtlases(sourceFolder, textureFolder, binaryFolder);
            var layers = SortingLayers.In(sourceFolder);
            CompileFiles(sourceFolder, binaryFolder, "*.scene.json",
                json => SceneJson.Compile(json, schema, SceneJson.PrefabsIn(sourceFolder), layers));
            CompileFiles(sourceFolder, binaryFolder, "*.prefab.json", json => SceneJson.Compile(json, schema, layers: layers));
            CompileFiles(sourceFolder, binaryFolder, "*.anim.json", AnimationJson.Compile);
            CompileFiles(sourceFolder, binaryFolder, "*.font.json", FontJson.Compile);
            CompileFiles(sourceFolder, binaryFolder, "*.tilemap.json", TileMapJson.Compile);
            CompileFiles(sourceFolder, binaryFolder, "*.ui.json", UiJson.Compile);
            CompileFiles(sourceFolder, binaryFolder, "*.fx.json", EffectJson.Compile);
            CompileFiles(sourceFolder, binaryFolder, "*.strings.json", TextJson.Compile);
            CompileFiles(sourceFolder, binaryFolder, "*.dialogue.json", DialogueJson.Compile);
            CompileFiles(sourceFolder, binaryFolder, "*.table.json", TableJson.Compile);
            CompileFiles(sourceFolder, binaryFolder, "*.timeline.json", TimelineJson.Compile);
            CompileFiles(sourceFolder, binaryFolder, "mixer.json", MixerJson.Compile);
            CompileFiles(sourceFolder, binaryFolder, "input.json", json => InputJson.Compile(json, IsKeyName));
            CompileModels(sourceFolder, binaryFolder);
        }

        /// <summary>
        /// The compiled name of a file that belongs to a scene, such as <c>arena.tilemap.bytes</c> for the kind
        /// <c>tilemap</c>, when the source folder has it; otherwise null.
        /// </summary>
        public static string SceneSidecar(string sourceFolder, string scene, string kind) =>
            File.Exists(Path.Combine(sourceFolder, $"{scene}.{kind}.json")) ? $"{scene}.{kind}.bytes" : null;

        /// <summary>
        /// The compiled name of a file a project has once, such as <c>input.bytes</c> for the kind <c>input</c>, when the
        /// source folder has it; otherwise null.
        /// </summary>
        public static string ProjectFile(string sourceFolder, string kind) =>
            File.Exists(Path.Combine(sourceFolder, kind + ".json")) ? kind + ".bytes" : null;

        // Enum.TryParse would also take numbers.
        private static bool IsKeyName(string name) => Enum.IsDefined(typeof(KeyCode), name);

        // Every font becomes name.font.bytes, so a name may be used once in the whole folder.
        private static void RefuseFontsWrittenTwice(string sourceFolder)
        {
            var written = new Dictionary<string, string>(StringComparer.Ordinal);
            foreach (var folder in Sorted(Directory.GetDirectories(sourceFolder, "*.atlas")))
            foreach (var font in ReadOptions(Path.Combine(folder, "atlas.json")).fonts ?? Array.Empty<FontOptions>())
            {
                var other = Path.Combine(sourceFolder, font.name + ".font.json");
                if (File.Exists(other)) throw new FlintAssetException($"{other} and a font in {folder} would both write {font.name}.font.bytes.");
                if (written.TryGetValue(font.name, out var first))
                    throw new FlintAssetException($"{first} and {folder} both have a font called '{font.name}'.");
                written.Add(font.name, folder);
            }
        }

        // name.kind.json becomes name.kind.bytes; errors name the source file.
        private static void CompileFiles(string sourceFolder, string binaryFolder, string pattern, Func<string, byte[]> compile)
        {
            foreach (var file in Sorted(Directory.GetFiles(sourceFolder, pattern)))
            {
                byte[] bytes;
                try
                {
                    bytes = compile(File.ReadAllText(file));
                }
                catch (FlintAssetException exception)
                {
                    throw new FlintAssetException($"{file}: {exception.Message}", exception);
                }

                var name = Path.GetFileName(file);
                WriteIfChanged(Path.Combine(binaryFolder, name.Substring(0, name.Length - ".json".Length) + ".bytes"), bytes);
            }
        }

        // name.glb becomes name.mesh.bytes, and name.material.bytes while the model has a texture.
        /// <summary>
        /// The compiled names of the meshes, and of the materials of the textured ones, that the models of a source
        /// folder become, in name order.
        /// </summary>
        public static void ModelFiles(string sourceFolder, out string[] meshes, out string[] materials)
        {
            var meshFiles = new List<string>();
            var materialFiles = new List<string>();
            foreach (var file in Sorted(Directory.GetFiles(sourceFolder, "*.glb")))
            {
                var name = Path.GetFileNameWithoutExtension(file);
                meshFiles.Add(name + ".mesh.bytes");
                if (ReadModel(file).Material != null) materialFiles.Add(name + ".material.bytes");
            }

            meshes = meshFiles.ToArray();
            materials = materialFiles.ToArray();
        }

        /// <summary>The models of a source folder with their names, in name order, as an editor shows them.</summary>
        public static IReadOnlyList<KeyValuePair<string, GlbModel>> ReadModels(string sourceFolder)
        {
            var models = new List<KeyValuePair<string, GlbModel>>();
            foreach (var file in Sorted(Directory.GetFiles(sourceFolder, "*.glb")))
                models.Add(new KeyValuePair<string, GlbModel>(Path.GetFileNameWithoutExtension(file), ReadModel(file)));
            return models;
        }

        private static GlbModel ReadModel(string file)
        {
            try
            {
                return GlbReader.Read(File.ReadAllBytes(file));
            }
            catch (FlintAssetException exception)
            {
                throw new FlintAssetException($"{file}: {exception.Message}", exception);
            }
        }

        private static void CompileModels(string sourceFolder, string binaryFolder)
        {
            foreach (var file in Sorted(Directory.GetFiles(sourceFolder, "*.glb")))
            {
                var model = ReadModel(file);
                var name = Path.GetFileNameWithoutExtension(file);
                WriteIfChanged(Path.Combine(binaryFolder, name + ".mesh.bytes"), model.Mesh.ToBytes());
                var material = Path.Combine(binaryFolder, name + ".material.bytes");
                if (model.Material != null) WriteIfChanged(material, model.Material.ToBytes());
                else if (File.Exists(material)) File.Delete(material);
            }
        }

        private static string[] Sorted(string[] paths)
        {
            Array.Sort(paths, StringComparer.Ordinal);
            return paths;
        }

        private static void CompileAtlas(string folder, string textureFolder, string binaryFolder)
        {
            var options = ReadOptions(Path.Combine(folder, "atlas.json"));
            var files = Sorted(Directory.GetFiles(folder, "*.png"));
            var names = new List<string>();
            var sizes = new List<int2>();
            var images = new List<Color32[]>();
            foreach (var file in files)
            {
                names.Add(Path.GetFileNameWithoutExtension(file));
                images.Add(ReadPng(file, out var imageSize));
                sizes.Add(imageSize);
            }

            var fonts = new List<(string name, byte[] bytes)>();
            foreach (var font in options.fonts ?? Array.Empty<FontOptions>())
            {
                if (names.Contains(font.name))
                    throw new FlintAssetException($"{folder}/atlas.json: there already is a sprite called '{font.name}'.");
                GlyphFontAsset described;
                try
                {
                    described = FontRasterizer.Rasterize(FontFile(folder, font.file), font.name, font.size == 0 ? DefaultFontSize : font.size,
                        string.IsNullOrEmpty(font.characters) ? FontRasterizer.DefaultCharacters() : font.characters,
                        options.maxSize - 2 * options.padding, out var sheet, out var sheetSize);
                    names.Add(font.name);
                    sizes.Add(sheetSize);
                    images.Add(sheet);
                }
                catch (FlintAssetException exception)
                {
                    throw new FlintAssetException($"{folder}/atlas.json, font '{font.name}': {exception.Message}", exception);
                }

                fonts.Add((font.name, described.ToBytes()));
            }

            // Sprites stay in the order of their names.
            var order = new int[names.Count];
            for (var i = 0; i < order.Length; i++) order[i] = i;
            Array.Sort(order, (x, y) => string.CompareOrdinal(names[x], names[y]));

            var pivots = new Dictionary<string, float2>(StringComparer.Ordinal);
            foreach (var sprite in options.sprites ?? Array.Empty<SpriteOptions>())
            {
                if (!names.Contains(sprite.name))
                    throw new FlintAssetException($"{folder}/atlas.json names '{sprite.name}', but there is no such PNG.");
                if (sprite.pivot == null || sprite.pivot.Length == 0) continue;
                if (sprite.pivot.Length != 2)
                    throw new FlintAssetException($"{folder}/atlas.json: the pivot of '{sprite.name}' needs two numbers.");
                pivots[sprite.name] = new float2(sprite.pivot[0], sprite.pivot[1]);
            }

            var ordered = new int2[order.Length];
            for (var i = 0; i < order.Length; i++) ordered[i] = sizes[order[i]];
            if (!AtlasPacker.TryPack(ordered, options.padding, options.maxSize, out var size, out var positions))
                throw new FlintAssetException($"The sprites of {folder} do not fit into {options.maxSize} x {options.maxSize} pixels.");

            var pixels = new Color32[size.x * size.y];
            var sprites = new NamedSprite[order.Length];
            for (var i = 0; i < order.Length; i++)
            {
                var from = order[i];
                Blit(images[from], sizes[from], pixels, size.x, positions[i], options.padding);
                var min = (float2)positions[i] / size;
                var max = (float2)(positions[i] + sizes[from]) / size;
                sprites[i] = new NamedSprite(names[from], new SpriteInfo
                {
                    Uv = new float4(min, max),
                    Size = (float2)sizes[from] / options.pixelsPerUnit,
                    Pivot = pivots.TryGetValue(names[from], out var pivot) ? pivot : new float2(0.5f, 0.5f),
                });
            }

            var atlasName = Path.GetFileNameWithoutExtension(folder);
            var texture = new Texture2D(size.x, size.y, TextureFormat.RGBA32, false);
            try
            {
                texture.SetPixels32(pixels);
                WriteIfChanged(Path.Combine(textureFolder, atlasName + ".png"), texture.EncodeToPNG());
            }
            finally
            {
                UnityEngine.Object.DestroyImmediate(texture);
            }

            WriteIfChanged(Path.Combine(binaryFolder, atlasName + ".atlas.bytes"), new SpriteAtlas(size.x, size.y, sprites).ToBytes());
            foreach (var font in fonts) WriteIfChanged(Path.Combine(binaryFolder, font.name + ".font.bytes"), font.bytes);
        }

        private static AtlasOptions ReadOptions(string path)
        {
            var options = new AtlasOptions();
            if (!File.Exists(path)) return options;
            try
            {
                JsonUtility.FromJsonOverwrite(File.ReadAllText(path), options);
            }
            catch (ArgumentException exception)
            {
                throw new FlintAssetException($"{path}: {exception.Message}", exception);
            }

            if (!(options.pixelsPerUnit > 0)) throw new FlintAssetException($"{path}: pixelsPerUnit must be positive.");
            if (options.padding < 0 || options.maxSize < 1) throw new FlintAssetException($"{path}: padding or maxSize is invalid.");
            if (options.mobileCompression == null || Array.IndexOf(Compressions, options.mobileCompression) < 0)
                throw new FlintAssetException($"{path}: mobileCompression must be one of {string.Join(", ", Compressions)}.");
            if (options.filter == null || !Filters.ContainsKey(options.filter))
                throw new FlintAssetException($"{path}: filter must be one of {string.Join(", ", Filters.Keys)}.");
            var seen = new HashSet<string>(StringComparer.Ordinal);
            foreach (var font in options.fonts ?? Array.Empty<FontOptions>())
            {
                if (string.IsNullOrEmpty(font.name)) throw new FlintAssetException($"{path}: every font needs a name.");
                if (!seen.Add(font.name)) throw new FlintAssetException($"{path}: there are two fonts called '{font.name}'.");
                if (string.IsNullOrEmpty(font.file)) throw new FlintAssetException($"{path}: font '{font.name}' needs a file.");
                if (font.size != 0 && (font.size < MinFontSize || font.size > MaxFontSize))
                    throw new FlintAssetException($"{path}: the size of font '{font.name}' must be {MinFontSize} to {MaxFontSize} pixels.");
            }

            return options;
        }

        private static string FontFile(string folder, string file)
        {
            var path = file.StartsWith("Packages/", StringComparison.Ordinal)
                ? PackagePaths.Resolve(file)
                : Path.Combine(folder, file);
            path = Path.GetFullPath(path);
            if (!File.Exists(path)) throw new FlintAssetException($"There is no file {file}.");
            return path;
        }

        private static Color32[] ReadPng(string path, out int2 size)
        {
            var texture = new Texture2D(2, 2, TextureFormat.RGBA32, false);
            try
            {
                if (!texture.LoadImage(File.ReadAllBytes(path))) throw new FlintAssetException($"{path} is not a readable image.");
                size = new int2(texture.width, texture.height);
                return texture.GetPixels32();
            }
            finally
            {
                UnityEngine.Object.DestroyImmediate(texture);
            }
        }

        // Copies a sprite and repeats its edge pixels into the padding, so filtering never picks up a neighbour.
        private static void Blit(Color32[] source, int2 size, Color32[] target, int targetWidth, int2 position, int padding)
        {
            for (var y = -padding; y < size.y + padding; y++)
            {
                var row = math.clamp(y, 0, size.y - 1) * size.x;
                for (var x = -padding; x < size.x + padding; x++)
                    target[(position.y + y) * targetWidth + position.x + x] = source[row + math.clamp(x, 0, size.x - 1)];
            }
        }

        private static void WriteIfChanged(string path, byte[] bytes)
        {
            if (File.Exists(path))
            {
                var old = File.ReadAllBytes(path);
                if (old.AsSpan().SequenceEqual(bytes)) return;
            }

            Directory.CreateDirectory(Path.GetDirectoryName(path));
            File.WriteAllBytes(path, bytes);
        }

#if UNITY_EDITOR
        private static void ImportAtlasTexture(string path, FilterMode filter, TextureImporterFormat? phoneFormat)
        {
            var importer = (TextureImporter)AssetImporter.GetAtPath(path);
            importer.textureType = TextureImporterType.Default;
            importer.filterMode = filter;
            importer.wrapMode = TextureWrapMode.Clamp;
            importer.mipmapEnabled = false;
            importer.alphaIsTransparency = true;
            importer.npotScale = TextureImporterNPOTScale.None;
            importer.textureCompression = TextureImporterCompression.Uncompressed;
            // The default limit of 2048 would silently scale larger atlases down.
            importer.maxTextureSize = 16384;
            foreach (var platform in PhonePlatforms)
            {
                if (phoneFormat == null)
                {
                    importer.ClearPlatformTextureSettings(platform);
                    continue;
                }

                importer.SetPlatformTextureSettings(new TextureImporterPlatformSettings
                {
                    name = platform, overridden = true, maxTextureSize = 16384, format = phoneFormat.Value,
                });
            }

            importer.SaveAndReimport();
        }
#endif
    }
}
