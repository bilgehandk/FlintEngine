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
