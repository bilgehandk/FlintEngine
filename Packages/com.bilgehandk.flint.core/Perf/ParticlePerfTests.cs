using System;
using Flint.TestSupport;
using NUnit.Framework;
using Unity.Mathematics;
using Unity.PerformanceTesting;

namespace Flint.Core.Perf
{
    public sealed class ParticlePerfTests
    {
        // A heavy effect scene: every particle is aged, moved and turned into a sprite each frame.
        [Test, Performance, Category("Performance")]
        public void Particles_UpdateAndDraw100k()
        {
            const int count = 100000;
            using var library = new SpriteLibrary();
            var dot = library.Add("dot", new SpriteInfo { Uv = 1, Size = 1, Pivot = 0.5f });
            using var pool = new ParticlePool(count);
            var effect = EffectJson.Defaults;
            effect.Sprite = dot;
            effect.Lifetime = 1000;
            effect.Gravity = new float2(0, -9);
            effect.Drag = 1;
            effect.Spin = new float2(-3, 3);
            pool.Emit(pool.Add("spark", effect), 0, count);
            using var stream = new SpriteStream(count);
            Action frame = () =>
            {
                pool.Update(1f / 60);
                stream.Clear();
                pool.Draw(stream);
            };
            PerfGate.Measure("particles.frame.100k", 2.0, frame, samples: 100);
            Assert.AreEqual(count, pool.Count);
            Assert.AreEqual(0, stream.GrowthCount);
        }
    }
}
