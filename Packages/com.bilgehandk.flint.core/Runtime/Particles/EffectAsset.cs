using System;
using System.Collections.Generic;
using Unity.Mathematics;

namespace Flint.Core
{
    /// <summary>An effect as content describes it: by name, with its sprite by name.</summary>
    public readonly struct NamedEffect
    {
        /// <summary>Name the game looks the effect up by.</summary>
        public readonly string Name;
        /// <summary>Sprite name.</summary>
        public readonly string Sprite;
        /// <summary>Everything else; its sprite handle is set when it is loaded into a pool.</summary>
        public readonly Effect2D Effect;

        /// <summary>Creates a named effect.</summary>
        public NamedEffect(string name, string sprite, in Effect2D effect)
        {
            Name = name;
            Sprite = sprite;
            Effect = effect;
        }
    }

    /// <summary>A set of effects, stored in a binary content file. Add it to a <see cref="ParticlePool"/>.</summary>
    public sealed class EffectAsset
    {
        // Two string lengths, and nineteen four byte numbers: the burst, the rate, six ranges or pairs, the drag, two
        // colors, the layer and the radius.
        private const int SmallestEffect = 2 * sizeof(ushort) + 19 * sizeof(float);

        private readonly NamedEffect[] effects;

        /// <summary>Creates an asset. Names must be unique, sprites named and numbers usable.</summary>
        public EffectAsset(IReadOnlyList<NamedEffect> effects)
        {
            if (effects == null) throw new ArgumentNullException(nameof(effects));
            this.effects = new NamedEffect[effects.Count];
            var names = new HashSet<string>(StringComparer.Ordinal);
            for (var i = 0; i < effects.Count; i++)
            {
                var effect = effects[i];
                if (string.IsNullOrEmpty(effect.Name) || !names.Add(effect.Name))
                    throw new ArgumentException($"The effect name '{effect.Name}' is empty or used twice.");
                if (string.IsNullOrEmpty(effect.Sprite)) throw new ArgumentException($"Effect '{effect.Name}' has no sprite.");
                var problem = effect.Effect.Problem();
                if (problem != null) throw new ArgumentException($"Effect '{effect.Name}': {problem}.");
                this.effects[i] = effect;
            }

            Effects = Array.AsReadOnly(this.effects);
        }

        /// <summary>The effects in file order.</summary>
        public IReadOnlyList<NamedEffect> Effects { get; }

        /// <summary>Serializes to the binary effect format.</summary>
        public byte[] ToBytes() => ContentFormat.Pack(ContentFormat.EffectKind, writer =>
        {
            writer.Int32(effects.Length);
            foreach (var named in effects)
            {
                writer.String(named.Name);
                writer.String(named.Sprite);
                var e = named.Effect;
                writer.Int32(e.Burst);
                writer.Single(e.Rate);
                foreach (var pair in new[] { e.Lifetime, e.Speed, e.Angle, e.Gravity, e.Size, e.Spin })
                {
                    writer.Single(pair.x);
                    writer.Single(pair.y);
                }

                writer.Single(e.Drag);
                writer.Int32(unchecked((int)e.ColorStart));
                writer.Int32(unchecked((int)e.ColorEnd));
                writer.Int32(e.Layer);
                writer.Single(e.Radius);
            }
        });

        /// <summary>Reads the binary effect format. Throws <see cref="FlintAssetException"/> for anything malformed.</summary>
        public static EffectAsset Load(byte[] bytes)
        {
            if (bytes == null) throw new ArgumentNullException(nameof(bytes));
            var reader = ContentFormat.Open(bytes, ContentFormat.EffectKind);
            var effects = new NamedEffect[reader.Count("effect", SmallestEffect)];
            for (var i = 0; i < effects.Length; i++)
            {
                var name = reader.String();
                var sprite = reader.String();
                var e = new Effect2D { Burst = reader.Int32(), Rate = reader.Single() };
                float2 Pair() => new float2(reader.Single(), reader.Single());
                e.Lifetime = Pair();
                e.Speed = Pair();
                e.Angle = Pair();
                e.Gravity = Pair();
                e.Size = Pair();
                e.Spin = Pair();
                e.Drag = reader.Single();
                e.ColorStart = unchecked((uint)reader.Int32());
                e.ColorEnd = unchecked((uint)reader.Int32());
                var layer = reader.Int32();
                if (layer < short.MinValue || layer > short.MaxValue) throw new FlintAssetException($"Layer {layer} is out of range.");
                e.Layer = (short)layer;
                e.Radius = reader.Single();
                effects[i] = new NamedEffect(name, sprite, e);
            }

            reader.End();
            try
            {
                return new EffectAsset(effects);
            }
            catch (ArgumentException exception)
            {
                throw new FlintAssetException(exception.Message, exception);
            }
        }
    }
}
