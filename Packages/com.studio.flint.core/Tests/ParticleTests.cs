using System;
using Flint.TestSupport;
using NUnit.Framework;
using Unity.Mathematics;

namespace Flint.Core.Tests
{
    public sealed unsafe class ParticleTests
    {
        private static Effect2D Effect() => new Effect2D
        {
            Sprite = new SpriteIdFactory().Id, Burst = 4, Lifetime = 1, Speed = 2, Angle = 0,
            Size = new float2(2, 0), ColorStart = 0xFF0000FF, ColorEnd = 0x00FF0000, Layer = 7,
        };

        // A sprite id that a library really gave out.
        private sealed class SpriteIdFactory
        {
            public readonly SpriteId Id;

            public SpriteIdFactory()
            {
                using var library = new SpriteLibrary();
                Id = library.Add("dot", new SpriteInfo { Uv = 1, Size = 1, Pivot = 0.5f });
            }
        }

        private static (float2 position, Sprite2D sprite)[] Drawn(ParticlePool pool)
        {
            using var stream = new SpriteStream(4);
            pool.Draw(stream);
            var drawn = new (float2, Sprite2D)[stream.Count];
            for (var i = 0; i < drawn.Length; i++) drawn[i] = ((*stream.Items)[i].Position, (*stream.Items)[i].Sprite);
            return drawn;
        }

        [Test]
        public void Burst_CreatesTheEffectsCount_AtThePosition()
        {
            using var pool = new ParticlePool(16);
            var effect = pool.Add("dust", Effect());
            pool.Burst(effect, new float2(3, 4));
            Assert.AreEqual(4, pool.Count);
            var drawn = Drawn(pool);
            Assert.AreEqual(new float2(3, 4), drawn[0].position);
            Assert.AreEqual(new float2(2, 2), drawn[0].sprite.Scale);
            Assert.AreEqual(0xFF0000FFu, drawn[0].sprite.Color);
            Assert.AreEqual(7, drawn[0].sprite.Layer);
        }

        [Test]
        public void Update_MovesByVelocity_AndBlendsSizeAndColorOverTheLife()
        {
            using var pool = new ParticlePool(4);
            var effect = pool.Add("dust", Effect());
            pool.Emit(effect, 0, 1);
            pool.Update(0.5f);
            var drawn = Drawn(pool)[0];
            Assert.AreEqual(1, drawn.position.x, 1e-5f);
            Assert.AreEqual(0, drawn.position.y, 1e-5f);
            Assert.AreEqual(1, drawn.sprite.Scale.x, 1e-5f);
            var color = drawn.sprite.Color;
            Assert.AreEqual(128, color & 0xFF, 1, "red halfway");
            Assert.AreEqual(128, (color >> 16) & 0xFF, 1, "blue halfway");
            Assert.AreEqual(128, color >> 24, 1, "alpha halfway");
        }

        [Test]
        public void Gravity_Drag_AndSpin_Act()
        {
            using var pool = new ParticlePool(4);
            var description = Effect();
            description.Speed = 0;
            description.Gravity = new float2(0, -10);
            description.Drag = 1;
            description.Spin = 2;
            var effect = pool.Add("rock", description);
            pool.Emit(effect, 0, 1);
            pool.Update(0.5f);
            var drawn = Drawn(pool)[0];
            // The velocity after gravity, slowed by 1 / (1 + drag * dt), moves it.
            Assert.AreEqual(-10 * 0.5f / 1.5f * 0.5f, drawn.position.y, 1e-5f);
            Assert.AreEqual(1, drawn.sprite.Rotation, 1e-5f);
        }

        [Test]
        public void Particles_DieAtTheEndOfTheirLife_AndTheRestKeepTheirOrder()
        {
            using var pool = new ParticlePool(8);
            var description = Effect();
            description.Speed = 0;
            var shortLived = pool.Add("a", description);
            description.Lifetime = 10;
            var longLived = pool.Add("b", description);
            pool.Emit(longLived, 1, 1);
            pool.Emit(shortLived, 2, 1);
            pool.Emit(longLived, 3, 1);
            pool.Update(1);
            Assert.AreEqual(2, pool.Count);
            var drawn = Drawn(pool);
            Assert.AreEqual(1, drawn[0].position.x);
            Assert.AreEqual(3, drawn[1].position.x);
            pool.Clear();
            Assert.AreEqual(0, pool.Count);
        }

        [Test]
        public void Set_ChangesAnEffectForTheParticlesAlive()
        {
            using var pool = new ParticlePool(8);
            var description = Effect();
            description.Speed = 0;
            var effect = pool.Add("rock", description);
            pool.Emit(effect, 0, 1);
            pool.Update(0.1f);
            description.Gravity = new float2(0, -10);
            description.Layer = 9;
            pool.Set(effect, description);
            Assert.AreEqual(1, pool.Count, "the particle lives on");
            pool.Update(0.1f);
            var drawn = Drawn(pool)[0];
            Assert.AreEqual(-0.1f, drawn.position.y, 1e-5f, "it now falls");
            Assert.AreEqual(9, drawn.sprite.Layer);
            Assert.Throws<ArgumentException>(() => pool.Set(default, description));
            description.Lifetime = 0;
            Assert.Throws<ArgumentException>(() => pool.Set(effect, description));
            description = Effect();
            description.Sprite = default;
            Assert.Throws<ArgumentException>(() => pool.Set(effect, description));
        }

        [Test]
        public void AFullPool_DropsNewParticles_AndCountsThem()
        {
            using var pool = new ParticlePool(6);
            var effect = pool.Add("dust", Effect());
            pool.Burst(effect, 0);
            pool.Burst(effect, 0);
            Assert.AreEqual(6, pool.Count);
            Assert.AreEqual(2, pool.Dropped);
            Assert.AreEqual(6, pool.Capacity);
        }

        [Test]
        public void Flow_EmitsAtTheRate_WhateverTheFrameLength()
        {
            using var pool = new ParticlePool(256);
            var description = Effect();
            description.Rate = 30;
            description.Lifetime = 100;
            var effect = pool.Add("smoke", description);
            var pending = 0f;
            for (var i = 0; i < 100; i++) pool.Flow(effect, 0, 0.01f, ref pending);
            Assert.AreEqual(30, pool.Count, 1);
            pool.Clear();
            pool.Flow(effect, 0, -1, ref pending);
            pool.Flow(effect, 0, float.NaN, ref pending);
            Assert.AreEqual(0, pool.Count);
            Assert.IsTrue(pending >= 0 && pending < 1);
        }

        [Test]
        public void Ranges_AreDrawnBetweenTheirEnds_AndTheSeedDecidesThem()
        {
            Effect2D description = Effect();
            description.Lifetime = new float2(1, 2);
            description.Speed = new float2(1, 5);
            description.Angle = new float2(0, math.PI / 2);
            description.Radius = 0.5f;
            (float2 position, Sprite2D sprite)[] Run(ulong seed)
            {
                using var pool = new ParticlePool(64, seed);
                var effect = pool.Add("a", description);
                pool.Emit(effect, 10, 64);
                foreach (var particle in Drawn(pool)) Assert.LessOrEqual(math.distance(particle.position, 10), 0.5f + 1e-4f);
                var before = Drawn(pool);
                pool.Update(0.5f);
                var after = Drawn(pool);
                for (var i = 0; i < after.Length; i++)
                {
                    var moved = after[i].position - before[i].position;
                    Assert.That(math.length(moved), Is.InRange(0.5f - 1e-3f, 2.5f + 1e-3f));
                    Assert.IsTrue(math.all(moved >= -1e-4f), "inside the quarter circle");
                }

                pool.Update(0.49f);
                Assert.AreEqual(64, pool.Count, "none lives shorter than a second");
                pool.Update(1.02f);
                Assert.AreEqual(0, pool.Count, "none lives longer than two");
                return after;
            }

            var first = Run(3);
            CollectionAssert.AreEqual(first, Run(3));
            CollectionAssert.AreNotEqual(first, Run(4));
        }

        [Test]
        public void UnusualSteps_AreHarmless()
        {
            using var pool = new ParticlePool(4);
            var effect = pool.Add("dust", Effect());
            pool.Burst(effect, 1);
            pool.Update(-1);
            pool.Update(float.NaN);
            pool.Update(0);
            Assert.AreEqual(4, pool.Count);
            Assert.AreEqual(1, Drawn(pool)[0].position.x);
            pool.Update(float.PositiveInfinity);
            Assert.AreEqual(4, pool.Count);
            pool.Emit(effect, 0, -5);
            Assert.AreEqual(4, pool.Count);
        }

        [Test]
        public void Names_AreUnique_AndUnknownEffectsAreRefused()
        {
            using var pool = new ParticlePool(4);
            var effect = pool.Add("dust", Effect());
            Assert.AreEqual(effect.Value, pool.Find("dust").Value);
            Assert.IsTrue(pool.TryFind("dust", out _));
            Assert.IsFalse(pool.TryFind("smoke", out _));
            Assert.Throws<FlintAssetException>(() => pool.Find("smoke"));
            Assert.Throws<ArgumentException>(() => pool.Add("dust", Effect()));
            Assert.Throws<ArgumentException>(() => pool.Add("", Effect()));
            Assert.Throws<ArgumentException>(() => pool.Burst(default, 0));
        }

        [Test]
        public void EffectsThatCannotBeShown_AreRefused()
        {
            using var pool = new ParticlePool(4);
            void Refused(Func<Effect2D, Effect2D> spoil) => Assert.Throws<ArgumentException>(() => pool.Add("x", spoil(Effect())));
            Refused(e => { e.Sprite = default; return e; });
            Refused(e => { e.Burst = -1; return e; });
            Refused(e => { e.Rate = -1; return e; });
            Refused(e => { e.Lifetime = 0; return e; });
            Refused(e => { e.Lifetime = new float2(2, 1); return e; });
            Refused(e => { e.Speed = new float2(2, 1); return e; });
            Refused(e => { e.Angle = float.NaN; return e; });
            Refused(e => { e.Gravity = float.PositiveInfinity; return e; });
            Refused(e => { e.Drag = -1; return e; });
            Refused(e => { e.Size = -1; return e; });
            Refused(e => { e.Spin = new float2(1, 0); return e; });
            Refused(e => { e.Radius = -1; return e; });
            Assert.Throws<ArgumentOutOfRangeException>(() => new ParticlePool(0));
        }

        [Test]
        public void ADisposedPool_Refuses()
        {
            var pool = new ParticlePool(4);
            pool.Dispose();
            pool.Dispose();
            Assert.Throws<ObjectDisposedException>(() => pool.Update(1));
            Assert.AreEqual(0, pool.Count);
        }

        [Test]
        public void EmitUpdateAndDraw_AllocateNothing()
        {
            using var pool = new ParticlePool(512);
            var description = Effect();
            description.Rate = 200;
            var effect = pool.Add("dust", description);
            using var stream = new SpriteStream(512);
            var pending = 0f;
            AllocAssert.Zero(() =>
            {
                pool.Burst(effect, 0);
                pool.Flow(effect, 0, 0.016f, ref pending);
                pool.Update(0.016f);
                stream.Clear();
                pool.Draw(stream);
            });
            Assert.AreEqual(0, stream.GrowthCount);
        }

        private const string Json = @"{ ""format"": ""flint.effects"", ""version"": 1, ""effects"": [
  { ""name"": ""spark"", ""sprite"": ""dot"", ""burst"": 12, ""rate"": 5, ""lifetime"": [0.2, 0.4], ""speed"": 3, ""angle"": [45, 135],
    ""gravity"": [0, -9], ""drag"": 2, ""size"": [1, 0.25], ""spin"": [-180, 180], ""colorStart"": ""#FFD54A"",
    ""colorEnd"": ""#FF000000"", ""layer"": -3, ""radius"": 0.5 },
  { ""name"": ""plain"", ""sprite"": ""dot"" } ] }";

        [Test]
        public void Json_BecomesAnAsset_WithAnglesInRadians_AndDefaults()
        {
            var asset = EffectAsset.Load(EffectJson.Compile(Json));
            Assert.AreEqual(2, asset.Effects.Count);
            var spark = asset.Effects[0];
            Assert.AreEqual("spark", spark.Name);
            Assert.AreEqual("dot", spark.Sprite);
            Assert.AreEqual(12, spark.Effect.Burst);
            Assert.AreEqual(5, spark.Effect.Rate);
            Assert.AreEqual(new float2(0.2f, 0.4f), spark.Effect.Lifetime);
            Assert.AreEqual(new float2(3, 3), spark.Effect.Speed);
            Assert.AreEqual(math.PI / 4, spark.Effect.Angle.x, 1e-6f);
            Assert.AreEqual(new float2(0, -9), spark.Effect.Gravity);
            Assert.AreEqual(math.PI, spark.Effect.Spin.y, 1e-6f);
            Assert.AreEqual(new float2(1, 0.25f), spark.Effect.Size);
            Assert.AreEqual(0xFF4AD5FFu, spark.Effect.ColorStart);
            Assert.AreEqual(0x000000FFu, spark.Effect.ColorEnd);
            Assert.AreEqual(-3, spark.Effect.Layer);
            var plain = asset.Effects[1].Effect;
            Assert.AreEqual(EffectJson.Defaults.Burst, plain.Burst);
            Assert.AreEqual(EffectJson.Defaults.Lifetime, plain.Lifetime);
            Assert.AreEqual(EffectJson.Defaults.Angle.y, plain.Angle.y, 1e-6f);
            Assert.AreEqual(uint.MaxValue, plain.ColorStart);
            var bytes = asset.ToBytes();
            CollectionAssert.AreEqual(bytes, EffectAsset.Load(bytes).ToBytes());
            bytes[bytes.Length - 1] ^= 1;
            Assert.Throws<FlintAssetException>(() => EffectAsset.Load(bytes));
        }

        [Test]
        public void AnAsset_FillsAPool_ResolvingSprites_AllOrNothing()
        {
            using var library = new SpriteLibrary();
            library.Add("dot", new SpriteInfo { Size = 1 });
            using var pool = new ParticlePool(64);
            var asset = EffectAsset.Load(EffectJson.Compile(Json));
            pool.Add(asset, library);
            pool.Burst(pool.Find("spark"), 0);
            Assert.AreEqual(12, pool.Count);
            Assert.Throws<ArgumentException>(() => pool.Add(asset, library), "names are taken");
            var missing = EffectAsset.Load(EffectJson.Compile(Json.Replace("\"plain\", \"sprite\": \"dot\"", "\"other\", \"sprite\": \"none\"")
                .Replace("\"spark\"", "\"fresh\"")));
            Assert.Throws<FlintAssetException>(() => pool.Add(missing, library));
            Assert.IsFalse(pool.TryFind("fresh", out _));
        }

        private static string One(string effect) => "{\"format\":\"flint.effects\",\"version\":1,\"effects\":[" + effect + "]}";

        [TestCase(@"{""sprite"":""a""}")]
        [TestCase(@"{""name"":""x""}")]
        [TestCase(@"{""name"":""x"",""sprite"":""""}")]
        [TestCase(@"{""name"":""x"",""sprite"":""a"",""burst"":1.5}")]
        [TestCase(@"{""name"":""x"",""sprite"":""a"",""lifetime"":[2,1]}")]
        [TestCase(@"{""name"":""x"",""sprite"":""a"",""speed"":[1]}")]
        [TestCase(@"{""name"":""x"",""sprite"":""a"",""gravity"":3}")]
        [TestCase(@"{""name"":""x"",""sprite"":""a"",""colorStart"":""red""}")]
        [TestCase(@"{""name"":""x"",""sprite"":""a"",""layer"":99999}")]
        [TestCase(@"{""name"":""x"",""sprite"":""a"",""wind"":1}")]
        [TestCase(@"{""name"":""x"",""sprite"":""a""},{""name"":""x"",""sprite"":""a""}")]
        public void Json_RefusesWhatItCannotShow(string effects) =>
            Assert.Throws<FlintAssetException>(() => EffectJson.Compile(One(effects)));
    }
}
