using System;
using System.Collections.Generic;
using System.IO;
using Flint.Core;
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

    /// <summary>
    /// Whole files that outlive a run, for saves of more than a few numbers; <see cref="SaveFiles"/> puts a
    /// <see cref="Flint.Core.SaveData"/> in one. Names are plain file names. Writing a file keeps what it held before
    /// under the name with <c>.bak</c> added.
    /// </summary>
    public interface ISaveFiles
    {
        /// <summary>The contents of a file, or null when there is none.</summary>
        byte[] ReadFile(string name);

        /// <summary>Replaces the contents of a file.</summary>
        void WriteFile(string name, byte[] bytes);
    }

    /// <summary>Saved games in a store that keeps files.</summary>
    public static class SaveFiles
    {
        internal const string Backup = ".bak";
        internal const string NoFiles = "This save store keeps numbers only; saved games need one that implements ISaveFiles.";

        /// <summary>
        /// The saved game of this name. A damaged file gives the one before it, which is then written back; with nothing
        /// readable the game starts with empty data.
        /// </summary>
        public static SaveData LoadData(this ISaveStore store, string name)
        {
            var files = Of(store);
            var data = TryLoad(files.ReadFile(name));
            if (data != null) return data;
            var before = files.ReadFile(name + Backup);
            data = TryLoad(before);
            if (data == null) return new SaveData();
            files.WriteFile(name, before);
            return data;
        }

        /// <summary>Saves a game under this name.</summary>
        public static void StoreData(this ISaveStore store, string name, SaveData data) =>
            Of(store).WriteFile(name, (data ?? throw new ArgumentNullException(nameof(data))).ToBytes());

        internal static string CheckName(string name) =>
            name != null && name.IndexOf('/') < 0
                ? StreamingAssetProvider.CheckPath(name)
                : throw new ArgumentException($"'{name}' is not a file name.", nameof(name));

        private static ISaveFiles Of(ISaveStore store)
        {
            if (store == null) throw new ArgumentNullException(nameof(store));
            return store as ISaveFiles ?? throw new InvalidOperationException(NoFiles);
        }

        private static SaveData TryLoad(byte[] bytes)
        {
            if (bytes == null) return null;
            try
            {
                return SaveData.Load(bytes);
            }
            catch (FlintAssetException)
            {
                return null;
            }
        }
    }

    /// <summary>A store that forgets when the program ends, for tests and tools.</summary>
    public sealed class MemorySaveStore : ISaveStore, ISaveFiles
    {
        private readonly Dictionary<string, byte[]> files = new Dictionary<string, byte[]>(StringComparer.Ordinal);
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

        /// <inheritdoc />
        public byte[] ReadFile(string name) =>
            files.TryGetValue(SaveFiles.CheckName(name), out var bytes) ? (byte[])bytes.Clone() : null;

        /// <inheritdoc />
        public void WriteFile(string name, byte[] bytes)
        {
            SaveFiles.CheckName(name);
            if (bytes == null) throw new ArgumentNullException(nameof(bytes));
            if (files.TryGetValue(name, out var before)) files[name + SaveFiles.Backup] = before;
            files[name] = (byte[])bytes.Clone();
        }

        internal static void Require(string key)
        {
            if (string.IsNullOrEmpty(key)) throw new ArgumentException("A saved value needs a key.", nameof(key));
        }
    }

    /// <summary>Numbers in Unity's player preferences and files in the persistent data folder, written to disk at once.</summary>
    public sealed class PlayerPrefsSaveStore : ISaveStore, ISaveFiles
    {
        private string folder;

        /// <summary>Keeps files in <paramref name="folder"/>; by default in <c>Flint</c> below the persistent data path.</summary>
        public PlayerPrefsSaveStore(string folder = null) => this.folder = folder;

        // Asked for late: Unity does not answer while a game object is being deserialized.
        private string Folder => folder ??= Path.Combine(Application.persistentDataPath, "Flint");

        /// <inheritdoc />
        public byte[] ReadFile(string name)
        {
            var path = Path.Combine(Folder, SaveFiles.CheckName(name));
            return File.Exists(path) ? File.ReadAllBytes(path) : null;
        }

        /// <inheritdoc />
        public void WriteFile(string name, byte[] bytes)
        {
            var path = Path.Combine(Folder, SaveFiles.CheckName(name));
            if (bytes == null) throw new ArgumentNullException(nameof(bytes));
            Directory.CreateDirectory(Folder);
            // Written aside first, so that a run cut off in the middle leaves the old file whole.
            var fresh = path + ".tmp";
            File.WriteAllBytes(fresh, bytes);
            if (File.Exists(path)) File.Replace(fresh, path, path + SaveFiles.Backup);
            else File.Move(fresh, path);
        }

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
