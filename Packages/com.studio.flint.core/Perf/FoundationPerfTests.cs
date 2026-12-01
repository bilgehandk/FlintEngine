using System;
using Flint.TestSupport;
using NUnit.Framework;
using Unity.Jobs;
using Unity.Mathematics;
using Unity.PerformanceTesting;

namespace Flint.Core.Perf
{
    public sealed class FoundationPerfTests
    {
        // The contacts of a crowded step (about two per body) sorted and compared with those before.
        [Test, Performance, Category("Performance")]
        public void Contacts_Track5kBodies()
        {
            const int count = 5000;
            using var world = new World(count);
            var positions = world.Register<Position2D>(count);
            var colliders = world.Register<Collider2D>(count);
            var random = new FlintRandom(5);
            for (var i = 0; i < count; i++)
            {
                var e = world.CreateEntity();
                positions.Add(e, new Position2D { Value = new float2(random.NextFloat(-25, 25), random.NextFloat(-25, 25)) });
                colliders.Add(e, Collider2D.Box(random.NextFloat(0.25f, 0.5f)));
            }

            using var detector = new CollisionDetector(count, count * 8);
            detector.Detect(colliders.View(), positions.View());
            using var tracker = new ContactTracker(count * 8);
            PerfGate.Measure("contacts.track.5k", 2.0, () => tracker.Update(detector.Contacts), samples: 100);
            Assert.Greater(detector.Count, count / 2);
            Assert.AreEqual(0, tracker.GrowthCount);
        }

        [Test, Performance, Category("Performance")]
        public void TweenSequence_Advance100k()
        {
            const int count = 100000;
            using var world = new World(count);
            var tweens = world.Register<Tween2D>(count);
            var playing = world.Register<TweenSequence2D>(count);
            using var sequences = new TweenSequences();
            var id = sequences.Add(new[] { Tween2D.Wait(1), Tween2D.Wait(1) }, loop: true);
            for (var i = 0; i < count; i++)
            {
                var e = world.CreateEntity();
                tweens.Add(e, default);
                playing.Add(e, TweenSequence2D.Play(id));
            }

            Action step = () => new TweenSequenceJob { Playing = playing.View(), Tweens = tweens.View(), Sequences = sequences.View() }.Run();
            PerfGate.Measure("tween.sequence.100k", 1.0, step, samples: 100);
        }

        // Leaving a scene of ten thousand entities for another one, with one that stays.
        [Test, Performance, Category("Performance")]
        public void Scene_Change10k()
        {
            const int count = 10000;
            var schema = ComponentSchema.CreateStandard();
            using var world = new World(count + 1);
            schema.RegisterStores(world, count + 1);
            var builder = new SceneBuilder(schema);
            var hero = builder.AddEntity("hero");
            builder.Set(hero, default(Persistent2D));
            builder.Set(hero, default(Position2D));
            for (var i = 1; i < count; i++)
            {
                var e = builder.AddEntity();
                builder.Set(e, new Position2D { Value = i });
                builder.Set(e, new Velocity2D { Value = 1 });
            }

            using var template = SceneAsset.Load(builder.ToBytes()).Bind(world, schema);
            var stage = new SceneStage(world);
            stage.Show(template);
            PerfGate.Measure("scene.change.10k", 8.0, () => stage.Show(template), samples: 100);
            Assert.AreEqual(count, world.EntityCount);
        }
    }
}
