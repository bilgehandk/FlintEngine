using System;
using Flint.Core;

namespace Flint.Core3D
{
    /// <summary>A material as content: the picture a mesh is covered with, kept as the PNG or JPEG file it came as.</summary>
    public sealed class MaterialAsset
    {
        private readonly byte[] image;

        /// <summary>Creates a material from the bytes of a PNG or JPEG file, which it keeps.</summary>
        public MaterialAsset(byte[] image)
        {
            if (image == null) throw new ArgumentNullException(nameof(image));
            if (!IsPicture(image)) throw new ArgumentException("A material needs a PNG or JPEG picture.", nameof(image));
            this.image = image;
        }

        /// <summary>The picture file.</summary>
        public ReadOnlySpan<byte> Image => image;

        /// <summary>Serializes to the binary material format.</summary>
        public byte[] ToBytes() => ContentFormat.Pack(ContentFormat.MaterialKind, writer =>
        {
            writer.Int32(image.Length);
            writer.Bytes(image);
        });

        /// <summary>Parses the binary material format. Throws <see cref="FlintAssetException"/> for anything malformed.</summary>
        public static MaterialAsset Load(byte[] bytes)
        {
            if (bytes == null) throw new ArgumentNullException(nameof(bytes));
            var reader = ContentFormat.Open(bytes, ContentFormat.MaterialKind);
            var image = reader.Bytes(reader.Count("picture byte", 1));
            reader.End();
            if (!IsPicture(image)) throw new FlintAssetException("The material's picture is neither PNG nor JPEG.");
            return new MaterialAsset(image);
        }

        internal static bool IsPicture(byte[] data) =>
            Starts(data, 0x89, 0x50, 0x4E, 0x47) || Starts(data, 0xFF, 0xD8, 0xFF);

        private static bool Starts(byte[] data, params byte[] with)
        {
            if (data.Length < with.Length) return false;
            for (var i = 0; i < with.Length; i++)
                if (data[i] != with[i]) return false;
            return true;
        }
    }
}
