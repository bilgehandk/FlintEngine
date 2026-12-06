using System;
using System.Collections.Generic;
using Unity.Collections;
using Unity.Collections.LowLevel.Unsafe;

namespace Flint.Core
{
    /// <summary>A parsed and verified binary scene. It does not depend on any world; <see cref="Bind"/> connects it to one.</summary>
    public sealed class SceneAsset
    {
        private const int MaxComponentSize = 65536;

        private sealed class Block
        {
            public string Key;
            public int Version;
            public int Size;
            public int[] Indices;
            public byte[] Data;
        }

        private readonly Dictionary<string, int> names = new Dictionary<string, int>(StringComparer.Ordinal);
        private string[] sprites;
        private (string Kind, string Name)[] assets = Array.Empty<(string, string)>();
        private Block[] blocks;

        private SceneAsset() { }

        /// <summary>Number of entities.</summary>
        public int EntityCount { get; private set; }

        /// <summary>Parses the binary scene format. Throws <see cref="FlintAssetException"/> for anything malformed.</summary>
        public static SceneAsset Load(byte[] bytes)
        {
            if (bytes == null) throw new ArgumentNullException(nameof(bytes));
            var reader = ContentFormat.Open(bytes, ContentFormat.SceneKind);
            var scene = new SceneAsset { EntityCount = reader.Count("entity", sizeof(ushort)) };
            for (var i = 0; i < scene.EntityCount; i++)
            {
                var name = reader.String();
                if (name.Length == 0) continue;
                if (scene.names.ContainsKey(name)) throw new FlintAssetException($"Entity name '{name}' appears twice.");
                scene.names.Add(name, i);
            }

            scene.sprites = new string[reader.Count("sprite", sizeof(ushort))];
            for (var i = 0; i < scene.sprites.Length; i++) scene.sprites[i] = reader.String();

            scene.blocks = new Block[reader.Count("component", sizeof(ushort) + 3 * sizeof(int))];
            for (var i = 0; i < scene.blocks.Length; i++)
                scene.blocks[i] = ReadBlock(reader, scene.EntityCount, i == 0 ? null : scene.blocks[i - 1].Key);
            if (reader.Remaining > 0) scene.assets = ReadAssets(reader);
            reader.End();
            return scene;
        }

        /// <summary>Parses from native memory, for example a download buffer. The data is copied.</summary>
        public static SceneAsset Load(NativeArray<byte>.ReadOnly bytes)
        {
            var copy = new byte[bytes.Length];
            for (var i = 0; i < copy.Length; i++) copy[i] = bytes[i];
            return Load(copy);
        }

        /// <summary>Index of the entity called <paramref name="name"/>, or -1.</summary>
        public int IndexOf(string name) => name != null && names.TryGetValue(name, out var index) ? index : -1;

        /// <summary>The name of the entity at an index, or null when it has none. Searches the names one by one.</summary>
        public string NameOf(int index)
        {
            foreach (var pair in names)
                if (pair.Value == index) return pair.Key;
            return null;
        }

        /// <summary>
        /// Resolves component types, versions, sprite names, asset names and references against a world, and upgrades old data.
        /// All problems are reported here, before the world is touched.
        /// </summary>
        public SceneTemplate Bind(World world, ComponentSchema schema, SpriteLibrary sprites = null, IAssetNames names = null)
        {
            if (world == null) throw new ArgumentNullException(nameof(world));
            if (schema == null) throw new ArgumentNullException(nameof(schema));
            if (world.IsDisposed) throw new ObjectDisposedException(nameof(World));

            var ids = new SpriteId[this.sprites.Length];
            for (var i = 0; i < ids.Length; i++)
                if (sprites == null || !sprites.TryFind(this.sprites[i], out ids[i]))
                    throw new FlintAssetException($"The scene needs the sprite '{this.sprites[i]}', which is not loaded.");

            var handles = new int[assets.Length];
            for (var i = 0; i < handles.Length; i++)
                if (names == null || !names.TryFind(assets[i].Kind, assets[i].Name, out handles[i]))
                    throw new FlintAssetException($"The scene needs the {assets[i].Kind} '{assets[i].Name}', which is not loaded.");

            var entries = new ComponentEntry[blocks.Length];
            var data = new byte[blocks.Length][];
            for (var i = 0; i < blocks.Length; i++)
            {
                var block = blocks[i];
                var entry = schema.Find(block.Key)
                            ?? throw new FlintAssetException($"The scene contains '{block.Key}', which is not in the schema.");
                entries[i] = entry;
                data[i] = Upgrade(block, entry);
                if (!entry.HasStore(world))
                    throw new FlintAssetException($"{entry.Type.Name} ('{entry.Key}') is not registered in the world.");
                ResolveReferences(entry, data[i], block.Indices.Length, ids, handles);
            }

            var bound = new BoundBlock[blocks.Length];
            for (var i = 0; i < blocks.Length; i++) bound[i] = entries[i].Bind(world, blocks[i].Indices, data[i]);
            var byIndex = new string[EntityCount];
            foreach (var pair in this.names) byIndex[pair.Value] = pair.Key;
            return new SceneTemplate(world, EntityCount, bound, byIndex);
        }

        private static Block ReadBlock(ContentReader reader, int entityCount, string previousKey)
        {
            var block = new Block { Key = reader.String() };
            if (block.Key.Length == 0 || previousKey != null && string.CompareOrdinal(previousKey, block.Key) >= 0)
                throw new FlintAssetException("Component keys must be unique and sorted.");
            block.Version = reader.Int32();
            block.Size = reader.Int32();
            var count = reader.Int32();
            if (block.Version < 1) throw new FlintAssetException($"'{block.Key}' has version {block.Version}.");
            if (block.Size < 1 || block.Size > MaxComponentSize) throw new FlintAssetException($"'{block.Key}' has size {block.Size}.");
            if (count < 1 || count > entityCount || (long)count * (sizeof(int) + block.Size) > reader.Remaining)
                throw new FlintAssetException($"'{block.Key}' has an impossible count {count}.");

            block.Indices = new int[count];
            for (var i = 0; i < count; i++)
            {
                var index = reader.Int32();
                // Increasing order also rules out two components of one type on an entity.
                if (index < 0 || index >= entityCount || i > 0 && index <= block.Indices[i - 1])
                    throw new FlintAssetException($"'{block.Key}' has invalid entity indices.");
                block.Indices[i] = index;
            }

            block.Data = reader.Bytes((long)count * block.Size);
            return block;
        }

        private static byte[] Upgrade(Block block, ComponentEntry entry)
        {
            if (block.Version > entry.Version)
                throw new FlintAssetException(
                    $"'{block.Key}' was saved with version {block.Version}, newer than this build's {entry.Version}.");

            var data = (byte[])block.Data.Clone();
            var size = block.Size;
            for (var version = block.Version; version < entry.Version; version++)
            {
                if (!entry.Migrations.TryGetValue(version, out var migration))
                    throw new FlintAssetException($"'{block.Key}' has no migration from version {version}.");
                if (migration.FromSize != size)
                    throw new FlintAssetException(
                        $"'{block.Key}' version {version} is {size} bytes, but its migration expects {migration.FromSize}.");

                var upgraded = new byte[(long)block.Indices.Length * migration.ToSize];
                var old = new byte[size];
                for (var i = 0; i < block.Indices.Length; i++)
                {
                    Array.Copy(data, i * size, old, 0, size);
                    Array.Copy(migration.Upgrade(old), 0, upgraded, i * migration.ToSize, migration.ToSize);
                }

                data = upgraded;
                size = migration.ToSize;
            }

            if (size != entry.Size)
                throw new FlintAssetException($"'{block.Key}' is {size} bytes in the file, but {entry.Type.Name} is {entry.Size}.");
            return data;
        }

        private static (string Kind, string Name)[] ReadAssets(ContentReader reader)
        {
            var read = new (string Kind, string Name)[reader.Count("asset name", 2 * sizeof(ushort))];
            if (read.Length == 0) throw new FlintAssetException("An empty list of asset names is not written.");
            for (var i = 0; i < read.Length; i++)
            {
                read[i] = (reader.String(), reader.String());
                if (read[i].Kind.Length == 0 || read[i].Name.Length == 0 || i > 0 && string.CompareOrdinal(
                        SceneBuilder.AssetKey(read[i - 1].Kind, read[i - 1].Name), SceneBuilder.AssetKey(read[i].Kind, read[i].Name)) >= 0)
                    throw new FlintAssetException("Asset names must be unique and sorted.");
            }

            return read;
        }

        // Sprite and asset references become handles here; entity references are checked here and patched per instance.
        private unsafe void ResolveReferences(ComponentEntry entry, byte[] data, int count, SpriteId[] ids, int[] handles)
        {
            fixed (byte* start = data)
            {
                for (var i = 0; i < count; i++)
                {
                    var value = start + (long)i * entry.Size;
                    foreach (var offset in entry.SpriteFields)
                    {
                        var stored = UnsafeUtility.ReadArrayElement<SpriteId>(value + offset, 0).Value;
                        if (stored == 0) continue;
                        if ((uint)(stored - 1) >= (uint)ids.Length)
                            throw new FlintAssetException($"'{entry.Key}' refers to sprite {stored}, which the scene does not list.");
                        UnsafeUtility.WriteArrayElement(value + offset, 0, ids[stored - 1]);
                    }

                    foreach (var field in entry.AssetFields)
                    {
                        var stored = UnsafeUtility.ReadArrayElement<int>(value + field.Offset, 0);
                        if (stored == 0) continue;
                        if ((uint)(stored - 1) >= (uint)handles.Length || assets[stored - 1].Kind != field.Kind)
                            throw new FlintAssetException($"'{entry.Key}' refers to {field.Kind} {stored}, which the scene does not list.");
                        UnsafeUtility.WriteArrayElement(value + field.Offset, 0, handles[stored - 1]);
                    }

                    foreach (var offset in entry.EntityFields)
                    {
                        var target = UnsafeUtility.ReadArrayElement<Entity>(value + offset, 0);
                        if (target == Entity.Null) continue;
                        if (target.Generation != SceneBuilder.ReferenceGeneration || (uint)target.Index >= (uint)EntityCount)
                            throw new FlintAssetException($"'{entry.Key}' holds an invalid entity reference.");
                    }
                }
            }
        }
    }
}
