using System;
using System.Collections.Generic;
using System.Text;
using Flint.Core;

namespace Flint.Studio
{
    /// <summary>
    /// The <c>atlas.json</c> of an atlas folder. Studio edits the four page settings; everything else in the file, such
    /// as pivots, stays as it is.
    /// </summary>
    public sealed class AtlasSettings
    {
        private const string FileName = "atlas.json";
        private const string PixelsKey = "pixelsPerUnit";
        private const string PaddingKey = "padding";
        private const string MaxSizeKey = "maxSize";
        private const string CompressionKey = "mobileCompression";

        private readonly List<KeyValuePair<string, SceneValue>> members = new List<KeyValuePair<string, SceneValue>>();
        private float pixelsPerUnit = 16;
        private int padding = 2;
        private int maxSize = 4096;
        private string compression = "none";

        private AtlasSettings()
        {
        }

        /// <summary>The values <c>mobileCompression</c> may have.</summary>
        public static IReadOnlyList<string> Compressions { get; } =
            Array.AsReadOnly(new[] { "none", "astc4x4", "astc6x6", "astc8x8" });

        /// <summary>Art pixels per world unit.</summary>
        public float PixelsPerUnit
        {
            get => pixelsPerUnit;
            set
            {
                if (!(value > 0) || float.IsInfinity(value)) throw new FlintAssetException($"{PixelsKey} must be positive.");
                pixelsPerUnit = value;
                Write(PixelsKey, SceneValue.Number(value));
            }
        }

        /// <summary>Free pixels around every sprite.</summary>
        public int Padding
        {
            get => padding;
            set
            {
                if (value < 0) throw new FlintAssetException($"{PaddingKey} cannot be negative.");
                padding = value;
                Write(PaddingKey, SceneValue.Number(value));
            }
        }

        /// <summary>Longest side the page may have.</summary>
        public int MaxSize
        {
            get => maxSize;
            set
            {
                if (value < 1) throw new FlintAssetException($"{MaxSizeKey} must be positive.");
                maxSize = value;
                Write(MaxSizeKey, SceneValue.Number(value));
            }
        }

        /// <summary>Texture format of Android and iOS builds.</summary>
        public string MobileCompression
        {
            get => compression;
            set
            {
                BlockSide(value);
                compression = value;
                Write(CompressionKey, SceneValue.Text(value));
            }
        }

        /// <summary>Reads the text of an <c>atlas.json</c>; null or empty means there is none.</summary>
        public static AtlasSettings Parse(string json)
        {
            var settings = new AtlasSettings();
            if (string.IsNullOrWhiteSpace(json)) return settings;
            var root = JsonParser.Parse(json);
            if (root.Kind != JsonKind.Object) throw new FlintAssetException("atlas.json must hold an object.");
            foreach (var member in root.Members)
            {
                var value = SceneValue.From(member.Value);
                settings.members.Add(new KeyValuePair<string, SceneValue>(member.Key, value));
                if (member.Key == CompressionKey)
                {
                    BlockSide(value.AsText());
                    settings.compression = value.AsText();
                    continue;
                }

                if (member.Key != PixelsKey && member.Key != PaddingKey && member.Key != MaxSizeKey) continue;
                if (value.Kind != SceneValueKind.Number) throw new FlintAssetException($"{member.Key} must be a number.");
                var number = value.AsNumber();
                if (member.Key == PixelsKey) settings.PixelsPerUnit = (float)number;
                else if (member.Key == PaddingKey) settings.Padding = (int)number;
                else settings.MaxSize = (int)number;
            }

            return settings;
        }

        /// <summary>Reads the settings of an atlas folder, which may have no file.</summary>
        public static AtlasSettings Load(string folder)
        {
            var file = System.IO.Path.Combine(folder, FileName);
            return Parse(System.IO.File.Exists(file) ? System.IO.File.ReadAllText(file) : null);
        }

        /// <summary>
        /// Writes the file and runs <paramref name="build"/>. When the build refuses the settings, the previous file comes
        /// back, is built again and the refusal is thrown on.
        /// </summary>
        public void Apply(string folder, Action build)
        {
            if (build == null) throw new ArgumentNullException(nameof(build));
            var file = System.IO.Path.Combine(folder, FileName);
            var before = System.IO.File.Exists(file) ? System.IO.File.ReadAllText(file) : null;
            System.IO.File.WriteAllText(file, ToJson());
            try
            {
                build();
            }
            catch (FlintAssetException)
            {
                if (before == null) System.IO.File.Delete(file);
                else System.IO.File.WriteAllText(file, before);
                build();
                throw;
            }
        }

        /// <summary>The file text: one member per line.</summary>
        public string ToJson()
        {
            var json = new StringBuilder("{");
            for (var i = 0; i < members.Count; i++)
            {
                json.Append(i == 0 ? "\n  " : ",\n  ");
                SceneValue.Quote(json, members[i].Key);
                json.Append(": ");
                members[i].Value.Write(json);
            }

            return json.Append("\n}\n").ToString();
        }

        // Pixels along one side of a compression block; one for uncompressed.
        internal static int BlockSide(string format)
        {
            switch (format)
            {
                case "none": return 1;
                case "astc4x4": return 4;
                case "astc6x6": return 6;
                case "astc8x8": return 8;
                default: throw new FlintAssetException($"{CompressionKey} must be one of {string.Join(", ", Compressions)}.");
            }
        }

        private void Write(string key, SceneValue value)
        {
            var member = new KeyValuePair<string, SceneValue>(key, value);
            for (var i = 0; i < members.Count; i++)
            {
                if (members[i].Key != key) continue;
                members[i] = member;
                return;
            }

            members.Add(member);
        }
    }
}
