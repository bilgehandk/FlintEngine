using NUnit.Framework;
using Unity.Jobs;
using Unity.Mathematics;

namespace Flint.Core.Tests
{
    // The documentation site quotes the marked regions, so they are compiled and run with every test pass.
    public sealed class DocsExampleStateTests
    {
        // snippet:states
        private enum State
        {
            None,
            Menu,
            Playing,
            Paused,
        }

        private readonly StateStack states = new StateStack();
        private ScreenTransition transition;

        // In FixedStep, at one place: act on what was asked for since the last step.
        private void ChangeStates()
        {
            while (states.Apply(out var change))
                if ((State)change.To == State.Playing && (State)change.From == State.Menu)
                    levelsStarted++;
        }

        // In Render: the menu asks, the cover hides the change, and the swap happens behind it.
        private void Render(float deltaTime, bool playClicked)
        {
            if (playClicked) transition.Start(0.6f);
            if (transition.Update(deltaTime)) states.Replace((int)State.Playing);
            // Draw a full screen panel with transition.Cover as its opacity.
        }
        // endsnippet

        private int levelsStarted;

        [Test]
        public void Docs_StateExample_ChangesBehindTheCover()
        {
            states.Push((int)State.Menu);
            ChangeStates();
            Render(0.1f, true);
            ChangeStates();
            Assert.AreEqual((int)State.Menu, states.Current);
            Render(0.3f, false);
            Assert.Greater(transition.Cover, 0.9f);
            ChangeStates();
            Assert.AreEqual((int)State.Playing, states.Current);
            Assert.AreEqual(1, levelsStarted);
        }

        [Test]
        public void Docs_ContactExample_ReportsATouchOnce()
        {
            using var world = new World(4);
            var positions = world.Register<Position2D>(4);
            var colliders = world.Register<Collider2D>(4);
            var hero = world.CreateEntity();
            positions.Add(hero, default);
            colliders.Add(hero, Collider2D.Box(0.5f));
            var coin = world.CreateEntity();
            positions.Add(coin, default);
            colliders.Add(coin, Collider2D.Box(0.5f));
            using var detector = new CollisionDetector(4, 8);
            var picked = 0;

            // snippet:contact-events
            using var contacts = new ContactTracker(8);

            // Every fixed step: detect, then ask what changed.
            for (var step = 0; step < 3; step++)
            {
                detector.Detect(colliders.View(), positions.View());
                contacts.Update(detector.Contacts);
                for (var i = 0; i < contacts.BeganCount; i++)
                {
                    var pair = contacts.Began(i);
                    if (pair.A == hero || pair.B == hero) picked++; // once, not once per step
                }
            }

            var stillTouching = contacts.Touching(hero, coin);
            // endsnippet

            Assert.AreEqual(1, picked);
            Assert.IsTrue(stillTouching);
        }

        [Test]
        public void Docs_SequenceExample_HopsAndLands()
        {
            using var world = new World(1);
            var positions = world.Register<Position2D>(1);
            var sprites = world.Register<Sprite2D>(1);
            var tweens = world.Register<Tween2D>(1);
            var playing = world.Register<TweenSequence2D>(1);
            var card = world.CreateEntity();
            positions.Add(card, default);
            sprites.Add(card, default);
            const float deltaTime = 0.1f;

            // snippet:tween-sequence
            // Once: a card flies up, rests, then pops.
            using var sequences = new TweenSequences();
            var deal = sequences.Add(new[]
            {
                Tween2D.Move(0, new float2(0, 3), 0.3f, Ease.QuadOut),
                Tween2D.Wait(0.2f),
                Tween2D.Scale(1.3f, 1, 0.2f, Ease.QuadOut),
            });
            // The entity needs a Tween2D for the steps to run in.
            tweens.Add(card, default);
            playing.Add(card, TweenSequence2D.Play(deal));

            // In every FixedStep, the sequence first.
            for (var step = 0; step < 10; step++)
            {
                new TweenSequenceJob { Playing = playing.View(), Tweens = tweens.View(), Sequences = sequences.View() }.Run();
                new TweenJob { Tweens = tweens.View(), Positions = positions.View(), Sprites = sprites.View(), DeltaTime = deltaTime }.Run();
            }
            // endsnippet

            Assert.AreEqual(3, positions.Get(card).Value.y, 1e-4f);
            Assert.AreEqual(1, sprites.Get(card).Scale.x, 1e-4f);
        }

        [Test]
        public void Docs_SceneExample_KeepsTheHero()
        {
            var schema = ComponentSchema.CreateStandard();
            using var world = new World(16);
            schema.RegisterStores(world, 16);
            byte[] Scene(string entities) => SceneJson.Compile(
                "{\"format\":\"flint.scene\",\"version\":1,\"entities\":[" + entities + "]}", schema);
            const string hero = "{\"name\":\"hero\",\"components\":{\"flint.position\":{\"Value\":[1,0]},\"flint.persistent\":{}}}";
            var villageBytes = Scene(hero);
            var caveBytes = Scene(hero.Replace("[1,0]", "[8,2]"));

            // snippet:scene-stage
            // Once per scene: bind it. In the scene files the hero has flint.persistent.
            using var village = SceneAsset.Load(villageBytes).Bind(world, schema);
            using var cave = SceneAsset.Load(caveBytes).Bind(world, schema);
            var stage = new SceneStage(world);
            var player = stage.Show(village)[0];

            // Through the door: the same hero, standing where the cave places it.
            var arrived = stage.Show(cave)[0];
            // arrived == player
            // endsnippet

            Assert.AreEqual(player, arrived);
            Assert.AreEqual(8, world.Store<Position2D>().Get(arrived).Value.x);
        }
    }
}
