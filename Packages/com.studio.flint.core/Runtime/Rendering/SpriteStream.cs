using System;
using Unity.Collections;
using Unity.Collections.LowLevel.Unsafe;
using Unity.Jobs;
using Unity.Mathematics;

namespace Flint.Core
{
    internal struct StreamedSprite
    {
        public Sprite2D Sprite;
        public float2 Position;
        /// <summary>One more than the index of the part that is drawn, zero for the whole sprite.</summary>
        public int Part;
    }

    /// <summary>
    /// Sprites that are drawn without being entities, such as text, particles or debug marks. Clear it, add what this
    /// frame shows and pass it to <see cref="SpriteRenderQueue"/>. Within one layer, streamed sprites that are not Y
    /// sorted draw above the component sprites, in the order they were added.
    /// </summary>
    public sealed unsafe class SpriteStream : IDisposable
    {
        private UnsafeList<StreamedSprite>* items;
        // Parts of sprites as (left, bottom, right, top) fractions of the picture.
        private UnsafeList<float4>* parts;
        private int growthCount;
        private int capacity;

        /// <summary>Preallocates room for <paramref name="capacity"/> sprites.</summary>
        public SpriteStream(int capacity)
        {
            if (capacity < 0) throw new ArgumentOutOfRangeException(nameof(capacity));
            items = UnsafeList<StreamedSprite>.Create(Math.Max(capacity, 1), Allocator.Persistent);
            this.capacity = items->Capacity;
            parts = UnsafeList<float4>.Create(16, Allocator.Persistent);
        }

        /// <summary>Number of sprites.</summary>
        public int Count => items == null ? 0 : items->Length;

        /// <summary>How many times storage had to grow beyond its preallocation.</summary>
        public int GrowthCount
        {
            get
            {
                Track();
                return growthCount;
            }
        }

        /// <summary>Adds a sprite centered on its pivot at <paramref name="position"/>.</summary>
        public void Add(in Sprite2D sprite, float2 position)
        {
            ThrowIfDisposed();
            items->Add(new StreamedSprite { Sprite = sprite, Position = position });
            Track();
        }

        /// <summary>
        /// Like <see cref="Add"/>, but draws only a part of the sprite, where that part would lie.
        /// <paramref name="part"/> is (left, bottom, right, top) as fractions of the picture; what is outside the picture is
        /// left out, and an empty part adds nothing.
        /// </summary>
        public void AddPart(in Sprite2D sprite, float2 position, float4 part)
        {
            ThrowIfDisposed();
            part = new float4(math.max(part.xy, 0), math.min(part.zw, 1));
            if (!math.all(part.zw > part.xy)) return;
            parts->Add(part);
            items->Add(new StreamedSprite { Sprite = sprite, Position = position, Part = parts->Length });
            Track();
        }

        /// <summary>
        /// Cuts every sprite from index <paramref name="first"/> on to a rectangle of the world: what sticks out is trimmed
        /// and what lies outside is removed. A turned sprite cannot be trimmed; it stays whole while its center is inside.
        /// <paramref name="sprites"/> is the table the sprites come from. Takes no extra draw call.
        /// </summary>
        public void Clip(int first, in Rect2D rect, SpriteTable sprites)
        {
            ThrowIfDisposed();
            if (sprites == null) throw new ArgumentNullException(nameof(sprites));
            if ((uint)first > (uint)items->Length) throw new ArgumentOutOfRangeException(nameof(first));
            var area = rect;
            new ClipSpritesJob
            {
                Items = items, Parts = parts, First = first, Area = area, Table = sprites.Pointer, TableCount = sprites.Count,
            }.Run();
            Track();
        }

        // For what comes and goes: moves the sprites from an index on after they were laid out.
        internal void Move(int first, float2 pivot, float scale, float2 offset, float alpha)
        {
            ThrowIfDisposed();
            new MoveSpritesJob { Items = items, First = first, Pivot = pivot, Scale = scale, Offset = offset, Alpha = alpha }.Run();
        }

        /// <summary>Removes every sprite, keeping the storage.</summary>
        public void Clear()
        {
            ThrowIfDisposed();
            items->Clear();
            parts->Clear();
        }

        /// <inheritdoc />
        public void Dispose()
        {
            if (items == null) return;
            UnsafeList<StreamedSprite>.Destroy(items);
            UnsafeList<float4>.Destroy(parts);
            items = null;
            parts = null;
        }

        internal UnsafeList<StreamedSprite>* Items
        {
            get
            {
                ThrowIfDisposed();
                return items;
            }
        }

        internal float4* Parts
        {
            get
            {
                ThrowIfDisposed();
                return parts->Ptr;
            }
        }

        internal UnsafeList<float4>* PartList
        {
            get
            {
                ThrowIfDisposed();
                return parts;
            }
        }

        // Jobs may have added to the list directly.
        internal void Track()
        {
            if (items == null || items->Capacity == capacity) return;
            capacity = items->Capacity;
            growthCount++;
        }

        private void ThrowIfDisposed()
        {
            if (items == null) throw new ObjectDisposedException(nameof(SpriteStream));
        }
    }
}
