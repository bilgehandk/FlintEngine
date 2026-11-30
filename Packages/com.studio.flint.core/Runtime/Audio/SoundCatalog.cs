using System;
using System.Collections.Generic;

namespace Flint.Core
{
    /// <summary>Handle of a sound of a <see cref="SoundCatalog"/>. The default value is "no sound".</summary>
    public readonly struct SoundId
    {
        /// <summary>Catalog index plus one.</summary>
        public readonly int Value;

        internal SoundId(int value) => Value = value;
    }

    /// <summary>The sounds a game can play: their names and lengths. The audio data stays with the platform layer.</summary>
    public sealed class SoundCatalog
    {
        private readonly Dictionary<string, SoundId> byName = new Dictionary<string, SoundId>(StringComparer.Ordinal);
        private readonly float[] lengths;

        /// <summary>Creates a catalog; names must be unique and lengths in seconds not negative.</summary>
        public SoundCatalog(IReadOnlyList<string> names, IReadOnlyList<float> lengths)
        {
            if (names == null) throw new ArgumentNullException(nameof(names));
            if (lengths == null) throw new ArgumentNullException(nameof(lengths));
            if (names.Count != lengths.Count) throw new ArgumentException("Every sound needs one name and one length.");
            this.lengths = new float[names.Count];
            for (var i = 0; i < names.Count; i++)
            {
                if (string.IsNullOrEmpty(names[i]) || byName.ContainsKey(names[i]))
                    throw new ArgumentException($"Sound {i} has no name or a name that is taken.", nameof(names));
                if (!(lengths[i] >= 0) || float.IsInfinity(lengths[i]))
                    throw new ArgumentException($"Sound '{names[i]}' has an invalid length.", nameof(lengths));
                byName.Add(names[i], new SoundId(i + 1));
                this.lengths[i] = lengths[i];
            }
        }

        /// <summary>A catalog without sounds.</summary>
        public static SoundCatalog Empty { get; } = new SoundCatalog(Array.Empty<string>(), Array.Empty<float>());

        /// <summary>Number of sounds.</summary>
        public int Count => lengths.Length;

        /// <summary>Length of a sound in seconds, zero for an unknown handle.</summary>
        public float Length(SoundId sound) => (uint)(sound.Value - 1) < (uint)lengths.Length ? lengths[sound.Value - 1] : 0;

        /// <summary>Looks a sound up by name.</summary>
        public bool TryFind(string name, out SoundId sound)
        {
            sound = default;
            return name != null && byName.TryGetValue(name, out sound);
        }

        /// <summary>Looks a sound up by name and throws when it is missing.</summary>
        public SoundId Find(string name) =>
            TryFind(name, out var sound) ? sound : throw new ArgumentException($"There is no sound called '{name}'.", nameof(name));
    }
}
