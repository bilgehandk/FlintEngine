using System.IO;
using Flint.Core;
using Flint.Host;
using Flint.Tools;
using Game.Editor;
using Game.Gems;
using NUnit.Framework;
using Unity.Mathematics;
using UnityEditor.SceneManagement;

namespace Game.Tests
{
    /// <summary>The authored sample, played from the committed scene.</summary>
    public sealed class GemsTests
    {
        private FlintSceneApp app;
        private HostLoop loop;

        [SetUp]
        public void SetUp()
        {
            var assets = new MemoryAssetProvider();
            foreach (var file in new[] { "arcade.atlas.bytes", "arcade.anim.bytes", "arcade.font.bytes", "arcade.tilemap.bytes" })
                assets.Add(file, File.ReadAllBytes("Assets/StreamingAssets/Flint/" + file));
            var scene = EditorSceneManager.OpenPreviewScene(GemsSetup.ScenePath);
            try
            {
                FlintBaker.BakeScene(scene);
                FlintSceneRoot root = null;
                foreach (var item in scene.GetRootGameObjects())
                    root = root != null ? root : item.GetComponent<FlintSceneRoot>();
                app = root.CreateApp(assets, new MemorySaveStore());
                loop = new HostLoop(app, 256, spriteCapacity: 1024) { Screen = ScreenInfo.FromPixels(1600, 900) };
                Frames(3);
            }
            finally
            {
                EditorSceneManager.ClosePreviewScene(scene);
            }
        }

        [TearDown]
        public void TearDown()
        {
            loop?.Dispose();
            app?.Dispose();
        }

        private void Frames(int count)
        {
            for (var i = 0; i < count; i++) loop.Frame(1.0 / 60);
        }

        private int Gems()
        {
            var colliders = loop.World.Store<Flint.Core.Collider2D>();
            var found = 0;
            for (var i = 0; i < colliders.Count; i++)
                if (app.Scene.CompareTag(colliders.EntityAt(i), "gem")) found++;
            return found;
        }

        [Test]
        public void Gems_TheSceneComesUpAsDrawn_WithSpawnedGems()
        {
            Assert.AreEqual(3, Gems());
            Assert.AreEqual(7.2f, app.Scene.Camera.HalfHeight, 1e-4f);
            var keeper = app.Scene.GetBehaviour<GemKeeper>(app.Scene.FindWithTag("keeper"));
            Assert.AreEqual(0, keeper.score);
            Assert.Greater(loop.Sprites.QuadCount, 200);
            var walls = app.Scene.Level.Collision;
            var colliders = loop.World.Store<Flint.Core.Collider2D>();
            for (var i = 0; i < colliders.Count; i++)
                if (app.Scene.CompareTag(colliders.EntityAt(i), "gem"))
                    Assert.IsFalse(walls.IsSolid(walls.CellAt(app.Scene.PositionOf(colliders.EntityAt(i)))), "a gem inside a wall");
        }

        [Test]
        public void Gems_TakingAGem_ScoresAndBringsAnother()
        {
            var keeper = app.Scene.GetBehaviour<GemKeeper>(app.Scene.FindWithTag("keeper"));
            var hero = loop.World.Store<TileBody2D>().EntityAt(0);
            Assert.IsNotNull(app.Scene.GetBehaviour<GemHero>(hero));
            app.Scene.Teleport(hero, app.Scene.PositionOf(app.Scene.FindWithTag("gem")));
            Frames(2);
            Assert.GreaterOrEqual(keeper.score, 1);
            Assert.AreEqual(3, Gems());
        }
    }
}
