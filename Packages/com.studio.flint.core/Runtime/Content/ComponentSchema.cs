using System;
using System.Collections.Generic;
using System.Reflection;
using Unity.Collections.LowLevel.Unsafe;
using Unity.Mathematics;

namespace Flint.Core
{
    /// <summary>
    /// The component types content may contain: a stable key and a version per type, plus upgrades from older versions.
    /// Keys, not C# type names, are stored in files, so types can be renamed.
    /// </summary>
    public sealed class ComponentSchema
    {
        private readonly List<ComponentEntry> entries = new List<ComponentEntry>();

        /// <summary>Number of registered component types.</summary>
        public int Count => entries.Count;

        internal IReadOnlyList<ComponentEntry> Entries => entries;

        /// <summary>
        /// Registers a component type. <paramref name="defaults"/> fills fields that JSON content leaves out.
        /// Fields of type <see cref="Entity"/> and <see cref="SpriteId"/> are stored as references and resolved at load.
        /// </summary>
        public ComponentSchema Add<T>(string key, int version = 1, T defaults = default) where T : unmanaged
        {
            if (string.IsNullOrEmpty(key)) throw new ArgumentException("A component needs a key.", nameof(key));
            if (version < 1) throw new ArgumentOutOfRangeException(nameof(version));
            if (Find(key) != null) throw new ArgumentException($"Key '{key}' is already registered.", nameof(key));
            if (Find(typeof(T)) != null) throw new ArgumentException($"{typeof(T).Name} is already registered.");
            if (ComponentLayout.HasPadding(typeof(T))) throw new ArgumentException($"{typeof(T).Name} has padding bytes.");
            entries.Add(new ComponentEntry<T>(key, version, defaults));
            return this;
        }

        /// <summary>Converts components of <paramref name="key"/> stored with version <paramref name="fromVersion"/> to the next version.</summary>
        public unsafe ComponentSchema Migrate<TFrom, TTo>(string key, int fromVersion, Func<TFrom, TTo> upgrade)
            where TFrom : unmanaged where TTo : unmanaged
        {
            var entry = Find(key) ?? throw new ArgumentException($"Key '{key}' is not registered.", nameof(key));
            if (upgrade == null) throw new ArgumentNullException(nameof(upgrade));
            if (fromVersion < 1 || fromVersion >= entry.Version) throw new ArgumentOutOfRangeException(nameof(fromVersion));
            if (entry.Migrations.ContainsKey(fromVersion))
                throw new ArgumentException($"'{key}' already has a migration from version {fromVersion}.");

            entry.Migrations.Add(fromVersion, new Migration(sizeof(TFrom), sizeof(TTo), source =>
            {
                TFrom old;
                fixed (byte* from = source) UnsafeUtility.MemCpy(&old, from, sizeof(TFrom));
                return ComponentEntry.ToArray(upgrade(old));
            }));
            return this;
        }

        /// <summary>
        /// A schema with the engine components under the keys flint.position, flint.previous-position, flint.velocity,
        /// flint.sprite, flint.collider, flint.tile-body, flint.tween, flint.persistent, flint.tilt, flint.back, flint.child, flint.sliced,
        /// flint.mask and flint.masked. Sprites default to white at scale one, slices and masks to a size of one, colliders to layer 1 colliding with every layer.
        /// </summary>
        public static ComponentSchema CreateStandard() => new ComponentSchema()
            .Add<Position2D>("flint.position")
            .Add<PreviousPosition2D>("flint.previous-position")
            .Add<Velocity2D>("flint.velocity")
            .Add("flint.sprite", defaults: new Sprite2D { Color = uint.MaxValue, Scale = new float2(1, 1) })
            .Add("flint.collider", defaults: Collider2D.Box(0))
            .Add<TileBody2D>("flint.tile-body")
            .Add("flint.tween", defaults: new Tween2D { Duration = 1 })
            .Add("flint.persistent", defaults: default(Persistent2D))
            .Add<Tilt2D>("flint.tilt")
            .Add<Back2D>("flint.back")
            .Add("flint.child", defaults: Child2D.Of(Entity.Null, 0))
            .Add("flint.sliced", defaults: new Sliced2D { Size = new float2(1, 1) })
            .Add("flint.mask", defaults: new Mask2D { Size = new float2(1, 1) })
            .Add<Masked2D>("flint.masked");

        /// <summary>
        /// Registers a store of <paramref name="capacity"/> components in <paramref name="world"/> for every type of
        /// the schema that has none yet, so that any content of this schema can be loaded.
        /// </summary>
        public void RegisterStores(World world, int capacity)
        {
            if (world == null) throw new ArgumentNullException(nameof(world));
            if (capacity < 0) throw new ArgumentOutOfRangeException(nameof(capacity));
            foreach (var entry in entries)
                if (!entry.HasStore(world)) entry.Register(world, capacity);
        }

        internal ComponentEntry Find(string key)
        {
            for (var i = 0; i < entries.Count; i++)
                if (string.Equals(entries[i].Key, key, StringComparison.Ordinal)) return entries[i];
            return null;
        }

        internal ComponentEntry Find(Type type)
        {
            for (var i = 0; i < entries.Count; i++)
                if (entries[i].Type == type) return entries[i];
            return null;
        }
    }

    internal sealed class Migration
    {
        public readonly int FromSize;
        public readonly int ToSize;
        public readonly Func<byte[], byte[]> Upgrade;

        public Migration(int fromSize, int toSize, Func<byte[], byte[]> upgrade)
        {
            FromSize = fromSize;
            ToSize = toSize;
            Upgrade = upgrade;
        }
    }

    /// <summary>Type erased knowledge about one schema component.</summary>
    internal abstract class ComponentEntry
    {
        public readonly string Key;
        public readonly int Version;
        public readonly Type Type;
        public readonly int Size;
        /// <summary>Byte offsets of the entity references inside the component.</summary>
        public readonly int[] EntityFields;
        /// <summary>Byte offsets of the sprite references inside the component.</summary>
        public readonly int[] SpriteFields;
        public readonly Dictionary<int, Migration> Migrations = new Dictionary<int, Migration>();

        protected ComponentEntry(string key, int version, Type type, int size)
        {
            Key = key;
            Version = version;
            Type = type;
            Size = size;
            var entities = new List<int>();
            var sprites = new List<int>();
            FindReferences(type, 0, entities, sprites);
            EntityFields = entities.ToArray();
            SpriteFields = sprites.ToArray();
        }

        /// <summary>A boxed copy of the default value, for field by field construction.</summary>
        public abstract object CreateDefault();
        /// <summary>The raw bytes of a boxed component.</summary>
        public abstract byte[] Unbox(object boxed);
        public abstract bool HasStore(World world);
        public abstract void Register(World world, int capacity);
        public abstract bool TryRead(World world, Entity entity, out byte[] bytes);
        public abstract BoundBlock Bind(World world, int[] indices, byte[] data);

        public static unsafe byte[] ToArray<T>(T value) where T : unmanaged
        {
            var bytes = new byte[sizeof(T)];
            fixed (byte* target = bytes) UnsafeUtility.MemCpy(target, &value, sizeof(T));
            return bytes;
        }

        private static void FindReferences(Type type, int offset, List<int> entities, List<int> sprites)
        {
            if (type == typeof(Entity)) entities.Add(offset);
            else if (type == typeof(SpriteId)) sprites.Add(offset);
            // A raw handle would mean something else in another session, and scenes cannot name clips yet.
            else if (type == typeof(AnimationId))
                throw new ArgumentException($"Content cannot refer to animation clips; add {nameof(SpriteAnimation2D)} from code.");
            else if (type.IsValueType && !type.IsPrimitive && !type.IsEnum)
                foreach (var field in type.GetFields(BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic))
                    FindReferences(field.FieldType, offset + UnsafeUtility.GetFieldOffset(field), entities, sprites);
        }
    }

    internal sealed unsafe class ComponentEntry<T> : ComponentEntry where T : unmanaged
    {
        private readonly T defaults;

        public ComponentEntry(string key, int version, T defaults) : base(key, version, typeof(T), sizeof(T)) =>
            this.defaults = defaults;

        public override object CreateDefault() => defaults;
        public override byte[] Unbox(object boxed) => ToArray((T)boxed);
        public override bool HasStore(World world) => world.Find<T>() != null;
        public override void Register(World world, int capacity) => world.Register<T>(capacity);

        public override bool TryRead(World world, Entity entity, out byte[] bytes)
        {
            var store = world.Find<T>();
            var value = default(T);
            var found = store != null && store.TryGet(entity, out value);
            bytes = found ? ToArray(value) : null;
            return found;
        }

        public override BoundBlock Bind(World world, int[] indices, byte[] data) =>
            new BoundBlock<T>(world.Find<T>(), EntityFields, indices, data);
    }
}
