using System;
using System.Collections.Generic;
using Unity.Collections;
using Unity.Collections.LowLevel.Unsafe;
using Unity.Jobs;
using Unity.Mathematics;
using Unity.Profiling;

namespace Flint.Core
{
    /// <summary>
    /// A fixed number of particles that are not entities: they are born from effects, moved by <see cref="Update"/> and
    /// drawn into a <see cref="SpriteStream"/>. They are for the eyes only; run them with the frame time, in
    /// <c>Render</c>, and keep game rules out of them. Nothing is allocated after the effects are added.
    /// </summary>
    public sealed unsafe class ParticlePool : IDisposable
    {
        private static readonly ProfilerMarker Marker = new ProfilerMarker("Flint.Particles");

        private readonly Dictionary<string, EffectId> byName = new Dictionary<string, EffectId>(StringComparer.Ordinal);
        private UnsafeList<Effect2D> effects;
        private Particle* particles;
        private FlintRandom* random;
        private int* count;

        /// <summary>Room for <paramref name="capacity"/> living particles; the seed decides their random values.</summary>
        public ParticlePool(int capacity, ulong seed = 1)
        {
            if (capacity < 1) throw new ArgumentOutOfRangeException(nameof(capacity));
            Capacity = capacity;
            effects = new UnsafeList<Effect2D>(8, Allocator.Persistent);
            particles = (Particle*)UnsafeUtility.Malloc((long)sizeof(Particle) * capacity, UnsafeUtility.AlignOf<Particle>(), Allocator.Persistent);
            random = (FlintRandom*)UnsafeUtility.Malloc(sizeof(FlintRandom), UnsafeUtility.AlignOf<FlintRandom>(), Allocator.Persistent);
            *random = new FlintRandom(seed);
            count = (int*)UnsafeUtility.Malloc(sizeof(int), sizeof(int), Allocator.Persistent);
            *count = 0;
            Prepare();
        }

        // Unity prepares a kind of job on its first run, which the editor pays for with garbage and a hitch. Empty
        // runs pay it while the game loads and not at its first burst.
        private void Prepare()
        {
            new EmitParticlesJob { Particles = particles, Random = random }.Run();
            new UpdateParticlesJob { Particles = particles, Effects = effects.Ptr, Count = count }.Run();
            new DrawParticlesJob { Particles = particles, Effects = effects.Ptr }.Run();
        }

        /// <summary>Most particles alive at once.</summary>
        public int Capacity { get; }
        /// <summary>Particles alive.</summary>
        public int Count => count == null ? 0 : *count;
        /// <summary>Particles that were not born because the pool was full.</summary>
        public int Dropped { get; private set; }

        /// <summary>Adds an effect under a unique name.</summary>
        public EffectId Add(string name, in Effect2D effect)
        {
            ThrowIfDisposed();
            if (string.IsNullOrEmpty(name) || byName.ContainsKey(name))
                throw new ArgumentException($"The effect name '{name}' is empty or taken.", nameof(name));
            if (effect.Sprite.Value <= 0) throw new ArgumentException($"Effect '{name}' has no sprite.", nameof(effect));
            var problem = effect.Problem();
            if (problem != null) throw new ArgumentException($"Effect '{name}': {problem}.", nameof(effect));
            effects.Add(effect);
            var id = new EffectId(effects.Length);
            byName.Add(name, id);
            return id;
        }

        /// <summary>
        /// Changes an effect, for example while it is being edited. Particles that are alive follow the new settings
        /// from the next update on.
        /// </summary>
        public void Set(EffectId effect, in Effect2D settings)
        {
            var index = Index(effect, out _);
            if (settings.Sprite.Value <= 0) throw new ArgumentException("The effect has no sprite.", nameof(settings));
            var problem = settings.Problem();
            if (problem != null) throw new ArgumentException($"{problem[0].ToString().ToUpperInvariant()}{problem.Substring(1)}.", nameof(settings));
            effects[index] = settings;
        }

        /// <summary>
        /// Adds every effect of an asset, resolving sprite names. Nothing is added when a name is taken or a sprite is
        /// missing.
        /// </summary>
        public void Add(EffectAsset asset, SpriteLibrary sprites)
        {
            ThrowIfDisposed();
            if (asset == null) throw new ArgumentNullException(nameof(asset));
            if (sprites == null) throw new ArgumentNullException(nameof(sprites));
            var resolved = new Effect2D[asset.Effects.Count];
            for (var i = 0; i < resolved.Length; i++)
            {
                var named = asset.Effects[i];
                if (byName.ContainsKey(named.Name)) throw new ArgumentException($"The effect name '{named.Name}' is taken.");
                resolved[i] = named.Effect;
                resolved[i].Sprite = sprites.Find(named.Sprite);
            }

            for (var i = 0; i < resolved.Length; i++) Add(asset.Effects[i].Name, resolved[i]);
        }

        /// <summary>Looks an effect up by name.</summary>
        public bool TryFind(string name, out EffectId effect)
        {
            effect = default;
            return name != null && byName.TryGetValue(name, out effect);
        }

        /// <summary>Looks an effect up by name and throws when it is missing.</summary>
        public EffectId Find(string name) =>
            TryFind(name, out var effect) ? effect : throw new FlintAssetException($"There is no effect called '{name}'.");

        /// <summary>Emits the burst of an effect at a position.</summary>
        public void Burst(EffectId effect, float2 position)
        {
            Index(effect, out var description);
            Emit(effect, position, description.Burst);
        }

        /// <summary>Emits this many particles; those that find no room are dropped.</summary>
        public void Emit(EffectId effect, float2 position, int amount)
        {
            var index = Index(effect, out var description);
            if (amount <= 0) return;
            var born = math.min(amount, Capacity - *count);
            Dropped += amount - born;
            if (born == 0) return;
            new EmitParticlesJob
            {
                Particles = particles, Random = random, Effect = description, EffectIndex = index, Position = position,
                First = *count, Count = born,
            }.Run();
            *count += born;
        }

        /// <summary>
        /// Emits continuously at the effect's rate for a frame of <paramref name="deltaTime"/> seconds.
        /// <paramref name="pending"/> carries the fraction of a particle to the next frame; keep one per emitter.
        /// </summary>
        public void Flow(EffectId effect, float2 position, float deltaTime, ref float pending)
        {
            Index(effect, out var description);
            if (!(deltaTime > 0) || float.IsInfinity(deltaTime)) return;
            pending += description.Rate * deltaTime;
            // More than the pool holds would only be dropped.
            var due = (int)math.min(pending, Capacity);
            pending = math.frac(pending);
            Emit(effect, position, due);
        }

        /// <summary>Ages and moves every particle. A time step that is not a positive number does nothing.</summary>
        public void Update(float deltaTime)
        {
            ThrowIfDisposed();
            if (!(deltaTime > 0) || float.IsInfinity(deltaTime)) return;
            using (Marker.Auto())
                new UpdateParticlesJob { Particles = particles, Effects = effects.Ptr, Count = count, DeltaTime = deltaTime }.Run();
        }

        /// <summary>Adds a sprite per particle to a stream, oldest first.</summary>
        public void Draw(SpriteStream stream)
        {
            ThrowIfDisposed();
            if (stream == null) throw new ArgumentNullException(nameof(stream));
            if (*count == 0) return;
            var items = stream.Items;
            var first = items->Length;
            items->Resize(first + *count, NativeArrayOptions.UninitializedMemory);
            stream.Track();
            using (Marker.Auto())
                new DrawParticlesJob { Particles = particles, Effects = effects.Ptr, Target = items->Ptr + first, Count = *count }.Run();
        }

        /// <summary>Removes every particle; the effects stay.</summary>
        public void Clear()
        {
            ThrowIfDisposed();
            *count = 0;
        }

        /// <inheritdoc />
        public void Dispose()
        {
            if (count == null) return;
            effects.Dispose();
            UnsafeUtility.Free(particles, Allocator.Persistent);
            UnsafeUtility.Free(random, Allocator.Persistent);
            UnsafeUtility.Free(count, Allocator.Persistent);
            particles = null;
            random = null;
            count = null;
        }

        private int Index(EffectId effect, out Effect2D description)
        {
            ThrowIfDisposed();
            var index = effect.Value - 1;
            if ((uint)index >= (uint)effects.Length) throw new ArgumentException("This pool has no such effect.", nameof(effect));
            description = effects[index];
            return index;
        }

        private void ThrowIfDisposed()
        {
            if (count == null) throw new ObjectDisposedException(nameof(ParticlePool));
        }
    }
}
