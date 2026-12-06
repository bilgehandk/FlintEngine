using System.IO;
using System.Linq;
using Flint.Core;
using Flint.Host;
using Flint.Tools;
using NUnit.Framework;
using UnityEngine;

namespace Flint.Studio.Tests
{
    public sealed class ScenePlayerTests
    {
        // Uses the committed content of the sample game, which the playground tests keep up to date.
        [Test]
        public void Build_MakesAHostThatPlaysACompiledScene()
        {
            var vSync = QualitySettings.vSyncCount;
            var content = new MemoryAssetProvider();
            // The player loads every atlas of the project.
            foreach (var file in new[] { "arena.scene.bytes", "arcade.atlas.bytes", "playground.atlas.bytes", "pisti.atlas.bytes", "dash.atlas.bytes", "jewels.atlas.bytes", "lucky.atlas.bytes" })
                content.Add(file, File.ReadAllBytes("Assets/StreamingAssets/Flint/" + file));
            // And every model, though this scene is flat.
            ContentCompiler.ModelFiles("Assets/Game/Source", out var meshes, out var materials);
            foreach (var file in meshes.Concat(materials)) content.Add(file, File.ReadAllBytes("Assets/StreamingAssets/Flint/" + file));
            var player = ScenePlayer.Build("arena.scene.bytes", "Assets/Game/Source", "Assets/Game/Generated", content);
            try
            {
                Assert.IsNotNull(player.Host.ViewCamera);
                Assert.IsNotNull(player.Host.SpriteMaterial.mainTexture);
                Assert.IsNotNull(Object.FindAnyObjectByType<AudioListener>());
                player.Host.Loop.Frame(1.0 / 60);
                player.Host.Loop.Frame(1.0 / 60);
                Assert.IsTrue(player.App.Ready);
                Assert.Greater(player.Host.Loop.Sprites.QuadCount, 0);
                Assert.IsNull(player.App.Underlay);
                Assert.AreNotEqual(Entity.Null, player.App.Entity("player"));
            }
            finally
            {
                player.Dispose();
                Assert.AreEqual(vSync, QualitySettings.vSyncCount);
            }

            Assert.IsEmpty(Object.FindObjectsByType<FlintHost>(FindObjectsSortMode.None));
        }

        // Regression: slimes that have a velocity and a tile body flew through the walls and out of the screen in the Game view.
        [Test]
        public void Roamers_StayInsideTheWallsOfTheLevel()
        {
            var content = new MemoryAssetProvider();
            foreach (var file in new[] { "arcade.scene.bytes", "arcade.tilemap.bytes", "arcade.atlas.bytes", "playground.atlas.bytes", "pisti.atlas.bytes", "dash.atlas.bytes", "jewels.atlas.bytes", "lucky.atlas.bytes" })
                content.Add(file, File.ReadAllBytes("Assets/StreamingAssets/Flint/" + file));
            ContentCompiler.ModelFiles("Assets/Game/Source", out var meshes, out var materials);
            foreach (var file in meshes.Concat(materials)) content.Add(file, File.ReadAllBytes("Assets/StreamingAssets/Flint/" + file));
            var player = ScenePlayer.Build("arcade.scene.bytes", "Assets/Game/Source", "Assets/Game/Generated", content);
            try
            {
                for (var i = 0; i < 1500; i++) player.Host.Loop.Frame(1.0 / 60);
                Assert.IsTrue(player.App.Ready);
                var world = player.Host.Loop.World;
                var positions = world.Store<Position2D>();
                foreach (var name in new[] { "slime-a", "slime-b" })
                {
                    var at = positions.Get(player.App.Entity(name)).Value;
                    Assert.That(at.x, Is.InRange(-10f, 10f), name);
                    Assert.That(at.y, Is.InRange(-6f, 6f), name);
                }
            }
            finally
            {
                player.Dispose();
            }
        }

        // Regression: the player could not collect the coin of the arcade scene: a standing collider was a wall, so the coin
        // pushed the hero back and stayed where it was. A round collider that stands is a pickup: it jumps to a free place.
        [Test]
        public void ACoin_IsCollectedAndAppearsElsewhere()
        {
            var content = new MemoryAssetProvider();
            foreach (var file in new[] { "arcade.scene.bytes", "arcade.tilemap.bytes", "arcade.atlas.bytes", "playground.atlas.bytes", "pisti.atlas.bytes", "dash.atlas.bytes", "jewels.atlas.bytes", "lucky.atlas.bytes" })
                content.Add(file, File.ReadAllBytes("Assets/StreamingAssets/Flint/" + file));
            ContentCompiler.ModelFiles("Assets/Game/Source", out var meshes, out var materials);
            foreach (var file in meshes.Concat(materials)) content.Add(file, File.ReadAllBytes("Assets/StreamingAssets/Flint/" + file));
            var player = ScenePlayer.Build("arcade.scene.bytes", "Assets/Game/Source", "Assets/Game/Generated", content);
            try
            {
                for (var i = 0; i < 3; i++) player.Host.Loop.Frame(1.0 / 60);
                var positions = player.Host.Loop.World.Store<Position2D>();
                var coin = player.App.Entity("coin");
                var hero = player.App.Entity("player");
                var before = positions.Get(coin).Value;
                positions.Get(hero).Value = before;
                for (var i = 0; i < 3; i++) player.Host.Loop.Frame(1.0 / 60);

                var after = positions.Get(coin).Value;
                Assert.AreEqual(1, player.App.CoinsCollected);
                Assert.Greater(Unity.Mathematics.math.distance(after, before), 1f, "the coin moved");
                Assert.Greater(Unity.Mathematics.math.distance(after, positions.Get(hero).Value), 2f, "away from the hero");
                Assert.That(after.x, Is.InRange(-10f, 10f));
                Assert.That(after.y, Is.InRange(-6f, 6f));
            }
            finally
            {
                player.Dispose();
            }
        }

        // Regression: trying a scene saved vSync off into the project's quality settings.
        [Test]
        public void Dispose_PutsBackTheSettingsTheHostChanged()
        {
            var vSync = QualitySettings.vSyncCount;
            var rate = Application.targetFrameRate;
            try
            {
                QualitySettings.vSyncCount = 1;
                Application.targetFrameRate = 30;
                var content = new MemoryAssetProvider();
                ScenePlayer.Build("arena.scene.bytes", "Assets/Game/Source", "Assets/Game/Generated", content).Dispose();
                Assert.AreEqual(1, QualitySettings.vSyncCount);
                Assert.AreEqual(30, Application.targetFrameRate);
            }
            finally
            {
                QualitySettings.vSyncCount = vSync;
                Application.targetFrameRate = rate;
            }
        }

        [Test]
        public void Build_WithoutATexture_ExplainsWhatToDo()
        {
            var error = Assert.Throws<FlintAssetException>(() =>
                ScenePlayer.Build("arena.scene.bytes", "Assets/Game/Source", "Assets/Game/NoSuchFolder", new MemoryAssetProvider()));
            StringAssert.Contains("Compile", error.Message);
        }
    }
}
