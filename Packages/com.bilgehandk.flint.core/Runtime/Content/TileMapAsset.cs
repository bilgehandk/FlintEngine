using System;
using System.Collections.Generic;
using Unity.Mathematics;

namespace Flint.Core
{
    /// <summary>One kind of tile of a tilemap.</summary>
    public readonly struct TileKind
    {
        /// <summary>Name of the sprite that fills the tile.</summary>
        public readonly string Sprite;
        /// <summary>Whether bodies are stopped by it.</summary>
        public readonly bool Solid;

        /// <summary>
        /// Whether the picture depends on the neighbours of the same kind: the sprite itself stands alone, and
        /// <c>name-1</c> to <c>name-15</c> continue to the sides whose numbers add up: 1 up, 2 right, 4 down, 8 left.
        /// </summary>
        public readonly bool Auto;

        /// <summary>Creates a kind.</summary>
        public TileKind(string sprite, bool solid, bool auto = false)
        {
            Sprite = sprite;
            Solid = solid;
            Auto = auto;
        }
    }

    /// <summary>A layer of tiles as content: which kind is in every cell. Turn it into a <see cref="TileLevel"/>.</summary>
    public sealed class TileMapAsset
    {
        /// <summary>Most kinds a map can have.</summary>
        public const int MaxKinds = 62;
        /// <summary>Longest side in tiles.</summary>
        public const int MaxSide = 4096;
        /// <summary>Most cells of a map.</summary>
        public const int MaxCells = 4 * 1024 * 1024;

        private readonly TileKind[] kinds;
        private readonly byte[] cells;

        /// <summary>
        /// Creates a map. <paramref name="cells"/> lists the rows from the bottom up; zero is empty and any other value
        /// is a kind index plus one. <paramref name="origin"/> is the lower left corner in world units.
        /// </summary>
        public TileMapAsset(float tileSize, float2 origin, short layer, IReadOnlyList<TileKind> kinds, int2 size, byte[] cells)
        {
            if (!(tileSize > 0) || float.IsInfinity(tileSize)) throw new ArgumentException("The tile size must be positive.", nameof(tileSize));
            if (!math.all(math.isfinite(origin))) throw new ArgumentException("The origin must be finite.", nameof(origin));
            if (kinds == null || kinds.Count > MaxKinds) throw new ArgumentException($"A map has at most {MaxKinds} kinds.", nameof(kinds));
            var empty = math.all(size == 0);
            if (!empty && (math.any(size < 1 | size > MaxSide) || (long)size.x * size.y > MaxCells))
                throw new ArgumentException($"A map of {size.x} x {size.y} tiles is not supported.", nameof(size));
            if (cells == null || cells.Length != size.x * size.y) throw new ArgumentException("There must be one value per cell.", nameof(cells));

            this.kinds = new TileKind[kinds.Count];
            for (var i = 0; i < kinds.Count; i++)
            {
                if (string.IsNullOrEmpty(kinds[i].Sprite)) throw new ArgumentException($"Kind {i} has no sprite.", nameof(kinds));
                this.kinds[i] = kinds[i];
            }

            foreach (var cell in cells)
                if (cell > this.kinds.Length) throw new ArgumentException($"A cell refers to kind {cell - 1}, which does not exist.", nameof(cells));

            TileSize = tileSize;
            Origin = origin;
            Layer = layer;
            Size = size;
            this.cells = (byte[])cells.Clone();
        }

        /// <summary>Side of a tile in world units.</summary>
        public float TileSize { get; }
        /// <summary>World position of the lower left corner.</summary>
        public float2 Origin { get; }
        /// <summary>Sorting layer the tiles are drawn on.</summary>
        public short Layer { get; }
        /// <summary>Width and height in tiles.</summary>
        public int2 Size { get; }
        /// <summary>The kinds of tile.</summary>
        public IReadOnlyList<TileKind> Kinds => kinds;

        /// <summary>The kind index in a cell, or -1 for empty cells and cells outside the map.</summary>
        public int KindAt(int2 cell) => math.all(cell >= 0 & cell < Size) ? cells[cell.y * Size.x + cell.x] - 1 : -1;

        /// <summary>Serializes to the binary tilemap format.</summary>
        public byte[] ToBytes() => ContentFormat.Pack(ContentFormat.TileMapKind, writer =>
        {
            writer.Single(TileSize);
            writer.Single(Origin.x);
            writer.Single(Origin.y);
            writer.Int32(Layer);
            writer.Int32(kinds.Length);
            foreach (var kind in kinds)
            {
                writer.String(kind.Sprite);
                writer.Int32((kind.Solid ? 1 : 0) | (kind.Auto ? 2 : 0));
            }

            writer.Int32(Size.x);
            writer.Int32(Size.y);
            writer.Bytes(cells);
        });

        /// <summary>Reads the binary tilemap format. Throws <see cref="FlintAssetException"/> for anything malformed.</summary>
        public static TileMapAsset Load(byte[] bytes)
        {
            if (bytes == null) throw new ArgumentNullException(nameof(bytes));
            var reader = ContentFormat.Open(bytes, ContentFormat.TileMapKind);
            var tileSize = reader.Single();
            var origin = new float2(reader.Single(), reader.Single());
            var layer = reader.Int32();
            if (layer < short.MinValue || layer > short.MaxValue) throw new FlintAssetException($"Layer {layer} is out of range.");
            var kinds = new TileKind[reader.Count("tile kind", 2 + sizeof(int))];
            for (var i = 0; i < kinds.Length; i++)
            {
                var sprite = reader.String();
                var flags = reader.Int32();
                if (flags < 0 || flags > 3) throw new FlintAssetException($"Tile kind {i} has unknown flags {flags}.");
                kinds[i] = new TileKind(sprite, (flags & 1) != 0, (flags & 2) != 0);
            }

            var size = new int2(reader.Int32(), reader.Int32());
            if (math.any(size < 0 | size > MaxSide) || (long)size.x * size.y > MaxCells)
                throw new FlintAssetException($"A map of {size.x} x {size.y} tiles is not supported.");
            var cells = reader.Bytes((long)size.x * size.y);
            reader.End();
            try
            {
                return new TileMapAsset(tileSize, origin, (short)layer, kinds, size, cells);
            }
            catch (ArgumentException exception)
            {
                throw new FlintAssetException(exception.Message, exception);
            }
        }
    }
}
