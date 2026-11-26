using System;
using Unity.Collections;
using Unity.Collections.LowLevel.Unsafe;

namespace Flint.Core
{
    /// <summary>Owns the sprite definitions that components refer to by <see cref="SpriteId"/>.</summary>
    public sealed unsafe class SpriteTable : IDisposable
    {
        private UnsafeList<SpriteInfo> sprites;

        /// <summary>Preallocates room for <paramref name="capacity"/> sprites.</summary>
        public SpriteTable(int capacity) => sprites = new UnsafeList<SpriteInfo>(capacity, Allocator.Persistent);

        /// <summary>Number of sprites.</summary>
        public int Count => sprites.Length;

        /// <summary>Adds a sprite and returns its handle.</summary>
        public SpriteId Add(in SpriteInfo info)
        {
            if (!sprites.IsCreated) throw new ObjectDisposedException(nameof(SpriteTable));
            sprites.Add(info);
            return new SpriteId(sprites.Length);
        }

        internal SpriteInfo* Pointer => sprites.Ptr;

        /// <inheritdoc />
        public void Dispose()
        {
            if (sprites.IsCreated) sprites.Dispose();
        }
    }
}
