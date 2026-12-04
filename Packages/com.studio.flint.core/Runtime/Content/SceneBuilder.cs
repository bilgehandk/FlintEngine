using System;
using System.Collections.Generic;
using Unity.Collections;
using Unity.Collections.LowLevel.Unsafe;

namespace Flint.Core
{
    /// <summary>
    /// Assembles a scene in memory and serializes it. Used by the JSON compiler, tools and save games.
    /// Entities are referred to by their index in the scene.
    /// </summary>
    public sealed class SceneBuilder
    {
        // Marks an entity field that holds a scene index instead of a live handle. Live generations are positive.
        internal const int ReferenceGeneration = -1;

        private readonly ComponentSchema schema;
        private readonly List<string> entityNames = new List<string>();
        private readonly HashSet<string> usedNames = new HashSet<string>(StringComparer.Ordinal);
        private readonly List<string> spriteNames = new List<string>();
        private readonly Dictionary<string, int> spriteIds = new Dictionary<string, int>(StringComparer.Ordinal);
        private readonly List<(string Kind, string Name)> assetNames = new List<(string, string)>();
        private readonly Dictionary<(string, string), int> assetIds = new Dictionary<(string, string), int>();
        private readonly SortedDictionary<string, Block> blocks = new SortedDictionary<string, Block>(StringComparer.Ordinal);

        private sealed class Block
        {
            public ComponentEntry Entry;
            public readonly SortedDictionary<int, byte[]> Values = new SortedDictionary<int, byte[]>();
        }

        /// <summary>Creates an empty scene for the types of <paramref name="schema"/>.</summary>
        public SceneBuilder(ComponentSchema schema) => this.schema = schema ?? throw new ArgumentNullException(nameof(schema));

        /// <summary>Number of entities.</summary>
        public int EntityCount => entityNames.Count;

        /// <summary>Adds an entity and returns its index. Non-empty names must be unique.</summary>
        public int AddEntity(string name = null)
        {
            if (!string.IsNullOrEmpty(name) && !usedNames.Add(name))
                throw new ArgumentException($"Entity name '{name}' is used twice.", nameof(name));
            entityNames.Add(name ?? string.Empty);
            return entityNames.Count - 1;
        }

        /// <summary>The value to store in a component field to refer to entity <paramref name="index"/> of this scene.</summary>
        public Entity Reference(int index)
        {
            RequireEntity(index);
            return new Entity(index, ReferenceGeneration);
        }

        /// <summary>The value to store in a component field to refer to the sprite called <paramref name="name"/>.</summary>
        public SpriteId Sprite(string name)
        {
            if (string.IsNullOrEmpty(name)) throw new ArgumentException("A sprite needs a name.", nameof(name));
            if (!spriteIds.TryGetValue(name, out var id))
            {
                spriteNames.Add(name);
                id = spriteNames.Count;
                spriteIds.Add(name, id);
            }

            return new SpriteId(id);
        }

        /// <summary>
        /// The value to store in a component field to refer to the asset called <paramref name="name"/>, of the kind the
        /// schema declares for <typeparamref name="T"/> with <see cref="ComponentSchema.Reference{T}"/>.
        /// </summary>
        public T Asset<T>(string name) where T : unmanaged
        {
            var kind = schema.FindReference(typeof(T)) ?? throw new FlintAssetException($"{typeof(T).Name} is not a declared asset handle.");
            return (T)kind.Box(Named(kind.Name, name));
        }

        internal ComponentSchema Schema => schema;

        internal int Named(string kind, string name)
        {
            if (string.IsNullOrEmpty(name)) throw new ArgumentException($"A {kind} needs a name.", nameof(name));
            if (!assetIds.TryGetValue((kind, name), out var id))
            {
                assetNames.Add((kind, name));
                id = assetNames.Count;
                assetIds.Add((kind, name), id);
            }

            return id;
        }

        /// <summary>Sets a component of an entity, replacing an earlier value.</summary>
        public SceneBuilder Set<T>(int entity, in T value) where T : unmanaged
        {
            var entry = schema.Find(typeof(T)) ?? throw new FlintAssetException($"{typeof(T).Name} is not in the schema.");
            SetRaw(entity, entry, ComponentEntry.ToArray(value));
            return this;
        }

        internal void SetRaw(int entity, ComponentEntry entry, byte[] value)
        {
            RequireEntity(entity);
            if (!blocks.TryGetValue(entry.Key, out var block))
            {
                block = new Block { Entry = entry };
                blocks.Add(entry.Key, block);
            }

            block.Values[entity] = value;
        }

        /// <summary>Serializes the scene. The same content always yields the same bytes.</summary>
        public byte[] ToBytes()
        {
            // Only referenced sprite names are stored, in sorted order, so call order does not matter.
            var used = new SortedDictionary<string, int>(StringComparer.Ordinal);
            // Asset names likewise, by kind and then name.
            var assets = new SortedDictionary<string, int>(StringComparer.Ordinal);
            foreach (var block in blocks.Values)
                foreach (var value in block.Values.Values)
                    Validate(block.Entry, value, used, assets);
            var stored = new Dictionary<int, int>();
            foreach (var pair in used) stored.Add(pair.Value, stored.Count + 1);
            var storedAssets = new Dictionary<int, int>();
            foreach (var pair in assets) storedAssets.Add(pair.Value, storedAssets.Count + 1);

            return ContentFormat.Pack(ContentFormat.SceneKind, writer =>
            {
                writer.Int32(entityNames.Count);
                foreach (var name in entityNames) writer.String(name);
                writer.Int32(used.Count);
                foreach (var pair in used) writer.String(pair.Key);
                writer.Int32(blocks.Count);
                foreach (var block in blocks.Values)
                {
                    writer.String(block.Entry.Key);
                    writer.Int32(block.Entry.Version);
                    writer.Int32(block.Entry.Size);
                    writer.Int32(block.Values.Count);
                    foreach (var index in block.Values.Keys) writer.Int32(index);
                    foreach (var value in block.Values.Values) writer.Bytes(Renumber(block.Entry, value, stored, storedAssets));
                }

                // Only scenes that name assets have this part, so that others are the bytes they always were.
                if (assets.Count == 0) return;
                writer.Int32(assets.Count);
                foreach (var pair in assets)
                {
                    writer.String(assetNames[pair.Value - 1].Kind);
                    writer.String(assetNames[pair.Value - 1].Name);
                }
            });
        }

        /// <summary>
        /// Captures entities and all their schema components from a world, for example for a save game.
        /// References must point inside <paramref name="entities"/>; sprites are stored by their library name and other
        /// assets by the name <paramref name="names"/> gives them.
        /// Components that are not in the schema are left out.
        /// </summary>
        public static unsafe SceneBuilder Capture(World world, ComponentSchema schema, NativeArray<Entity> entities, SpriteLibrary sprites = null,
            IAssetNames names = null)
        {
            if (world == null) throw new ArgumentNullException(nameof(world));
            var builder = new SceneBuilder(schema);
            var indices = new Dictionary<Entity, int>();
            for (var i = 0; i < entities.Length; i++)
            {
                if (!world.IsAlive(entities[i])) throw new ArgumentException($"{entities[i]} is not alive.", nameof(entities));
                if (indices.ContainsKey(entities[i])) throw new ArgumentException($"{entities[i]} is listed twice.", nameof(entities));
                indices.Add(entities[i], builder.AddEntity());
            }

            foreach (var entry in schema.Entries)
            {
                for (var i = 0; i < entities.Length; i++)
                {
                    if (!entry.TryRead(world, entities[i], out var bytes)) continue;
                    fixed (byte* value = bytes)
                    {
                        foreach (var offset in entry.EntityFields)
                        {
                            var target = UnsafeUtility.ReadArrayElement<Entity>(value + offset, 0);
                            if (target == Entity.Null) continue;
                            if (!indices.TryGetValue(target, out var index))
                                throw new FlintAssetException($"'{entry.Key}' of {entities[i]} refers to {target}, which is not captured.");
                            UnsafeUtility.WriteArrayElement(value + offset, 0, builder.Reference(index));
                        }

                        foreach (var offset in entry.SpriteFields)
                        {
                            var id = UnsafeUtility.ReadArrayElement<SpriteId>(value + offset, 0);
                            if (id.Value == 0) continue;
                            var name = sprites?.NameOf(id)
                                       ?? throw new FlintAssetException($"'{entry.Key}' of {entities[i]} uses a sprite without a known name.");
                            UnsafeUtility.WriteArrayElement(value + offset, 0, builder.Sprite(name));
                        }

                        foreach (var field in entry.AssetFields)
                        {
                            var handle = UnsafeUtility.ReadArrayElement<int>(value + field.Offset, 0);
                            if (handle == 0) continue;
                            var name = names?.NameOf(field.Kind, handle)
                                       ?? throw new FlintAssetException($"'{entry.Key}' of {entities[i]} uses a {field.Kind} without a known name.");
                            UnsafeUtility.WriteArrayElement(value + field.Offset, 0, builder.Named(field.Kind, name));
                        }
                    }

                    builder.SetRaw(i, entry, bytes);
                }
            }

            return builder;
        }

        private unsafe void Validate(ComponentEntry entry, byte[] value, SortedDictionary<string, int> used,
            SortedDictionary<string, int> assets)
        {
            fixed (byte* start = value)
            {
                foreach (var offset in entry.EntityFields)
                {
                    var target = UnsafeUtility.ReadArrayElement<Entity>(start + offset, 0);
                    if (target == Entity.Null) continue;
                    if (target.Generation != ReferenceGeneration || (uint)target.Index >= (uint)entityNames.Count)
                        throw new FlintAssetException($"'{entry.Key}' holds {target}; use SceneBuilder.Reference.");
                }

                foreach (var offset in entry.SpriteFields)
                {
                    var id = UnsafeUtility.ReadArrayElement<SpriteId>(start + offset, 0).Value;
                    if (id == 0) continue;
                    if ((uint)(id - 1) >= (uint)spriteNames.Count)
                        throw new FlintAssetException($"'{entry.Key}' holds an unknown sprite; use SceneBuilder.Sprite.");
                    used[spriteNames[id - 1]] = id;
                }

                foreach (var field in entry.AssetFields)
                {
                    var id = UnsafeUtility.ReadArrayElement<int>(start + field.Offset, 0);
                    if (id == 0) continue;
                    if ((uint)(id - 1) >= (uint)assetNames.Count || assetNames[id - 1].Kind != field.Kind)
                        throw new FlintAssetException($"'{entry.Key}' holds an unknown {field.Kind}; use SceneBuilder.Asset.");
                    assets[AssetKey(field.Kind, assetNames[id - 1].Name)] = id;
                }
            }
        }

        /// <summary>What asset names are sorted by.</summary>
        internal static string AssetKey(string kind, string name) => kind + "\0" + name;

        private static unsafe byte[] Renumber(ComponentEntry entry, byte[] value, Dictionary<int, int> stored,
            Dictionary<int, int> storedAssets)
        {
            var copy = (byte[])value.Clone();
            fixed (byte* start = copy)
            {
                foreach (var offset in entry.SpriteFields)
                {
                    var id = UnsafeUtility.ReadArrayElement<SpriteId>(start + offset, 0).Value;
                    if (id != 0) UnsafeUtility.WriteArrayElement(start + offset, 0, new SpriteId(stored[id]));
                }

                foreach (var field in entry.AssetFields)
                {
                    var id = UnsafeUtility.ReadArrayElement<int>(start + field.Offset, 0);
                    if (id != 0) UnsafeUtility.WriteArrayElement(start + field.Offset, 0, storedAssets[id]);
                }
            }

            return copy;
        }

        private void RequireEntity(int index)
        {
            if ((uint)index >= (uint)entityNames.Count) throw new ArgumentOutOfRangeException(nameof(index));
        }
    }
}
