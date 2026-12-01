using NUnit.Framework;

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
