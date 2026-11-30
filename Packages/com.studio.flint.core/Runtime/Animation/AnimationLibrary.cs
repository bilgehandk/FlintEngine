using System;
using System.Collections.Generic;

namespace Flint.Core
{
    /// <summary>An <see cref="AnimationTable"/> whose clips can be found by name, filled from animation assets.</summary>
    public sealed class AnimationLibrary : IDisposable
    {
        private readonly Dictionary<string, AnimationId> byName = new Dictionary<string, AnimationId>(StringComparer.Ordinal);

        /// <summary>The table for <see cref="AnimateSpritesJob"/>.</summary>
        public AnimationTable Table { get; } = new AnimationTable();

        /// <summary>
        /// Adds every clip of an asset, resolving sprite names. Throws <see cref="FlintAssetException"/> before adding
        /// anything when a name is taken or a sprite is missing.
        /// </summary>
        public void Add(AnimationAsset asset, SpriteLibrary sprites)
        {
            if (asset == null) throw new ArgumentNullException(nameof(asset));
            if (sprites == null) throw new ArgumentNullException(nameof(sprites));

            var resolved = new AnimationFrame[asset.Clips.Count][];
            for (var c = 0; c < resolved.Length; c++)
            {
                var clip = asset.Clips[c];
                if (byName.ContainsKey(clip.Name)) throw new FlintAssetException($"Clip '{clip.Name}' already exists.");
                resolved[c] = new AnimationFrame[clip.Frames.Count];
                for (var f = 0; f < resolved[c].Length; f++)
                    resolved[c][f] = new AnimationFrame(sprites.Find(clip.Frames[f].Sprite), clip.Frames[f].Duration);
            }

            for (var c = 0; c < resolved.Length; c++)
                byName.Add(asset.Clips[c].Name, Table.Add(resolved[c], asset.Clips[c].Loop));
        }

        /// <summary>Looks a clip up by name.</summary>
        public bool TryFind(string name, out AnimationId clip)
        {
            clip = default;
            return name != null && byName.TryGetValue(name, out clip);
        }

        /// <summary>Looks a clip up by name and throws when it is missing.</summary>
        public AnimationId Find(string name) =>
            TryFind(name, out var clip) ? clip : throw new FlintAssetException($"There is no clip called '{name}'.");

        /// <inheritdoc />
        public void Dispose() => Table.Dispose();
    }
}
