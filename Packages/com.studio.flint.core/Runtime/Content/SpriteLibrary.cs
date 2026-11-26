using System;
using System.Collections.Generic;

namespace Flint.Core
{
    /// <summary>A <see cref="SpriteTable"/> whose sprites can be found by name, filled from atlases.</summary>
    public sealed class SpriteLibrary : IDisposable
    {
        private readonly Dictionary<string, SpriteId> byName = new Dictionary<string, SpriteId>(StringComparer.Ordinal);
        private readonly List<string> names = new List<string>();

        /// <summary>Creates a library with room for <paramref name="capacity"/> sprites.</summary>
        public SpriteLibrary(int capacity = 64) => Table = new SpriteTable(capacity);

        /// <summary>The table to render with.</summary>
        public SpriteTable Table { get; }
        /// <summary>Number of atlas pages added.</summary>
        public int PageCount { get; private set; }

        /// <summary>Adds one sprite. Its page is taken from <paramref name="info"/>.</summary>
        public SpriteId Add(string name, in SpriteInfo info)
        {
            if (string.IsNullOrEmpty(name)) throw new ArgumentException("A sprite needs a name.", nameof(name));
            if (byName.ContainsKey(name)) throw new ArgumentException($"Sprite '{name}' already exists.", nameof(name));
            var id = Table.Add(info);
            byName.Add(name, id);
            names.Add(name);
            return id;
        }

        /// <summary>
        /// Adds every sprite of an atlas as a new page and returns the page index, which selects the material it is drawn with.
        /// Either all sprites are added or, when a name is taken, none.
        /// </summary>
        public int AddAtlas(SpriteAtlas atlas)
        {
            if (atlas == null) throw new ArgumentNullException(nameof(atlas));
            foreach (var sprite in atlas.Sprites)
                if (byName.ContainsKey(sprite.Name)) throw new FlintAssetException($"Sprite '{sprite.Name}' is in two atlases.");

            var page = PageCount;
            foreach (var sprite in atlas.Sprites)
            {
                var info = sprite.Info;
                info.Page = page;
                Add(sprite.Name, info);
            }

            PageCount++;
            return page;
        }

        /// <summary>Looks a sprite up by name.</summary>
        public bool TryFind(string name, out SpriteId id)
        {
            id = default;
            return name != null && byName.TryGetValue(name, out id);
        }

        /// <summary>Looks a sprite up by name and throws when it is missing.</summary>
        public SpriteId Find(string name) =>
            TryFind(name, out var id) ? id : throw new FlintAssetException($"There is no sprite called '{name}'.");

        /// <summary>Name of a sprite of this library, or null for the default handle and unknown handles.</summary>
        public string NameOf(SpriteId id) => (uint)(id.Value - 1) < (uint)names.Count ? names[id.Value - 1] : null;

        /// <inheritdoc />
        public void Dispose() => Table.Dispose();
    }
}
