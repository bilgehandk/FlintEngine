using System;
using System.Collections.Generic;
using Flint.Core;
using Unity.Mathematics;

namespace Flint.Studio
{
    /// <summary>A starting point for a common effect.</summary>
    public sealed class EffectPreset
    {
        private EffectPreset(string id, string title, in Effect2D effect)
        {
            Id = id;
            Title = title;
            Effect = effect;
        }

        /// <summary>The presets Studio offers.</summary>
        public static IReadOnlyList<EffectPreset> All { get; } = Array.AsReadOnly(new[]
        {
            Make("pickup", "Pickup sparkle", 12, 0, new float2(0.25f, 0.45f), new float2(2, 5), 0, 360, 0, 4,
                new float2(0.4f, 0), 0xFF4AD5FF, 0x002D8CFF),
            Make("explosion", "Explosion", 40, 0, new float2(0.3f, 0.7f), new float2(3, 10), 0, 360, 0, 3,
                new float2(0.8f, 0), 0xFF45C8FF, 0x001A43D6),
            Make("dust", "Dust puff", 8, 0, new float2(0.2f, 0.4f), new float2(0.5f, 2), 20, 160, 0, 5,
                new float2(0.3f, 0.6f), 0xC0B4C0C8, 0x00B4C0C8),
            Make("smoke", "Smoke", 0, 20, new float2(1, 2), new float2(0.3f, 1), 70, 110, 0.5f, 1,
                new float2(0.4f, 1.4f), 0xA0807870, 0x00403C38),
            Make("confetti", "Confetti", 60, 0, new float2(1, 2), new float2(4, 11), 55, 125, -14, 2,
                new float2(0.25f, 0.2f), 0xFFE86BFF, 0xFF4AD5FF),
            Make("rain", "Rain", 0, 120, new float2(0.8f, 1.1f), new float2(12, 16), 260, 265, 0, 0,
                new float2(0.15f, 0.15f), 0xC0FFD0A0, 0x80FFD0A0),
        });

        /// <summary>Stable name, which new effects are called after.</summary>
        public string Id { get; }
        /// <summary>Name shown to people.</summary>
        public string Title { get; }
        /// <summary>The settings, without a sprite.</summary>
        public Effect2D Effect { get; }

        /// <summary>The preset of this name, or null.</summary>
        public static EffectPreset Find(string id)
        {
            foreach (var preset in All)
                if (preset.Id == id) return preset;
            return null;
        }

        private static EffectPreset Make(string id, string title, int burst, float rate, float2 lifetime, float2 speed,
            float fromDegrees, float toDegrees, float gravity, float drag, float2 size, uint colorStart, uint colorEnd)
        {
            var effect = EffectJson.Defaults;
            effect.Burst = burst;
            effect.Rate = rate;
            effect.Lifetime = lifetime;
            effect.Speed = speed;
            effect.Angle = math.radians(new float2(fromDegrees, toDegrees));
            effect.Gravity = new float2(0, gravity);
            effect.Drag = drag;
            effect.Size = size;
            effect.ColorStart = colorStart;
            effect.ColorEnd = colorEnd;
            if (id == "confetti") effect.Spin = math.radians(new float2(-360, 360));
            if (id == "rain") effect.Radius = 8;
            return new EffectPreset(id, title, effect);
        }
    }
}
