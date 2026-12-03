using System;
using System.Collections.Generic;
using System.Linq;
using NUnit.Framework;
using Unity.Mathematics;

namespace Flint.Core.Tests
{
    // What a script can reach besides the callbacks of BehaviourTests.
    public sealed class BehaviourReachTests
    {
        private const float Step = 1f / 60;

        private sealed class Script : FlintBehaviour
        {
            public Action<Script> OnUpdate;
            public FlintInput I => Input;
            public SceneRandom R => Random;
            public FlintTimers Clock => Timer;
            public float2 V => Velocity;
            public ref float2 P => ref Position;
            public void Jump(float2 to) => Teleport(to);
            protected override void Update() => OnUpdate?.Invoke(this);
        }

        private World world;
        private BehaviourScene scene;

        [SetUp]
        public void SetUp()
        {
            world = new World(64);
            scene = new BehaviourScene(world, 2);
        }

        [TearDown]
        public void TearDown()
        {
            scene.Dispose();
            world.Dispose();
        }

        private Script Add(float2 at = default) => scene.Add<Script>(scene.Create(at));

        [Test]
        public void AScriptSeesTheWholeInput_AndItsGestures()
        {
            var script = Add();
            var gestures = new List<GestureKind>();
            var held = 0;
            script.OnUpdate = s =>
            {
                if (s.I.State.IsHeld(InputButton.Pointer)) held++;
                if (s.I.TryGetGesture(out var gesture)) gestures.Add(gesture.Kind);
            };
            var down = new InputState { Pointer = 0.5f, Held = RawInput.Bit(InputButton.Pointer), Pressed = RawInput.Bit(InputButton.Pointer) };
            var up = new InputState { Pointer = 0.5f, Released = RawInput.Bit(InputButton.Pointer) };

            scene.FixedStep(down, Step);
            scene.FixedStep(up, Step);
            scene.FixedStep(default, Step);

            Assert.AreEqual(1, held);
            CollectionAssert.AreEqual(new[] { GestureKind.Tap }, gestures);
        }

        [Test]
        public void SceneRandom_RepeatsWithItsSeed()
        {
            var script = Add();
            using var other = new World(4);
            using var twin = new BehaviourScene(other, 4);
            var second = twin.Add<Script>(twin.Create(0));
            var mine = Enumerable.Range(0, 8).ToArray();
            var theirs = Enumerable.Range(0, 8).ToArray();

            var first = script.R.value;
            script.R.Shuffle(mine);

            Assert.That(first, Is.InRange(0f, 0.9999999f));
            Assert.AreEqual(first, second.R.value);
            second.R.Shuffle(theirs);
            CollectionAssert.AreEqual(mine, theirs);
            CollectionAssert.AreEquivalent(Enumerable.Range(0, 8), mine);
        }

        [Test]
        public void WithoutAVelocityAnEntityStands_AndATeleportIsNotInterpolated()
        {
            var script = Add(new float2(1, 1));
            Assert.AreEqual(float2.zero, script.V);

            script.Jump(new float2(9, 9));

            Assert.AreEqual(new float2(9, 9), script.P);
            Assert.AreEqual(new float2(9, 9), world.Store<PreviousPosition2D>().Get(script.Entity).Value);
        }

        [Test]
        public void ABehaviourOnABareEntity_GivesItAPosition_AndFarEntitiesAreCovered()
        {
            // More entities than the scene was made for.
            for (var i = 0; i < 20; i++) world.CreateEntity();
            var bare = world.CreateEntity();

            var script = scene.Add<Script>(bare);
            scene.SetTag(bare, "far");

            Assert.IsTrue(world.Store<Position2D>().Has(bare));
            Assert.AreEqual(bare, scene.FindWithTag("far"));
            Assert.AreSame(script, scene.GetBehaviour<Script>(bare));
        }

        [Test]
        public void AnEntityMadeAndDestroyedInOneStep_NeverRuns()
        {
            var maker = Add();
            Script made = null;
            var ran = 0;
            maker.OnUpdate = s =>
            {
                if (made != null) return;
                var entity = scene.Create(0);
                made = scene.Add<Script>(entity);
                made.OnUpdate = _ => ran++;
                scene.Destroy(entity);
            };

            for (var i = 0; i < 3; i++) scene.FixedStep(default, Step);

            Assert.AreEqual(0, ran);
            Assert.AreEqual(1, scene.Count);
        }

        [Test]
        public void ARingingTimerWithoutAHandler_DoesNothing()
        {
            var script = scene.Add<Mute>(scene.Create(0));
            script.Ring();
            Assert.DoesNotThrow(() =>
            {
                for (var i = 0; i < 3; i++) scene.FixedStep(default, Step);
            });
        }

        private sealed class Mute : FlintBehaviour
        {
            public void Ring() => Timer.After(0.01f, 1);
        }

        [Test]
        public void MusicFollowsTheScene_AndTheSwitch()
        {
            var catalog = new SoundCatalog(new[] { "theme" }, new[] { 10f });
            var player = new MusicPlayer();
            scene.Sounds = catalog;
            scene.Music = player;
            Assert.IsTrue(catalog.TryFind("theme", out var theme));

            scene.PlayMusic("no such track");
            Assert.AreEqual(default(SoundId), player.Current);
            scene.PlayMusic("theme", 0.5f);
            Assert.AreEqual(theme, player.Current);
            scene.StopMusic();
            Assert.AreEqual(default(SoundId), player.Current);
        }

        [Test]
        public void APrefabPartSetTwice_IsTheLastOne()
        {
            var prefab = new FlintPrefab("rock").With(Collider2D.Circle(1)).With(Collider2D.Circle(3));

            var entity = scene.Instantiate(prefab, 0);

            Assert.AreEqual(3, world.Store<Collider2D>().Get(entity).HalfSize.x);
        }

        [Test]
        public void WithALevel_WhatHasNoBodyStillFliesThroughTheWalls()
        {
            var library = new SpriteLibrary();
            library.Add("wall", new SpriteInfo { Uv = 1, Size = 1, Pivot = 0.5f });
            var asset = TileMapAsset.Load(TileMapJson.Compile(
                @"{ ""format"": ""flint.tilemap"", ""version"": 1, ""tileSize"": 1, ""tiles"": [ { ""sprite"": ""wall"", ""solid"": true } ], ""rows"": [ ""..0"" ] }"));
            using var map = TileLevel.Create(asset, library);
            scene.Level = map;
            var entity = scene.Create(asset.Origin + new float2(0.5f, 0.5f));
            world.Store<Velocity2D>().Add(entity, new Velocity2D { Value = new float2(60, 0) });

            for (var i = 0; i < 3; i++) scene.FixedStep(default, Step);

            Assert.AreEqual(asset.Origin.x + 3.5f, world.Store<Position2D>().Get(entity).Value.x, 1e-4f);
        }
    }
}
