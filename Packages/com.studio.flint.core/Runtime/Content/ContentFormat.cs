using System;
using System.IO;
using System.Text;

namespace Flint.Core
{
    /// <summary>
    /// The container shared by every binary content file, little endian:
    /// magic "FLNT", container version (u16), kind (u16), payload length (u32), reserved zero (u32),
    /// xxHash3-64 of the payload (u64), payload.
    /// </summary>
    internal static class ContentFormat
    {
        public const int HeaderSize = 24;
        public const ushort Version = 1;
        public const ushort SceneKind = 1;
        public const ushort AtlasKind = 2;
        public const ushort AnimationKind = 3;
        public const ushort FontKind = 4;
        public const ushort TileMapKind = 5;
        /// <summary>Kind of an interface layout file.</summary>
        public const ushort UiKind = 6;
        /// <summary>Kind of a particle effect file.</summary>
        public const ushort EffectKind = 7;
        /// <summary>Kind of a proportional font file.</summary>
        public const ushort GlyphFontKind = 8;
        public const ushort ScreenKind = 9;
        /// <summary>Kind of a saved game.</summary>
        public const ushort SaveKind = 10;
        /// <summary>Kind of a table of texts in several languages.</summary>
        public const ushort TextKind = 11;
        /// <summary>Kind of a file of talks.</summary>
        public const ushort DialogueKind = 12;
        /// <summary>Kind of a data table.</summary>
        public const ushort TableKind = 13;
        /// <summary>Kind of a file of keyframe clips.</summary>
        public const ushort TimelineKind = 14;
        /// <summary>Kind of a mesh file of Flint 3D.</summary>
        public const ushort MeshKind = 15;
        /// <summary>Kind of a material file of Flint 3D.</summary>
        public const ushort MaterialKind = 16;
        /// <summary>Kind of an audio mixer file.</summary>
        public const ushort MixerKind = 17;
        /// <summary>Kind of an input map file.</summary>
        public const ushort InputKind = 18;
        private const uint Magic = 0x544E4C46; // "FLNT"

        public static byte[] Pack(ushort kind, Action<ContentWriter> write)
        {
            using var stream = new MemoryStream();
            using (var writer = new BinaryWriter(stream, Encoding.UTF8, true))
            {
                writer.Write(Magic);
                writer.Write(Version);
                writer.Write(kind);
                writer.Write(0u);
                writer.Write(0u);
                writer.Write(0UL);
                write(new ContentWriter(writer));
            }

            var file = stream.ToArray();
            Seal(file);
            return file;
        }

        /// <summary>Recomputes length and checksum of a container in place.</summary>
        public static void Seal(byte[] file)
        {
            WriteLittleEndian(file, 8, (ulong)(file.Length - HeaderSize), 4);
            WriteLittleEndian(file, 16, Checksum(file), 8);
        }

        /// <summary>The kind a file claims to be, or zero when it is too short to say; <see cref="Open"/> verifies it.</summary>
        public static ushort KindOf(byte[] file) =>
            file.Length < HeaderSize ? (ushort)0 : (ushort)(file[6] | file[7] << 8);

        /// <summary>Verifies the container and returns a reader over the payload.</summary>
        public static ContentReader Open(byte[] file, ushort kind)
        {
            if (file.Length < HeaderSize) throw new FlintAssetException($"{file.Length} bytes are too short for a content file.");
            var header = new ContentReader(file, 0);
            if (header.UInt32() != Magic) throw new FlintAssetException("Not a Flint content file.");
            var version = header.UInt16();
            if (version != Version)
                throw new FlintAssetException($"Container version {version} is not supported; this build reads version {Version}.");
            var actual = header.UInt16();
            if (actual != kind) throw new FlintAssetException($"Expected content of kind {kind}, found kind {actual}.");
            if (header.UInt32() != (uint)(file.Length - HeaderSize)) throw new FlintAssetException("The file is truncated or padded.");
            if (header.UInt32() != 0) throw new FlintAssetException("Reserved header field is not zero.");
            if (header.UInt64() != Checksum(file)) throw new FlintAssetException("Checksum mismatch: the file is corrupted.");
            return new ContentReader(file, HeaderSize);
        }

        private static unsafe ulong Checksum(byte[] file)
        {
            var hasher = new StateHasher();
            fixed (byte* start = file) hasher.Append(start + HeaderSize, file.Length - HeaderSize);
            return hasher.Value;
        }

        private static void WriteLittleEndian(byte[] target, int offset, ulong value, int size)
        {
            for (var i = 0; i < size; i++) target[offset + i] = (byte)(value >> (i * 8));
        }
    }

    internal readonly struct ContentWriter
    {
        private readonly BinaryWriter writer;

        public ContentWriter(BinaryWriter writer) => this.writer = writer;

        public void Int32(int value) => writer.Write(value);
        public void Single(float value) => writer.Write(value);

        public void Float2(Unity.Mathematics.float2 value)
        {
            writer.Write(value.x);
            writer.Write(value.y);
        }

        public void Bytes(byte[] value) => writer.Write(value);

        public void String(string value)
        {
            var bytes = Encoding.UTF8.GetBytes(value);
            if (bytes.Length > ushort.MaxValue) throw new ArgumentException($"A name of {bytes.Length} bytes is too long.");
            writer.Write((ushort)bytes.Length);
            writer.Write(bytes);
        }
    }

    /// <summary>Bounds checked reading; every failure is a <see cref="FlintAssetException"/>.</summary>
    internal sealed class ContentReader
    {
        private static readonly UTF8Encoding StrictUtf8 = new UTF8Encoding(false, true);
        private readonly byte[] data;
        private int position;

        public ContentReader(byte[] data, int position)
        {
            this.data = data;
            this.position = position;
        }

        public int Remaining => data.Length - position;

        public ushort UInt16() => (ushort)Unsigned(2);
        public uint UInt32() => (uint)Unsigned(4);
        public ulong UInt64() => Unsigned(8);
        public int Int32() => unchecked((int)Unsigned(4));

        public float Single()
        {
            var bits = Int32();
            return Unity.Mathematics.math.asfloat(bits);
        }

        /// <summary>A count of items that occupy at least <paramref name="minimumBytes"/> each, so it cannot be absurd.</summary>
        public Unity.Mathematics.float2 Float2() => new Unity.Mathematics.float2(Single(), Single());

        public int Count(string what, int minimumBytes)
        {
            var count = Int32();
            if (count < 0 || (long)count * minimumBytes > Remaining) throw new FlintAssetException($"Impossible {what} count {count}.");
            return count;
        }

        public string String()
        {
            var length = UInt16();
            Require(length);
            try
            {
                var value = StrictUtf8.GetString(data, position, length);
                position += length;
                return value;
            }
            catch (ArgumentException exception)
            {
                throw new FlintAssetException("A name is not valid UTF-8.", exception);
            }
        }

        public byte[] Bytes(long length)
        {
            Require(length);
            var result = new byte[length];
            Array.Copy(data, position, result, 0, (int)length);
            position += (int)length;
            return result;
        }

        public void End()
        {
            if (Remaining != 0) throw new FlintAssetException($"{Remaining} unexpected bytes at the end.");
        }

        private ulong Unsigned(int size)
        {
            Require(size);
            ulong value = 0;
            for (var i = 0; i < size; i++) value |= (ulong)data[position + i] << (i * 8);
            position += size;
            return value;
        }

        private void Require(long length)
        {
            if (length < 0 || length > Remaining) throw new FlintAssetException("Unexpected end of data.");
        }
    }
}
