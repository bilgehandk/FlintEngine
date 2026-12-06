using System;
using Flint.TestSupport;
using NUnit.Framework;
using Unity.Collections;
using Unity.Mathematics;

namespace Flint.Core.Tests
{
    public sealed class SceneStageTests
    {
        private World world;
        private ComponentSchema schema;
        private ComponentStore<Position2D> positions;
        private ComponentStore<PreviousPosition2D> previous;
        private ComponentStore<Velocity2D> velocities;
        private SceneStage stage;

        [SetUp]
        public void SetUp()
        {
            world = new World(64);
            schema = ComponentSchema.CreateStandard();
            schema.RegisterStores(world, 64);
            positions = world.Store<Position2D>();
            previous = world.Store<PreviousPosition2D>();
            velocities = world.Store<Velocity2D>();
            stage = new SceneStage(world);
        }

        [TearDown]
        public void TearDown() => world.Dispose();

        private SceneTemplate Template(string entities) =>
            SceneAsset.Load(SceneJson.Compile("{\"format\":\"flint.scene\",\"version\":1,\"entities\":[" + entities + "]}", schema))
                .Bind(world, schema);

        private static string Entity(string name, float x, string more = "") =>
            "{\"name\":\"" + name + "\",\"components\":{\"flint.position\":{\"Value\":[" + x + ",0]}" + more + "}}";

        private const string Persistent = ",\"flint.persistent\":{}";
        private const string Moving = ",\"flint.velocity\":{\"Value\":[1,0]}";

        [Test]
        public void CollectEntities_ListsExactlyTheLivingOnes()
        {
            var a = world.CreateEntity();
            var b = world.CreateEntity();
            var c = world.CreateEntity();
            world.DestroyEntity(b);
            using var list = new NativeList<Entity>(8, Allocator.Temp);
            list.Add(b);
            world.CollectEntities(list);
            CollectionAssert.AreEqual(new[] { a, c }, list.AsArray().ToArray(), "the list holds only what lives now");
        }

        [Test]
        public void Show_CreatesTheScene_AndRemovesEverythingElse()
        {
            using var first = Template(Entity("a", 1) + "," + Entity("b", 2));
            using var second = Template(Entity("c", 3));
            var spawned = world.CreateEntity();
            var shown = stage.Show(first);
            Assert.IsFalse(world.IsAlive(spawned), "what code created goes too");
            Assert.AreEqual(2, world.EntityCount);
            var a = shown[0];
            shown = stage.Show(second);
            Assert.IsFalse(world.IsAlive(a));
            Assert.AreEqual(1, world.EntityCount);
            Assert.AreEqual(3, positions.Get(shown[0]).Value.x);
        }

        [Test]
        public void PersistentEntities_Stay_WithTheirComponents()
        {
            using var village = Template(Entity("hero", 1, Persistent + Moving) + "," + Entity("tree", 2));
            using var cave = Template(Entity("bat", 5));
            var hero = stage.Show(village)[0];
            velocities.Get(hero).Value = new float2(9, 0);
            var companion = world.CreateEntity();
            world.Store<Persistent2D>().Add(companion, default);
            stage.Show(cave);
            Assert.IsTrue(world.IsAlive(hero));
            Assert.IsTrue(world.IsAlive(companion));
            Assert.AreEqual(9, velocities.Get(hero).Value.x);
            Assert.AreEqual(3, world.EntityCount);
        }

        [Test]
        public void ASceneThatNamesAKeptEntity_MovesItThere_InsteadOfMakingAnother()
        {
            using var village = Template(Entity("hero", 1, Persistent + Moving));
            using var cave = Template(Entity("bat", 5) + "," + Entity("hero", -4, Persistent + Moving));
            var hero = stage.Show(village)[0];
            previous.Add(hero, new PreviousPosition2D { Value = new float2(1, 0) });
            velocities.Get(hero).Value = new float2(9, 0);
            var shown = stage.Show(cave);
            Assert.AreEqual(hero, shown[1], "the kept entity takes the place of the scene's own");
            Assert.AreEqual(2, world.EntityCount);
            Assert.AreEqual(-4, positions.Get(hero).Value.x, "the scene says where it appears");
            Assert.AreEqual(-4, previous.Get(hero).Value.x, "without being drawn on the way");
            Assert.AreEqual(9, velocities.Get(hero).Value.x, "everything else is its own");

            shown = stage.Show(village);
            Assert.AreEqual(hero, shown[0]);
            Assert.AreEqual(1, positions.Get(hero).Value.x);
        }

        [Test]
        public void AKeptEntityThatDied_IsMadeAgain()
        {
            using var village = Template(Entity("hero", 1, Persistent));
            var hero = stage.Show(village)[0];
            world.DestroyEntity(hero);
            var again = stage.Show(village)[0];
            Assert.AreNotEqual(hero, again);
            Assert.IsTrue(world.IsAlive(again));
        }

        [Test]
        public void Clear_RemovesEverything_AlsoTheKept()
        {
            using var village = Template(Entity("hero", 1, Persistent) + "," + Entity("tree", 2));
            var hero = stage.Show(village)[0];
            stage.Clear();
            Assert.AreEqual(0, world.EntityCount);
            Assert.AreNotEqual(hero, stage.Show(village)[0]);
        }

        [Test]
        public void Changing_AllocatesNothing()
        {
            using var village = Template(Entity("hero", 1, Persistent) + "," + Entity("tree", 2));
            using var cave = Template(Entity("hero", 3, Persistent) + "," + Entity("bat", 5));
            stage.Show(village);
            AllocAssert.Zero(() =>
            {
                stage.Show(cave);
                stage.Show(village);
            });
        }

        [Test]
        public void Arguments_AreChecked()
        {
            Assert.Throws<ArgumentNullException>(() => new SceneStage(null));
            Assert.Throws<ArgumentNullException>(() => stage.Show(null));
            using var other = new World(4);
            var foreign = new SceneStage(other);
            using var village = Template(Entity("hero", 1));
            Assert.Throws<ArgumentException>(() => foreign.Show(village));
        }
    }
}
