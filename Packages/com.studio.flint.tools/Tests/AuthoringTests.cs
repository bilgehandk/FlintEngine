using System;
using System.Collections.Generic;
using Flint.Core;
using Flint.Host;
using Flint.TestSupport;
using NUnit.Framework;
using Unity.Mathematics;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;
using Collider2D = Flint.Core.Collider2D;

namespace Flint.Tools.Tests
{
    public sealed class AuthoringTests
    {
        [Serializable]
        private sealed class Mover : FlintBehaviour
        {
            public float speed = 1;
            public FlintPrefabRef spark;
            public List<int> path = new List<int>();
            [NonSerialized] public int awoken;

            protected override void Awake() => awoken++;

            protected override void Update()
            {
                Position += new float2(speed, 0) * Time.deltaTime;
                if (Input.GetButtonDown(InputButton.Primary)) Instantiate(spark, Position);
                speed += 0;
            }

            public Entity Spawn(float2 at) => Instantiate(spark, at);
        }

        [Serializable]
        private sealed class Spark : FlintBehaviour
        {
            public float life = 3;
            protected override void Update() => life -= Time.deltaTime;
        }

        private sealed class Pressing : IInputSource
        {
            public RawInput Next;

            public void Poll(ref RawInput input)
            {
                input = Next;
                Next.Pressed = 0;
            }
        }

        private const string Folder = "Assets/FlintAuthoringTestTemp";
        private readonly List<GameObject> made = new List<GameObject>();
        private FlintSceneApp app;
        private HostLoop loop;
        private Pressing input;

        [TearDown]
        public void TearDown()
        {
            loop?.Dispose();
            app?.Dispose();
            loop = null;
            app = null;
            foreach (var item in made)
                if (item != null) UnityEngine.Object.DestroyImmediate(item);
            made.Clear();
            if (AssetDatabase.IsValidFolder(Folder)) AssetDatabase.DeleteAsset(Folder);
        }

        private static Sprite NamedSprite(string name)
        {
            var sprite = Sprite.Create(Texture2D.whiteTexture, new Rect(0, 0, 4, 4), Vector2.one * 0.5f);
            sprite.name = name;
            return sprite;
        }

        private FlintEntity Make(string name, Vector3 at = default, params FlintBehaviour[] behaviours)
        {
            var item = new GameObject(name);
            made.Add(item);
            item.transform.position = at;
            var entity = item.AddComponent<FlintEntity>();
            entity.behaviours.AddRange(behaviours);
            return entity;
        }

        private string SparkPrefab()
        {
            if (!AssetDatabase.IsValidFolder(Folder)) AssetDatabase.CreateFolder("Assets", "FlintAuthoringTestTemp");
            var source = Make("Spark", default, new Spark { life = 7 });
            source.sprite = NamedSprite("spark");
            source.entityTag = "spark";
            var path = Folder + "/Spark.prefab";
            PrefabUtility.SaveAsPrefabAsset(source.gameObject, path);
            UnityEngine.Object.DestroyImmediate(source.gameObject);
            return AssetDatabase.AssetPathToGUID(path);
        }

        private void Start(FlintLevelData level)
        {
            var atlas = new SpriteAtlas(8, 8, new[]
            {
                new Flint.Core.NamedSprite("hero", new SpriteInfo { Uv = new float4(0, 0, 0.5f, 1), Size = 1, Pivot = 0.5f }),
                new Flint.Core.NamedSprite("spark", new SpriteInfo { Uv = new float4(0.5f, 0, 1, 1), Size = 1, Pivot = 0.5f }),
            });
            var assets = new MemoryAssetProvider();
            assets.Add("t.atlas.bytes", atlas.ToBytes());
            app = new FlintSceneApp(assets, new MemorySaveStore(), new GameFiles { Atlas = "t.atlas.bytes", Capacity = 64 }, level,
                new Camera2D(new float2(1, 2), 4));
            input = new Pressing();
            loop = new HostLoop(app, 256, spriteCapacity: 256, input: input);
            Frames(2);
        }

        private void Frames(int count)
        {
            for (var i = 0; i < count; i++) loop.Frame(1.0 / 60);
        }

        // A rotated object reports its scale with a rounding error.
        private static void Near(float2 expected, float2 actual) => Assert.Less(math.distance(expected, actual), 1e-4f, $"{actual}");

        [Test]
        public void Bake_TakesTheTransformTheSpriteAndTheColliderOfEveryEntity()
        {
            var hero = Make("Hero", new Vector3(2, -1, 5));
            hero.transform.localScale = new Vector3(2, 3, 1);
            hero.transform.eulerAngles = new Vector3(0, 0, 90);
            hero.sprite = NamedSprite("hero");
            hero.color = new Color32(255, 0, 0, 128);
            hero.sortingOrder = 4;
            hero.entityTag = "hero";
            hero.collision.shape = FlintShape.Box;
            hero.collision.size = new Vector2(1, 0.5f);
            hero.collision.layers = 2;
            hero.tileBody = true;
            hero.bodySize = new Vector2(1, 1);
            hero.velocity = new Vector2(0, 1);

            Start(FlintBaker.Bake(new[] { hero }));

            var scene = app.Scene;
            var entity = scene.FindWithTag("hero");
            var world = loop.World;
            // One step of two frames has moved it by its velocity.
            Assert.AreEqual(2, scene.PositionOf(entity).x, 1e-4f);
            var sprite = world.Store<Sprite2D>().Get(entity);
            Assert.AreEqual("hero", scene.Sprites.NameOf(sprite.Sprite));
            Assert.AreEqual(0x800000FFu, sprite.Color);
            Assert.AreEqual(4, sprite.Layer);
            Near(new float2(2, 3), sprite.Scale);
            Assert.AreEqual(math.PI / 2, sprite.Rotation, 1e-4f);
            var collider = world.Store<Collider2D>().Get(entity);
            Near(new float2(1, 0.75f), collider.HalfSize); // half the size, times the scale
            Assert.AreEqual(2u, collider.Layers);
            Near(new float2(1, 1.5f), world.Store<TileBody2D>().Get(entity).HalfSize);
            Assert.AreEqual(new float2(1, 2), scene.Camera.Center);
            Assert.AreEqual(4, scene.Camera.HalfHeight);
        }

        [Test]
        public void Bake_CopiesInspectorFields_AndPlayingDoesNotChangeTheLevel()
        {
            var mover = new Mover { speed = 6 };
            mover.path.Add(3);
            var level = FlintBaker.Bake(new[] { Make("a", default, mover, new Spark()), Make("b", Vector3.up, new Mover { speed = -6 }) });
            Assert.AreNotSame(mover, level.entities[0].behaviours[0]);
            mover.speed = 100;

            Start(level);
            var all = loop.World.Store<Position2D>();
            var first = app.Scene.GetBehaviour<Mover>(all.EntityAt(0));
            Assert.AreEqual(6, first.speed);
            CollectionAssert.AreEqual(new[] { 3 }, first.path);
            Assert.AreEqual(1, first.awoken);
            Assert.IsNotNull(app.Scene.GetBehaviour<Spark>(first.Entity));
            first.path.Add(9);
            first.speed = 0;
            Assert.AreEqual(6, ((Mover)level.entities[0].behaviours[0]).speed);
            Assert.AreEqual(1, ((Mover)level.entities[0].behaviours[0]).path.Count);

            app.Restart();
            Frames(3);
            Assert.AreEqual(6, app.Scene.GetBehaviour<Mover>(all.EntityAt(0)).speed);
            Assert.AreEqual(2, loop.World.EntityCount);
        }

        [Test]
        public void APrefabField_IsBakedWithTheScene_AndInstantiates()
        {
            var guid = SparkPrefab();
            var level = FlintBaker.Bake(new[] { Make("a", default, new Mover { spark = new FlintPrefabRef { guid = guid } }) });
            Assert.AreEqual(1, level.prefabs.Count);

            Start(level);
            input.Next.Pressed = input.Next.Held = RawInput.Bit(InputButton.Primary);
            Frames(2);
            var spark = app.Scene.FindWithTag("spark");
            Assert.AreNotEqual(Entity.Null, spark);
            Assert.Greater(app.Scene.GetBehaviour<Spark>(spark).life, 6.5f);
        }

        [Test]
        public void SpawningAPrewarmedBakedPrefab_AllocatesNothing()
        {
            var guid = SparkPrefab();
            Start(FlintBaker.Bake(new[] { Make("a", default, new Mover { spark = new FlintPrefabRef { guid = guid } }) }));
            var mover = app.Scene.GetBehaviour<Mover>(loop.World.Store<Position2D>().EntityAt(0));
            app.Scene.Prewarm(mover.spark, 8);
            Action step = () =>
            {
                app.Scene.Destroy(mover.Spawn(0), 0.02f);
                app.Scene.FixedStep(default, 1f / 60);
            };
            AllocAssert.Zero(step, 100, warmup: 20);
        }

        [Test]
        public void Bake_RefusesWhatItCannotBake_AndNamesTheObject()
        {
            var broken = Make("Broken thing");
            broken.behaviours.Add(null);
            StringAssert.Contains("Broken thing", Assert.Throws<FlintAssetException>(() => FlintBaker.Bake(new[] { broken })).Message);

            var missing = Make("Wrong prefab", default, new Mover { spark = new FlintPrefabRef { guid = "0123456789abcdef0123456789abcdef" } });
            StringAssert.Contains("Wrong prefab", Assert.Throws<FlintAssetException>(() => FlintBaker.Bake(new[] { missing })).Message);

            Assert.Throws<ArgumentNullException>(() => FlintBaker.Bake(null));
        }

        [Test]
        public void Scripts_AreFoundAndAddedByClass()
        {
            var entity = Make("a");
            CollectionAssert.Contains(FlintAuthoring.ScriptTypes(), typeof(Mover));
            Assert.IsFalse(FlintAuthoring.IsScript(typeof(FlintBehaviour)));
            Assert.IsFalse(FlintAuthoring.IsScript(typeof(string)));
            var added = FlintAuthoring.AddScript(entity, typeof(Mover));
            Assert.AreSame(added, entity.behaviours[0]);
            Assert.Throws<ArgumentException>(() => FlintAuthoring.AddScript(entity, typeof(string)));
            Assert.Throws<ArgumentNullException>(() => FlintAuthoring.AddScript(null, typeof(Mover)));
            Assert.Throws<ArgumentException>(() => FlintAuthoring.Reference(entity.gameObject));
        }

        [Test]
        public void APngInAnAtlasFolder_ImportsAsASprite_WithTheAtlasScale()
        {
            AssetDatabase.CreateFolder("Assets", "FlintAuthoringTestTemp");
            AssetDatabase.CreateFolder(Folder, "x.atlas");
            System.IO.File.WriteAllText(Folder + "/x.atlas/atlas.json", "{ \"pixelsPerUnit\": 8 }");
            var texture = new Texture2D(8, 8);
            System.IO.File.WriteAllBytes(Folder + "/x.atlas/dot.png", texture.EncodeToPNG());
            UnityEngine.Object.DestroyImmediate(texture);
            AssetDatabase.Refresh();
            var sprite = AssetDatabase.LoadAssetAtPath<Sprite>(Folder + "/x.atlas/dot.png");
            Assert.IsNotNull(sprite);
            Assert.AreEqual(8, sprite.pixelsPerUnit);
        }

        [Test]
        public void ANewSceneHasItsHostAndCameraWired()
        {
            var scene = EditorSceneManager.NewPreviewScene();
            var materialPath = Folder + "/m.mat";
            try
            {
                if (!AssetDatabase.IsValidFolder(Folder)) AssetDatabase.CreateFolder("Assets", "FlintAuthoringTestTemp");
                var root = FlintAuthoring.CreateSceneObjects(materialPath);
                made.Add(root.gameObject);
                made.Add(root.viewCamera.gameObject);
                var host = root.GetComponent<FlintHost>();
                Assert.AreSame(root, host.SceneRoot);
                Assert.AreSame(root.viewCamera, host.ViewCamera);
                Assert.IsNotNull(host.SpriteMaterial);
                using var game = root.CreateApp();
                Assert.IsNotNull(game);
            }
            finally
            {
                EditorSceneManager.ClosePreviewScene(scene);
            }
        }

        [Test]
        public void BakingAScene_MovesItsEntitiesIntoTheRoot()
        {
            var scene = EditorSceneManager.NewPreviewScene();
            try
            {
                var root = new GameObject("Flint").AddComponent<FlintSceneRoot>();
                var camera = new GameObject("Camera").AddComponent<Camera>();
                camera.orthographic = true;
                camera.orthographicSize = 7;
                camera.transform.position = new Vector3(3, 1, -10);
                root.viewCamera = camera;
                var parent = new GameObject("Group");
                var child = new GameObject("Child").AddComponent<FlintEntity>();
                child.transform.SetParent(parent.transform);
                parent.transform.position = new Vector3(1, 1, 0);
                child.transform.localPosition = new Vector3(1, 0, 0);
                var second = new GameObject("Second").AddComponent<FlintEntity>();
                foreach (var item in new[] { root.gameObject, camera.gameObject, parent, second.gameObject })
                    SceneManager.MoveGameObjectToScene(item, scene);

                FlintBaker.BakeScene(scene);

                Assert.AreEqual(2, root.level.entities.Count);
                Assert.AreEqual("Child", root.level.entities[0].name);
                Assert.AreEqual(new Vector2(2, 1), root.level.entities[0].position);
                Assert.AreEqual("Second", root.level.entities[1].name);
                Assert.AreEqual(new Vector2(3, 1), root.cameraCenter);
                Assert.AreEqual(7, root.cameraHalfHeight);
                foreach (var item in scene.GetRootGameObjects())
                    Assert.IsEmpty(item.GetComponentsInChildren<FlintEntity>(true), "authoring objects stay in the editor");
            }
            finally
            {
                EditorSceneManager.ClosePreviewScene(scene);
            }
        }
    }
}
