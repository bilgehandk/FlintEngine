using System;
using System.Collections.Generic;
using UnityEngine;

namespace Flint.Host
{
    /// <summary>
    /// Small values that outlive a run, such as a best score or a setting. Writing may touch the disk: call it when
    /// something happens, not every frame.
    /// </summary>
    public interface ISaveStore
    {
        /// <summary>The value saved under <paramref name="key"/>, or <paramref name="fallback"/> when there is none.</summary>
        int Read(string key, int fallback = 0);

        /// <summary>Saves a value, replacing the one already there.</summary>
        void Write(string key, int value);
    }

    /// <summary>A store that forgets when the program ends, for tests and tools.</summary>
    public sealed class MemorySaveStore : ISaveStore
    {
        private readonly Dictionary<string, int> values = new Dictionary<string, int>(StringComparer.Ordinal);

        /// <inheritdoc />
        public int Read(string key, int fallback = 0)
        {
            Require(key);
            return values.TryGetValue(key, out var value) ? value : fallback;
        }

        /// <inheritdoc />
        public void Write(string key, int value)
        {
            Require(key);
            values[key] = value;
        }

        internal static void Require(string key)
        {
            if (string.IsNullOrEmpty(key)) throw new ArgumentException("A saved value needs a key.", nameof(key));
        }
    }

    /// <summary>A store in Unity's player preferences, written to disk at once.</summary>
    public sealed class PlayerPrefsSaveStore : ISaveStore
    {
        /// <inheritdoc />
        public int Read(string key, int fallback = 0)
        {
            MemorySaveStore.Require(key);
            return PlayerPrefs.GetInt(key, fallback);
        }

        /// <inheritdoc />
        public void Write(string key, int value)
        {
            MemorySaveStore.Require(key);
            PlayerPrefs.SetInt(key, value);
            PlayerPrefs.Save();
        }
    }
}
