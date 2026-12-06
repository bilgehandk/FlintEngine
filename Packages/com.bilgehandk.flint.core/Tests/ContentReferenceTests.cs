using System;
using System.Collections.Generic;
using NUnit.Framework;
using Unity.Mathematics;

namespace Flint.Core.Tests
{
    // Components may hold handles of assets that content refers to by name, such as the meshes of Flint 3D.
    public sealed class ContentReferenceTests
    {
        private struct Handle
        {
            public int Value;
        }

        private struct Holder
        {
            public Handle Thing;
            public int Amount;
            public Handle Other;
        }

        private struct Turn
        {
            public quaternion Value;
        }

        private sealed class Names : IAssetNames
        {
            public readonly Dictionary<string, int> Things = new Dictionary<string, int>();

            public bool TryFind(string kind, string name, out int handle)
            {
                handle = 0;
                return kind == "thing" && Things.TryGetValue(name, out handle);
            }

            public string NameOf(string kind, int handle)
            {
                foreach (var pair in Things)
                    if (kind == "thing" && pair.Value == handle) return pair.Key;
                return null;
            }
        }

        private static ComponentSchema Schema() =>
            new ComponentSchema().Reference<Handle>("thing").Add<Holder>("test.holder").Add<Turn>("test.turn");

        private const string Scene = @"{ ""format"": ""flint.scene"", ""version"": 1, ""entities"": [
          { ""name"": ""a"", ""components"": { ""test.holder"": { ""Thing"": ""gem"", ""Amount"": 3, ""Other"": ""card"" } } },
          { ""name"": ""b"", ""components"": { ""test.holder"": { ""Thing"": null, ""Other"": ""gem"" } } } ] }";

        private World world;
        private Names names;

        [SetUp]
        public void SetUp()
        {
            world = new World(16);
            Schema().RegisterStores(world, 16);
            names = new Names();
            names.Things.Add("gem", 7);
            names.Things.Add("card", 9);
        }

        [TearDown]
        public void TearDown() => world.Dispose();

        [Test]
        public void ANameInAScene_BecomesTheHandleTheGameGaveIt()
        {
            using var template = SceneAsset.Load(SceneJson.Compile(Scene, Schema())).Bind(world, Schema(), names: names);

            var created = template.Instantiate();

            var holders = world.Store<Holder>();
            Assert.AreEqual(7, holders.Get(created[0]).Thing.Value);
            Assert.AreEqual(3, holders.Get(created[0]).Amount);
            Assert.AreEqual(9, holders.Get(created[0]).Other.Value);
            Assert.AreEqual(0, holders.Get(created[1]).Thing.Value, "null is no asset");
            Assert.AreEqual(7, holders.Get(created[1]).Other.Value);
        }

        [Test]
        public void ASchema_TellsWhichKeysItHas()
        {
            Assert.IsTrue(Schema().Contains("test.turn"));
            Assert.IsFalse(Schema().Contains("test.nothing"));
            Assert.IsFalse(Schema().Contains(null));
        }

        [Test]
        public void ANameNobodyLoaded_IsAnError_ThatSaysWhich()
        {
            var scene = SceneAsset.Load(SceneJson.Compile(Scene, Schema()));
            names.Things.Remove("card");

            var missing = Assert.Throws<FlintAssetException>(() => scene.Bind(world, Schema(), names: names));
            var none = Assert.Throws<FlintAssetException>(() => scene.Bind(world, Schema()));

            StringAssert.Contains("thing 'card'", missing.Message);
            StringAssert.Contains("thing", none.Message);
        }

        [Test]
        public void SomethingElseThanAName_IsRefused()
        {
            var bad = Scene.Replace(@"""gem"", ""Amount""", @"5, ""Amount""");

            Assert.Throws<FlintAssetException>(() => SceneJson.Compile(bad, Schema()));
            Assert.Throws<FlintAssetException>(() => SceneJson.Compile(Scene.Replace(@"""card""", @""""""), Schema()));
        }

        [Test]
        public void ACapturedWorld_StoresTheNames()
        {
            var entity = world.CreateEntity();
            world.Store<Holder>().Add(entity, new Holder { Thing = new Handle { Value = 9 } });
            using var entities = new Unity.Collections.NativeArray<Entity>(new[] { entity }, Unity.Collections.Allocator.Temp);

            var bytes = SceneBuilder.Capture(world, Schema(), entities, names: names).ToBytes();
            names.Things["card"] = 21;
            using var template = SceneAsset.Load(bytes).Bind(world, Schema(), names: names);
            var created = template.Instantiate();

            Assert.AreEqual(21, world.Store<Holder>().Get(created[0]).Thing.Value);
            Assert.Throws<FlintAssetException>(() => SceneBuilder.Capture(world, Schema(), entities), "no names");
        }

        [Test]
        public void AHandleThatWasNotNamed_CannotBeWritten()
        {
            var builder = new SceneBuilder(Schema());
            var index = builder.AddEntity();
            builder.Set(index, new Holder { Thing = new Handle { Value = 4 } });

            Assert.Throws<FlintAssetException>(() => builder.ToBytes());
        }

        [Test]
        public void ASceneWithoutSuchNames_HasTheSameBytesAsBefore()
        {
            const string plain = @"{ ""format"": ""flint.scene"", ""version"": 1, ""entities"": [
              { ""components"": { ""test.holder"": { ""Amount"": 1 } } } ] }";
            var withReferences = SceneJson.Compile(plain, Schema());
            var builder = new SceneBuilder(Schema());
            builder.Set(builder.AddEntity(), new Holder { Amount = 1 });

            CollectionAssert.AreEqual(builder.ToBytes(), withReferences);
            // header, entity count, one empty name, sprite count, block count, one block of 12 bytes
            Assert.AreEqual(24 + 4 + 2 + 4 + 4 + (2 + "test.holder".Length + 12 + 4 + 12), withReferences.Length);
        }

        [Test]
        public void AKind_HasToBeRegisteredBeforeTheComponentsThatUseIt()
        {
            var late = new ComponentSchema().Add<Holder>("test.holder");

            Assert.Throws<InvalidOperationException>(() => late.Reference<Handle>("thing"));
            Assert.Throws<ArgumentException>(() => new ComponentSchema().Reference<long>("big"));
            Assert.Throws<ArgumentException>(() => new ComponentSchema().Reference<Handle>(""));
            Assert.Throws<ArgumentException>(() => Schema().Reference<Handle>("again"));
        }

        private quaternion Turned(string value)
        {
            var scene = @"{ ""format"": ""flint.scene"", ""version"": 1, ""entities"": [
              { ""components"": { ""test.turn"": { ""Value"": " + value + @" } } } ] }";
            using var template = SceneAsset.Load(SceneJson.Compile(scene, Schema())).Bind(world, Schema());
            return world.Store<Turn>().Get(template.Instantiate()[0]).Value;
        }

        [Test]
        public void AQuaternion_MayBeWrittenAsDegrees()
        {
            var expected = quaternion.Euler(math.radians(new float3(10, 90, -30)));

            var read = Turned("[10, 90, -30]");

            Assert.Less(math.distance(expected.value, read.value), 1e-6f);
            Assert.AreEqual(new float4(0, 1, 0, 0), Turned("[0, 1, 0, 0]").value);
            Assert.Throws<FlintAssetException>(() => Turned("[1, 2]"));
            Assert.Throws<FlintAssetException>(() => Turned("5"));
        }
    }
}
