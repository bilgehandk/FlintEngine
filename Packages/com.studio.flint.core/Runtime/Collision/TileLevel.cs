using System;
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

        private UnsafeList<byte> cells;
        private UnsafeList<TileDraw> kinds;
        /// <summary>The atlas pages the kinds use, each once.</summary>
        private UnsafeList<int> pages;
        private readonly int2 size;
        private readonly float2 origin;
        private readonly float tileSize;
        private readonly short layer;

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
            var draws = new TileDraw[asset.Kinds.Count];
            for (var i = 0; i < draws.Length; i++)
            {
                var id = library.Find(asset.Kinds[i].Sprite);
                var info = library.Table.Info(id);
                Fill(info, asset.TileSize, out var scale, out var offset);
                draws[i] = new TileDraw { Sprite = id, Scale = scale, Offset = offset, Page = info.Page };
            }

            var level = new TileLevel(asset)
            {
                cells = new UnsafeList<byte>(math.max(asset.Size.x * asset.Size.y, 1), Allocator.Persistent),
                kinds = new UnsafeList<TileDraw>(math.max(draws.Length, 1), Allocator.Persistent),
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
                var kind = asset.KindAt(new int2(x, y));
                level.cells.Add((byte)(kind + 1));
                if (kind >= 0 && asset.Kinds[kind].Solid) level.Collision.SetSolid(new int2(x, y), true);
            }

            return level;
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
        }

        [BurstCompile(CompileSynchronously = true)]
        private struct DrawTilesJob : IJob
        {
            [NativeDisableUnsafePtrRestriction] public byte* Cells;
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
