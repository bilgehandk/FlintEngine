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

        // The same bodies, alternately in two places: every step some pairs begin and others end.
        [Test, Performance, Category("Performance")]
        public void Contacts_TrackMovingBodies5k()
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

            using var first = new CollisionDetector(count, count * 8);
            using var second = new CollisionDetector(count, count * 8);
            first.Detect(colliders.View(), positions.View());
            // Every body moves its own way, so that who touches whom changes.
            for (var i = 0; i < count; i++)
                positions.Get(positions.EntityAt(i)).Value += new float2(random.NextFloat(-1, 1), random.NextFloat(-1, 1));
            second.Detect(colliders.View(), positions.View());
            using var tracker = new ContactTracker(count * 8);
            var turn = 0;
            PerfGate.Measure("contacts.track.moving.5k", 2.0, () => tracker.Update(++turn % 2 == 0 ? first.Contacts : second.Contacts), samples: 100);
            Assert.Greater(tracker.BeganCount + tracker.EndedCount, count / 20, "pairs change at every step");
            Assert.AreEqual(0, tracker.GrowthCount);
        }

        // Steps that end every other tick, so that the job starts steps and not only waits for them.
        [Test, Performance, Category("Performance")]
        public void TweenSequence_StartSteps100k()
        {
            const int count = 100000;
            using var world = new World(count);
            var positions = world.Register<Position2D>(count);
            var sprites = world.Register<Sprite2D>(1);
            var tweens = world.Register<Tween2D>(count);
            var playing = world.Register<TweenSequence2D>(count);
            using var sequences = new TweenSequences();
            var id = sequences.Add(new[] { Tween2D.Move(0, 1, 1f / 30), Tween2D.Move(1, 0, 1f / 30) }, loop: true);
            for (var i = 0; i < count; i++)
            {
                var e = world.CreateEntity();
                positions.Add(e, default);
                tweens.Add(e, default);
                playing.Add(e, TweenSequence2D.Play(id));
            }

            Action step = () =>
            {
                new TweenSequenceJob { Playing = playing.View(), Tweens = tweens.View(), Sequences = sequences.View() }.Run();
                new TweenJob { Tweens = tweens.View(), Positions = positions.View(), Sprites = sprites.View(), DeltaTime = 1f / 60 }.Run();
            };
            PerfGate.Measure("tween.sequence.steps.100k", 2.0, step, samples: 100);
        }

        // Sixty widgets of a designed screen, the cost of a menu or a HUD per frame.
        [Test, Performance, Category("Performance")]
        public void UiLayout_Draw60Elements()
        {
            using var library = new SpriteLibrary();
            library.Add("white", new SpriteInfo { Uv = 1, Size = 1 });
            library.Add("sheet", new SpriteInfo { Uv = 1, Size = new float2(10, 1) });
            using var font = BitmapFont.Create(new FontAsset("sheet", new[] { "0123456789" }), library, "digits");
            using var ui = new Ui(font, library, "white", 2048);
            var elements = new UiElement[60];
            for (var i = 0; i < elements.Length; i++)
                elements[i] = new UiElement
                {
                    Name = "e" + i, Kind = i % 3 == 0 ? UiElementKind.Button : i % 3 == 1 ? UiElementKind.Label : UiElementKind.Bar,
                    Anchor = UiAnchor.TopLeft, Size = new float2(18, 8), Offset = new float2(i % 10 * 19, -(i / 10) * 9),
                    Text = "0123456789", TextHeight = 5, Value = 0.5f,
                };
            var layout = new UiLayout(elements);
            var values = layout.CreateValues();
            var view = new Rect2D(0, new float2(200, 100));
            Action frame = () =>
            {
                ui.Begin(view, view, default);
                layout.Draw(ui, values);
                ui.End();
            };
            PerfGate.Measure("ui.layout.draw.60", 1.0, frame, samples: 100);
            Assert.AreEqual(0, ui.Stream.GrowthCount);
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
