using System;
using System.Collections.Generic;
using System.IO;
using Flint.Core;
using Unity.Mathematics;
using UnityEditor;
using UnityEngine;

namespace Flint.Tools
{
    /// <summary>
    /// Turns source content into what the player loads. In the source folder every <c>name.atlas</c> directory of PNG files
    /// becomes a texture <c>name.png</c> and <c>name.atlas.bytes</c>, and every <c>name.scene.json</c> becomes
    /// <c>name.scene.bytes</c>.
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
        }

        private static readonly Dictionary<string, TextureImporterFormat?> Compressions =
            new Dictionary<string, TextureImporterFormat?>(StringComparer.Ordinal)
            {
                { "none", null },
                { "astc4x4", TextureImporterFormat.ASTC_4x4 },
                { "astc6x6", TextureImporterFormat.ASTC_6x6 },
                { "astc8x8", TextureImporterFormat.ASTC_8x8 },
            };

        private static readonly string[] PhonePlatforms = { "Android", "iPhone" };

        [Serializable]
        private sealed class SpriteOptions
        {
            public string name;
            public float[] pivot;
        }

        /// <summary>Compiles the sample game's content and applies pixel art import settings to its textures.</summary>
        [MenuItem("Flint/Compile Game Content")]
        public static void CompileGame()
        {
            CompileFolder(GameSource, GameTextures, GameBinaries);
            ImportAtlasTextures(GameSource, GameTextures);
        }

        /// <summary>
        /// Imports the atlas textures that were compiled into <paramref name="textureFolder"/>, a folder inside the
        /// project: point filtered, without mip maps, at their full size and uncompressed, except for the phone
        /// platforms of atlases that ask for <c>mobileCompression</c>.
        /// </summary>
        public static void ImportAtlasTextures(string sourceFolder, string textureFolder)
        {
            AssetDatabase.Refresh();
            foreach (var folder in Sorted(Directory.GetDirectories(sourceFolder, "*.atlas")))
            {
                var options = ReadOptions(Path.Combine(folder, "atlas.json"));
                var texture = textureFolder.TrimEnd('/') + "/" + Path.GetFileNameWithoutExtension(folder) + ".png";
                ImportAtlasTexture(texture, Compressions[options.mobileCompression]);
            }
        }

        /// <summary>Compiles only the atlases of a source folder, for previews.</summary>
        public static void CompileAtlases(string sourceFolder, string textureFolder, string binaryFolder)
        {
            if (!Directory.Exists(sourceFolder)) throw new DirectoryNotFoundException($"There is no folder {sourceFolder}.");
            foreach (var folder in Sorted(Directory.GetDirectories(sourceFolder, "*.atlas")))
                CompileAtlas(folder, textureFolder, binaryFolder);
        }

        /// <summary>
        /// Compiles a source folder. Textures go to <paramref name="textureFolder"/>, binaries to
        /// <paramref name="binaryFolder"/>. Files whose content would not change are left untouched.
        /// An atlas folder may contain <c>atlas.json</c> with <c>pixelsPerUnit</c> (default 16), <c>padding</c> (default 2),
        /// <c>maxSize</c> (default 4096), <c>sprites</c>, a list of <c>{ "name": "a", "pivot": [0.5, 0] }</c>, and
        /// <c>mobileCompression</c> (<c>none</c> by default, <c>astc4x4</c>, <c>astc6x6</c> or <c>astc8x8</c>).
        /// </summary>
        public static void CompileFolder(string sourceFolder, string textureFolder, string binaryFolder, ComponentSchema schema = null)
        {
            if (!Directory.Exists(sourceFolder)) throw new DirectoryNotFoundException($"There is no folder {sourceFolder}.");
            schema ??= ContentSchemas.Create();

            CompileAtlases(sourceFolder, textureFolder, binaryFolder);
            CompileFiles(sourceFolder, binaryFolder, "*.scene.json", json => SceneJson.Compile(json, schema));
            CompileFiles(sourceFolder, binaryFolder, "*.anim.json", AnimationJson.Compile);
            CompileFiles(sourceFolder, binaryFolder, "*.font.json", FontJson.Compile);
            CompileFiles(sourceFolder, binaryFolder, "*.tilemap.json", TileMapJson.Compile);
            CompileFiles(sourceFolder, binaryFolder, "*.ui.json", UiJson.Compile);
            CompileFiles(sourceFolder, binaryFolder, "*.fx.json", EffectJson.Compile);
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

        private static string[] Sorted(string[] paths)
        {
            Array.Sort(paths, StringComparer.Ordinal);
            return paths;
        }

        private static void CompileAtlas(string folder, string textureFolder, string binaryFolder)
        {
            var options = ReadOptions(Path.Combine(folder, "atlas.json"));
            var files = Sorted(Directory.GetFiles(folder, "*.png"));
            var names = new string[files.Length];
            var sizes = new int2[files.Length];
            var images = new Color32[files.Length][];
            for (var i = 0; i < files.Length; i++)
            {
                names[i] = Path.GetFileNameWithoutExtension(files[i]);
                images[i] = ReadPng(files[i], out sizes[i]);
            }

            var pivots = new Dictionary<string, float2>(StringComparer.Ordinal);
            foreach (var sprite in options.sprites ?? Array.Empty<SpriteOptions>())
            {
                if (Array.IndexOf(names, sprite.name) < 0)
                    throw new FlintAssetException($"{folder}/atlas.json names '{sprite.name}', but there is no such PNG.");
                if (sprite.pivot == null || sprite.pivot.Length == 0) continue;
                if (sprite.pivot.Length != 2)
                    throw new FlintAssetException($"{folder}/atlas.json: the pivot of '{sprite.name}' needs two numbers.");
                pivots[sprite.name] = new float2(sprite.pivot[0], sprite.pivot[1]);
            }

            if (!AtlasPacker.TryPack(sizes, options.padding, options.maxSize, out var size, out var positions))
                throw new FlintAssetException($"The sprites of {folder} do not fit into {options.maxSize} x {options.maxSize} pixels.");

            var pixels = new Color32[size.x * size.y];
            var sprites = new NamedSprite[files.Length];
            for (var i = 0; i < files.Length; i++)
            {
                Blit(images[i], sizes[i], pixels, size.x, positions[i], options.padding);
                var min = (float2)positions[i] / size;
                var max = (float2)(positions[i] + sizes[i]) / size;
                sprites[i] = new NamedSprite(names[i], new SpriteInfo
                {
                    Uv = new float4(min, max),
                    Size = (float2)sizes[i] / options.pixelsPerUnit,
                    Pivot = pivots.TryGetValue(names[i], out var pivot) ? pivot : new float2(0.5f, 0.5f),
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
            if (options.mobileCompression == null || !Compressions.ContainsKey(options.mobileCompression))
                throw new FlintAssetException($"{path}: mobileCompression must be one of {string.Join(", ", Compressions.Keys)}.");
            return options;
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

        private static void ImportAtlasTexture(string path, TextureImporterFormat? phoneFormat)
        {
            var importer = (TextureImporter)AssetImporter.GetAtPath(path);
            importer.textureType = TextureImporterType.Default;
            importer.filterMode = FilterMode.Point;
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
    }
}
