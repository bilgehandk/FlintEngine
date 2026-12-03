using System;
using System.Collections.Generic;
using Unity.Burst;
using Unity.Collections;
using Unity.Collections.LowLevel.Unsafe;
using Unity.Jobs;
using Unity.Mathematics;
using Unity.Profiling;

namespace Flint.Core
{
    internal struct TileDraw
    {
        public SpriteId Sprite;
        public float2 Scale;
        /// <summary>From the cell's lower left corner to the sprite's pivot.</summary>
        public float2 Offset;
        public int Page;
    }

    /// <summary>A loaded tilemap: it draws its visible tiles and holds the solid tiles for movement.</summary>
    public sealed unsafe class TileLevel : IDisposable
    {
        private static readonly ProfilerMarker Marker = new ProfilerMarker("Flint.TileLevel.Draw");

        // For every cell the number of its picture in the kinds, plus one.
        private UnsafeList<ushort> cells;
        private UnsafeList<TileDraw> kinds;
        /// <summary>The atlas pages the kinds use, each once.</summary>
        private UnsafeList<int> pages;
        private readonly int2 size;
        private readonly float2 origin;
        private readonly float tileSize;
        private readonly short layer;
        /// <summary>The further layers, drawn after this one; null for a level of one.</summary>
        private TileLevel[] above;

        private TileLevel(TileMapAsset asset)
        {
            size = asset.Size;
            origin = asset.Origin;
            tileSize = asset.TileSize;
            layer = asset.Layer;
        }

        /// <summary>The solid tiles, or null for an empty map. Owned by the level.</summary>
        public Tilemap Collision { get; private set; }

        /// <summary>
        /// Builds a level, resolving the sprites of its kinds. Throws <see cref="FlintAssetException"/> before allocating
        /// anything when a sprite is missing.
        /// </summary>
        public static TileLevel Create(TileMapAsset asset, SpriteLibrary library)
        {
            if (asset == null) throw new ArgumentNullException(nameof(asset));
            if (library == null) throw new ArgumentNullException(nameof(library));
            var draws = new List<TileDraw>(asset.Kinds.Count);
            // The number of the first picture of every kind.
            var first = new int[asset.Kinds.Count];
            for (var i = 0; i < first.Length; i++)
            {
                var kind = asset.Kinds[i];
                first[i] = draws.Count;
                for (var variant = 0; variant < (kind.Auto ? 16 : 1); variant++)
                {
                    var id = library.Find(variant == 0 ? kind.Sprite : kind.Sprite + "-" + variant);
                    var info = library.Table.Info(id);
                    Fill(info, asset.TileSize, out var scale, out var offset);
                    draws.Add(new TileDraw { Sprite = id, Scale = scale, Offset = offset, Page = info.Page });
                }
            }

            var level = new TileLevel(asset)
            {
                cells = new UnsafeList<ushort>(math.max(asset.Size.x * asset.Size.y, 1), Allocator.Persistent),
                kinds = new UnsafeList<TileDraw>(math.max(draws.Count, 1), Allocator.Persistent),
                pages = new UnsafeList<int>(4, Allocator.Persistent),
            };
            foreach (var draw in draws)
            {
                level.kinds.Add(draw);
                if (!level.pages.Contains(draw.Page)) level.pages.Add(draw.Page);
            }
            if (asset.Size.x > 0) level.Collision = new Tilemap(asset.Size.x, asset.Size.y, asset.Origin, asset.TileSize);
            for (var y = 0; y < asset.Size.y; y++)
            for (var x = 0; x < asset.Size.x; x++)
            {
                var at = new int2(x, y);
                var kind = asset.KindAt(at);
                if (kind < 0)
                {
                    level.cells.Add(0);
                    continue;
                }

                level.cells.Add((ushort)(first[kind] + (asset.Kinds[kind].Auto ? Neighbours(asset, at, kind) : 0) + 1));
                if (asset.Kinds[kind].Solid) level.Collision.SetSolid(at, true);
            }

            return level;
        }

        /// <summary>
        /// Builds a level of several layers that cover the same ground: same tile size, origin and size. Each is drawn
        /// on its own sorting layer, and a cell is solid when it is on any of them.
        /// </summary>
        public static TileLevel Create(IReadOnlyList<TileMapAsset> layers, SpriteLibrary library)
        {
            if (layers == null) throw new ArgumentNullException(nameof(layers));
            if (layers.Count == 0) throw new ArgumentException("A level needs a layer.", nameof(layers));
            var ground = layers[0] ?? throw new ArgumentException("A layer is missing.", nameof(layers));
            for (var i = 1; i < layers.Count; i++)
            {
                var other = layers[i] ?? throw new ArgumentException("A layer is missing.", nameof(layers));
                if (math.any(other.Size != ground.Size | other.Origin != ground.Origin) || other.TileSize != ground.TileSize)
                    throw new FlintAssetException($"Layer {i} does not cover the same ground as the first: its size, origin or tile size differ.");
            }

            var level = Create(ground, library);
            var rest = new TileLevel[layers.Count - 1];
            try
            {
                for (var i = 0; i < rest.Length; i++) rest[i] = Create(layers[i + 1], library);
            }
            catch
            {
                foreach (var built in rest) built?.Dispose();
                level.Dispose();
                throw;
            }

            level.above = rest;
            foreach (var upper in rest)
                for (var y = 0; y < ground.Size.y; y++)
                for (var x = 0; x < ground.Size.x; x++)
                    if (upper.Collision.IsSolid(new int2(x, y))) level.Collision.SetSolid(new int2(x, y), true);
            return level;
        }

        // Which sides of a cell its kind continues to; beyond the edge of the map every kind goes on.
        private static int Neighbours(TileMapAsset asset, int2 at, int kind)
        {
            bool Same(int2 cell) => math.any(cell < 0 | cell >= asset.Size) || asset.KindAt(cell) == kind;
            return (Same(at + new int2(0, 1)) ? 1 : 0) | (Same(at + new int2(1, 0)) ? 2 : 0)
                 | (Same(at - new int2(0, 1)) ? 4 : 0) | (Same(at - new int2(1, 0)) ? 8 : 0);
        }

        /// <summary>
        /// The scale and pivot offset with which a sprite fills a tile exactly, whatever its own size and pivot are.
        /// The offset leads from the tile's lower left corner to the sprite's position.
        /// </summary>
        public static void Fill(in SpriteInfo sprite, float tileSize, out float2 scale, out float2 offset)
        {
            scale = math.select(1, tileSize / sprite.Size, sprite.Size != 0);
            offset = sprite.Pivot * sprite.Size * scale;
        }

        /// <summary>
        /// Adds the tiles a view shows to a stream, on the map's layer, one atlas page after the other: tiles do not
        /// overlap, so this order costs one draw call per page.
        /// </summary>
        public void Draw(SpriteStream stream, in Rect2D view)
        {
            if (!cells.IsCreated) throw new ObjectDisposedException(nameof(TileLevel));
            if (stream == null) throw new ArgumentNullException(nameof(stream));
            // Also false for views that are not numbers.
            if (!math.all(view.Min < view.Max) || size.x == 0) return;

            var first = (int2)math.clamp(math.floor((view.Min - origin) / tileSize), 0, (float2)size);
            var end = (int2)math.clamp(math.ceil((view.Max - origin) / tileSize), 0, (float2)size);
            using (Marker.Auto())
            {
                new DrawTilesJob
                {
                    Cells = cells.Ptr, Kinds = kinds.Ptr, Width = size.x, First = first, End = end, Origin = origin,
                    TileSize = tileSize, Layer = layer, Output = stream.Items, Pages = pages.Ptr, PageCount = pages.Length,
                }.Run();
            }

            stream.Track();
            if (above == null) return;
            for (var i = 0; i < above.Length; i++) above[i].Draw(stream, view);
        }

        /// <inheritdoc />
        public void Dispose()
        {
            if (!cells.IsCreated) return;
            cells.Dispose();
            kinds.Dispose();
            pages.Dispose();
            Collision?.Dispose();
            Collision = null;
            if (above != null)
                foreach (var upper in above) upper.Dispose();
        }

        [BurstCompile(CompileSynchronously = true)]
        private struct DrawTilesJob : IJob
        {
            [NativeDisableUnsafePtrRestriction] public ushort* Cells;
            [NativeDisableUnsafePtrRestriction] public TileDraw* Kinds;
            public int Width;
            public int2 First;
            public int2 End;
            public float2 Origin;
            public float TileSize;
            public short Layer;
            [NativeDisableUnsafePtrRestriction] public UnsafeList<StreamedSprite>* Output;
            [NativeDisableUnsafePtrRestriction] public int* Pages;
            public int PageCount;

            public void Execute()
            {
                for (var p = 0; p < PageCount; p++)
                for (var y = First.y; y < End.y; y++)
                for (var x = First.x; x < End.x; x++)
                {
                    var cell = Cells[y * Width + x];
                    if (cell == 0) continue;
                    ref var kind = ref Kinds[cell - 1];
                    if (kind.Page != Pages[p]) continue;
                    Output->Add(new StreamedSprite
                    {
                        Sprite = new Sprite2D { Sprite = kind.Sprite, Color = uint.MaxValue, Scale = kind.Scale, Layer = Layer },
                        Position = Origin + new float2(x, y) * TileSize + kind.Offset,
                    });
                }
            }
        }
    }
}
