using System;
using Flint.TestSupport;
using NUnit.Framework;
using Unity.Jobs;
using Unity.Mathematics;

namespace Flint.Core.Tests
{
    public sealed class HierarchyTests
    {
        private World world;
        private Hierarchy2D hierarchy;
        private ComponentStore<Child2D> children;
        private ComponentStore<Position2D> positions;
        private ComponentStore<Sprite2D> sprites;

        [SetUp]
        public void SetUp()
        {
            world = new World(16);
            hierarchy = new Hierarchy2D(16);
            children = world.Register<Child2D>(16);
            positions = world.Register<Position2D>(16);
            sprites = world.Register<Sprite2D>(16);
        }

        [TearDown]
        public void TearDown()
        {
            hierarchy.Dispose();
            world.Dispose();
        }

        private Entity At(float x, float y)
        {
            var entity = world.CreateEntity();
            positions.Add(entity, new Position2D { Value = new float2(x, y) });
            return entity;
        }

        private Entity Shown(float x, float y, float rotation = 0, float sx = 1, float sy = 1)
        {
            var entity = At(x, y);
            sprites.Add(entity, new Sprite2D { Rotation = rotation, Scale = new float2(sx, sy), Color = uint.MaxValue });
            return entity;
        }

        private void Resolve() => hierarchy.Resolve(children, positions, sprites);

        private void Near(float2 expected, float2 actual)
        {
            Assert.AreEqual(expected.x, actual.x, 1e-5f, $"x of {actual}");
            Assert.AreEqual(expected.y, actual.y, 1e-5f, $"y of {actual}");
        }

        [Test]
        public void Child_FollowsItsParent()
        {
            var parent = At(3, 4);
            var child = At(0, 0);
            children.Add(child, Child2D.Of(parent, new float2(1, -2)));
            Resolve();
            Near(new float2(4, 2), positions.Get(child).Value);
            positions.Get(parent).Value = new float2(10, 10);
            Resolve();
            Near(new float2(11, 8), positions.Get(child).Value);
        }

        [Test]
        public void Child_TurnsAndGrowsWithItsParent()
        {
            var parent = Shown(1, 1, math.PI / 2, 2, 2);
            var child = Shown(0, 0);
            var local = Child2D.Of(parent, new float2(1, 0));
            local.Rotation = 0.25f;
            local.Scale = new float2(0.5f, 3);
            children.Add(child, local);
            Resolve();
            Near(new float2(1, 3), positions.Get(child).Value);
            Assert.AreEqual(math.PI / 2 + 0.25f, sprites.Get(child).Rotation, 1e-5f);
            Near(new float2(1, 6), sprites.Get(child).Scale);
        }

        [Test]
        public void MirroredParent_MirrorsOffsetAndTurn()
        {
            var parent = Shown(0, 0, 0, -1, 1);
            var child = Shown(0, 0);
            var local = Child2D.Of(parent, new float2(2, 1));
            local.Rotation = 0.5f;
            children.Add(child, local);
            Resolve();
            Near(new float2(-2, 1), positions.Get(child).Value);
            Assert.AreEqual(-0.5f, sprites.Get(child).Rotation, 1e-5f);
            Near(new float2(-1, 1), sprites.Get(child).Scale);
        }

        [Test]
        public void Descendants_ResolveWhateverTheStorageOrder()
        {
            var root = Shown(10, 0);
            var middle = At(0, 0);
            var leaf = Shown(0, 0);
            children.Add(leaf, Child2D.Of(middle, new float2(1, 0)));
            var turned = Child2D.Of(root, new float2(0, 5));
            turned.Rotation = math.PI / 2;
            children.Add(middle, turned);
            Resolve();
            Near(new float2(10, 5), positions.Get(middle).Value);
            // The pivot in between has no sprite and still passes its turn on.
            Near(new float2(10, 6), positions.Get(leaf).Value);
            Assert.AreEqual(math.PI / 2, sprites.Get(leaf).Rotation, 1e-5f);
        }

        [Test]
        public void Cycle_IsLeftAlone_AndCounted()
        {
            var a = At(1, 1);
            var b = At(2, 2);
            var below = At(3, 3);
            children.Add(below, Child2D.Of(a, 1));
            children.Add(a, Child2D.Of(b, 1));
            children.Add(b, Child2D.Of(a, 1));
            var parent = At(0, 0);
            var good = At(9, 9);
            children.Add(good, Child2D.Of(parent, 1));
            Resolve();
            Assert.AreEqual(3, hierarchy.Unresolved);
            Near(new float2(1, 1), positions.Get(a).Value);
            Near(new float2(3, 3), positions.Get(below).Value);
            Near(new float2(1, 1), positions.Get(good).Value);
        }

        [Test]
        public void OwnParent_IsACycle()
        {
            var a = At(1, 1);
            children.Add(a, Child2D.Of(a, 1));
            Resolve();
            Assert.AreEqual(1, hierarchy.Unresolved);
            Near(new float2(1, 1), positions.Get(a).Value);
        }

        [Test]
        public void LostParent_LeavesTheChildWhereItIs_UntilOrphansAreDestroyed()
        {
            var root = At(5, 5);
            var child = At(0, 0);
            var leaf = At(0, 0);
            var free = At(7, 7);
            children.Add(leaf, Child2D.Of(child, 1));
            children.Add(child, Child2D.Of(root, 1));
            children.Add(free, Child2D.Of(Entity.Null, 1));
            Resolve();
            world.DestroyEntity(root);
            Resolve();
            Near(new float2(6, 6), positions.Get(child).Value);
            Near(new float2(7, 7), positions.Get(leaf).Value);
            Assert.AreEqual(2, hierarchy.DestroyOrphans(world, children));
            Assert.IsFalse(world.IsAlive(child));
            Assert.IsFalse(world.IsAlive(leaf));
            Assert.IsTrue(world.IsAlive(free));
            Near(new float2(7, 7), positions.Get(free).Value);
        }

        [Test]
        public void Local_UndoesWorld()
        {
            var parent = new Frame2D(new float2(3, -1), 0.7f, new float2(-2, 0.5f));
            var local = new Frame2D(new float2(1.5f, 2), -0.4f, new float2(3, -1));
            var back = parent.ToLocal(parent.ToWorld(local));
            Near(local.Position, back.Position);
            Assert.AreEqual(local.Rotation, back.Rotation, 1e-5f);
            Near(local.Scale, back.Scale);
        }

        [Test]
        public void Local_OfAFlatParent_IsZeroOnThatAxis()
        {
            var parent = new Frame2D(0, 0, new float2(0, 2));
            var back = parent.ToLocal(new Frame2D(new float2(4, 4), 0, 1));
            Near(new float2(0, 2), back.Position);
            Near(new float2(0, 0.5f), back.Scale);
        }

        [Test]
        public void Timeline_AnimatesTheLocalPlaceOfAChild()
        {
            using var library = new TimelineLibrary();
            library.Add(new TimelineAsset(new[]
            {
                new TimelineClipData("e", "c", 1, TimelineLoop.Once, new[]
                {
                    new TimelineTrackData(TimelineProperty.PositionX, new[] { new TimelineKey(0, 0), new TimelineKey(1, 2) }),
                    new TimelineTrackData(TimelineProperty.RotationZ, new[] { new TimelineKey(0, 0), new TimelineKey(1, 1) }),
                    new TimelineTrackData(TimelineProperty.ScaleY, new[] { new TimelineKey(0, 1), new TimelineKey(1, 3) }),
                }),
            }));
            var timelines = world.Register<Timeline2D>(4);
            var tilts = world.Register<Tilt2D>(4);
            var parent = At(100, 0);
            var child = Shown(0, 0);
            var local = Child2D.Of(parent, new float2(1, 1));
            children.Add(child, local);
            timelines.Add(child, Timeline2D.Play(library.Find("e", "c"), local, sprites.Get(child), default));
            new PlayTimelinesJob
            {
                Timelines = timelines.View(), Positions = positions.View(), Sprites = sprites.View(), Tilts = tilts.View(),
                Children = children.View(), Clips = library.View(), DeltaTime = 1,
            }.Run();
            Near(new float2(3, 1), children.Get(child).Position);
            Assert.AreEqual(1, children.Get(child).Rotation, 1e-5f);
            Near(new float2(1, 3), children.Get(child).Scale);
            Resolve();
            Near(new float2(103, 1), positions.Get(child).Value);
            Near(new float2(1, 3), sprites.Get(child).Scale);
        }

        [Test]
        public void Scene_NamesTheParent()
        {
            const string json = @"{ ""format"": ""flint.scene"", ""version"": 1, ""entities"": [
  { ""name"": ""hand"", ""components"": { ""flint.position"": { ""Value"": [2, 0] }, ""flint.child"": { ""Parent"": ""body"", ""Position"": [1, 0] } } },
  { ""name"": ""body"", ""components"": { ""flint.position"": { ""Value"": [1, 0] } } } ] }";
            var schema = ComponentSchema.CreateStandard();
            using var loaded = new World(4);
            schema.RegisterStores(loaded, 4);
            var scene = SceneAsset.Load(SceneJson.Compile(json, schema));
            using var template = scene.Bind(loaded, schema);
            var created = template.Instantiate();
            var child = loaded.Store<Child2D>().Get(created[0]);
            Assert.AreEqual(created[1], child.Parent);
            Near(new float2(1, 1), child.Scale);
        }

        [Test]
        public void Resolve_Grows_ThenAllocatesNothing()
        {
            using var small = new Hierarchy2D(1);
            var parent = At(0, 0);
            for (var i = 0; i < 8; i++)
            {
                var child = At(0, 0);
                children.Add(child, Child2D.Of(parent, i));
                parent = child;
            }

            small.Resolve(children, positions, sprites);
            Assert.Greater(small.GrowthCount, 0);
            Near(28, positions.Get(parent).Value);
            Action step = () => small.Resolve(children, positions, sprites);
            AllocAssert.Zero(step);
        }

        [Test]
        public void Disposed_Refuses()
        {
            var gone = new Hierarchy2D(1);
            gone.Dispose();
            gone.Dispose();
            Assert.Throws<ObjectDisposedException>(() => gone.Resolve(children, positions));
            Assert.Throws<ArgumentOutOfRangeException>(() => new Hierarchy2D(-1));
        }
    }
}
