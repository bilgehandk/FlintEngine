using System;
using System.Collections.Generic;
using System.Linq;
using Flint.Core;
using Flint.Host;
using NUnit.Framework;
using UnityEditor;
using Unity.Mathematics;
using UnityEngine;
using UnityEngine.Rendering;

namespace Flint.Tools.Tests
{
    public sealed class PlayModelTests
    {
        private sealed class Mover : FlintBehaviour
        {
            public float speed = 2;
            [SerializeField] private int lives = 3;
            [NonSerialized] public int hidden;
            private int secret = 7;
            public static int Shared;
            public readonly int Fixed = 1;
            public int Lives => lives;
            public int Secret => secret + hidden;
            protected override void Update() => Position += new float2(speed, 0);
        }

        private sealed class App : IFlintApp, ISceneApp, IDisposable
        {
            public BehaviourScene Scene { get; private set; }
            public Entity Hero, Rock;

            public void Initialize(World world)
            {
                Scene = new BehaviourScene(world, 16);
                Hero = Scene.Create(new float2(1, 1), "player");
                Scene.Add<Mover>(Hero);
                Rock = Scene.Create(0);
            }

            public void FixedStep(World world, in InputState input, float deltaTime) => Scene.FixedStep(input, deltaTime);
            public void Render(World world, RenderFrame frame) { }
            public void Dispose() => Scene.Dispose();
        }

        private App app;
        private HostLoop loop;
        private PlayModel model;

        [SetUp]
        public void SetUp()
        {
            app = new App();
            loop = new HostLoop(app, 16);
            model = new PlayModel();
            model.Refresh(loop);
        }

        [TearDown]
        public void TearDown()
        {
            model.Dispose();
            loop.Dispose();
            app.Dispose();
        }

        [Test]
        public void TheEntitiesAreListedWithTheirTags_AndCanBeSearched()
        {
            CollectionAssert.AreEqual(new[] { app.Hero, app.Rock }, model.Entities);
            StringAssert.Contains("player", model.Label(app.Hero));
            StringAssert.Contains("Mover", model.Label(app.Hero));
            StringAssert.Contains(app.Rock.Index.ToString(), model.Label(app.Rock));

            model.Filter = "mov";
            model.Refresh(loop);

            CollectionAssert.AreEqual(new[] { app.Hero }, model.Entities);
        }

        [Test]
        public void TheSelectedEntityShowsItsComponentsAndScripts()
        {
            model.Selected = app.Hero;
            model.Refresh(loop);

            Assert.IsTrue(model.Components.OfType<Position2D>().Any());
            Assert.IsInstanceOf<Mover>(model.Scripts.Single());
        }

        [Test]
        public void TheFieldsOfAScriptAreThoseTheUnityInspectorWouldShow()
        {
            var names = PlayModel.FieldsOf(typeof(Mover)).Select(f => f.Name).ToArray();

            CollectionAssert.AreEquivalent(new[] { "speed", "lives" }, names);
        }

        [Test]
        public void AChangedComponentReachesTheGame()
        {
            model.Selected = app.Hero;
            model.Refresh(loop);

            Assert.IsTrue(model.Write(new Position2D { Value = new float2(9, 9) }));
            loop.Frame(1.0 / 60);

            Assert.AreEqual(11, app.Scene.World.Store<Position2D>().Get(app.Hero).Value.x);
        }

        [Test]
        public void ADestroyedSelectionIsForgotten_AndAGameWithoutAScriptSceneStillListsEntities()
        {
            model.Selected = app.Rock;
            app.Scene.World.DestroyEntity(app.Rock);
            model.Refresh(loop);

            Assert.AreEqual(Entity.Null, model.Selected);
            Assert.IsEmpty(model.Components);

            model.Refresh(null);
            Assert.IsEmpty(model.Entities);

            using var bare = new HostLoop(new Bare(), 4);
            bare.World.CreateEntity();
            model.Refresh(bare);
            Assert.AreEqual(1, model.Entities.Count);
        }

        private sealed class Named : IFlintApp, IEntityNames
        {
            public Entity Hero;
            public void Initialize(World world) => Hero = world.CreateEntity();
            public void FixedStep(World world, in InputState input, float deltaTime) { }
            public void Render(World world, RenderFrame frame) { }
            public string NameOf(Entity entity) => entity == Hero ? "hero" : null;
        }

        [Test]
        public void AnAppThatNamesItsEntities_IsListedByThoseNames()
        {
            var game = new Named();
            using var named = new HostLoop(game, 4);
            var other = named.World.CreateEntity();

            model.Refresh(named);

            StringAssert.EndsWith("hero", model.Label(game.Hero));
            Assert.AreEqual("#" + other.Index, model.Label(other));
        }

        private sealed class Bare : IFlintApp
        {
            public void Initialize(World world) { }
            public void FixedStep(World world, in InputState input, float deltaTime) { }
            public void Render(World world, RenderFrame frame) { }
        }

        [Test]
        public void TheWindowPaintsARunningGame_AndGoesBackInIt()
        {
            if (SystemInfo.graphicsDeviceType == GraphicsDeviceType.Null) Assert.Ignore("Needs a graphics device.");
            var apps = new List<App>();
            using var history = new FlintRewind(_ => { apps.Add(new App()); return apps[apps.Count - 1]; },
                new MemorySaveStore(), new RewindSettings { Capacity = 200, EntityCapacity = 16 });
            for (var i = 0; i < 100; i++) history.Frame(1.0 / 60);
            var window = PlayInspector.Open();
            try
            {
                window.Shown = history;
                window.Model.Selected = apps[0].Hero;
                Paint(window);
                CollectionAssert.AreEqual(new[] { apps[0].Hero, apps[0].Rock }, window.Model.Entities);
                Assert.IsNotEmpty(window.Model.Scripts);
                history.Loop.Frame(1.0 / 60);
                StringAssert.Contains("Step", window.Timings(history.Loop));
                Assert.IsNotNull(history.Loop.Profile, "the window measures what it shows");

                history.Loop.Frame(1.0 / 60);
                window.GoBack(40);
                Paint(window);

                Assert.IsTrue(history.Loop.Paused);
                Assert.AreEqual(40, history.Count);
                Assert.AreSame(apps[1], history.App);
                Assert.AreEqual(81, history.App is App again ? again.Scene.World.Store<Position2D>().Get(again.Hero).Value.x : 0);
                window.GoBack(-5);
                Assert.AreEqual(0, history.Count);
            }
            finally
            {
                window.Shown = null;
                window.Close();
            }
        }

        private static void Paint(EditorWindow window)
        {
            window.SendEvent(new Event { type = EventType.Layout });
            window.SendEvent(new Event { type = EventType.Repaint });
        }

        [Test]
        public void TheWindowOpensAndPaintsWithoutAGame()
        {
            if (SystemInfo.graphicsDeviceType == GraphicsDeviceType.Null) Assert.Ignore("Needs a graphics device.");
            var window = PlayInspector.Open();
            try
            {
                Paint(window);
                Assert.IsEmpty(window.Model.Entities);
            }
            finally
            {
                window.Close();
            }
        }
    }
}
