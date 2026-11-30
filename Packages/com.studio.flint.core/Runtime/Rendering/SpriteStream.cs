using System;
using Unity.Collections;
using Unity.Collections.LowLevel.Unsafe;
using Unity.Mathematics;

namespace Flint.Core
{
    internal struct StreamedSprite
    {
        public Sprite2D Sprite;
        public float2 Position;
    }

    /// <summary>
    /// Sprites that are drawn without being entities, such as text, particles or debug marks. Clear it, add what this
    /// frame shows and pass it to <see cref="SpriteRenderQueue"/>. Within one layer, streamed sprites that are not Y
    /// sorted draw above the component sprites, in the order they were added.
    /// </summary>
    public sealed unsafe class SpriteStream : IDisposable
    {
        private UnsafeList<StreamedSprite>* items;
        private int growthCount;
        private int capacity;

        /// <summary>Preallocates room for <paramref name="capacity"/> sprites.</summary>
        public SpriteStream(int capacity)
        {
            if (capacity < 0) throw new ArgumentOutOfRangeException(nameof(capacity));
            items = UnsafeList<StreamedSprite>.Create(Math.Max(capacity, 1), Allocator.Persistent);
            this.capacity = items->Capacity;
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

        /// <summary>Removes every sprite, keeping the storage.</summary>
        public void Clear()
        {
            ThrowIfDisposed();
            items->Clear();
        }

        /// <inheritdoc />
        public void Dispose()
        {
            if (items == null) return;
            UnsafeList<StreamedSprite>.Destroy(items);
            items = null;
        }

        internal UnsafeList<StreamedSprite>* Items
        {
            get
            {
                ThrowIfDisposed();
                return items;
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
