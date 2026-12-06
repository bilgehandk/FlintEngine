using System;
using System.Collections.Generic;
using System.IO;
using Flint.TestSupport;
using NUnit.Framework;
using Unity.Collections;
using Unity.Mathematics;

namespace Flint.Core.Tests
{
    /// <summary>A component with references and nested data, as a game would define it.</summary>
    public struct Follower
    {
        public Entity Target;
        public SpriteId Trail;
        public float Speed;
    }

    public enum Mood : int { Calm, Angry }

    public struct Traits
    {
        public Mood Mood;
        public int2 Cell;
        public uint Tint;
        public short Rank;
        public short Level;
    }

    public struct HealthV1
    {
        public int Points;
    }

    public struct HealthV2
    {
        public int Points;
        public int Maximum;
    }

    public struct HealthV3
    {
        public float Points;
        public float Maximum;
        public float Regeneration;
    }

    internal static class ContentSamples
    {
        public static ComponentSchema Schema() => ComponentSchema.CreateStandard()
            .Add<Follower>("test.follower")
            .Add<Traits>("test.traits", defaults: new Traits { Tint = uint.MaxValue, Rank = 1 })
            .Add<HealthV1>("test.health");

        public static SpriteLibrary Library(params string[] names)
        {
            var library = new SpriteLibrary();
            foreach (var name in names)
                library.Add(name, new SpriteInfo { Uv = new float4(0, 0, 1, 1), Size = 1, Pivot = 0.5f });
            return library;
        }

        public static World World(out ComponentStore<Position2D> positions, out ComponentStore<Sprite2D> sprites,
            out ComponentStore<Follower> followers)
        {
            var world = new World(64);
            positions = world.Register<Position2D>(64);
            sprites = world.Register<Sprite2D>(64);
            followers = world.Register<Follower>(64);
            world.Register<PreviousPosition2D>(64);
            world.Register<Velocity2D>(64);
            world.Register<Traits>(64);
            world.Register<HealthV1>(64);
            return world;
        }

        /// <summary>A hero and a pet that follows it.</summary>
        public static byte[] Pair()
        {
            var builder = new SceneBuilder(Schema());
            var hero = builder.AddEntity("hero");
            var pet = builder.AddEntity("pet");
            builder.Set(hero, new Position2D { Value = new float2(1, 2) });
            builder.Set(hero, new Sprite2D { Sprite = builder.Sprite("hero"), Color = 7, Scale = 2, Layer = 3 });
            builder.Set(pet, new Position2D { Value = new float2(-1, 0) });
            builder.Set(pet, new Follower { Target = builder.Reference(hero), Trail = builder.Sprite("spark"), Speed = 4 });
            return builder.ToBytes();
        }
    }

    public sealed class SpriteAtlasTests
    {
        private static NamedSprite Sprite(string name, float u = 0) =>
            new NamedSprite(name, new SpriteInfo { Uv = new float4(u, 0, u + 0.25f, 0.5f), Size = new float2(2, 3), Pivot = new float2(0.5f, 0) });

        [Test]
        public void Atlas_Bytes_RoundTrip()
        {
            var atlas = new SpriteAtlas(256, 128, new[] { Sprite("a"), Sprite("ünïcode ✓", 0.5f) });
            var loaded = SpriteAtlas.Load(atlas.ToBytes());
            Assert.AreEqual(256, loaded.Width);
            Assert.AreEqual(128, loaded.Height);
            Assert.AreEqual(2, loaded.Sprites.Count);
            Assert.AreEqual("ünïcode ✓", loaded.Sprites[1].Name);
            Assert.AreEqual(new float4(0.5f, 0, 0.75f, 0.5f), loaded.Sprites[1].Info.Uv);
            Assert.AreEqual(new float2(2, 3), loaded.Sprites[1].Info.Size);
            Assert.AreEqual(new float2(0.5f, 0), loaded.Sprites[1].Info.Pivot);
            CollectionAssert.AreEqual(atlas.ToBytes(), loaded.ToBytes());
        }

        [Test]
        public void Atlas_Constructor_RejectsBadContent()
        {
            Assert.Throws<ArgumentException>(() => new SpriteAtlas(0, 1, new NamedSprite[0]));
            Assert.Throws<ArgumentException>(() => new SpriteAtlas(8, 8, new[] { Sprite("a"), Sprite("a") }));
            Assert.Throws<ArgumentException>(() => new SpriteAtlas(8, 8, new[] { Sprite("") }));
            Assert.Throws<ArgumentException>(() => new SpriteAtlas(8, 8, new[] { Sprite("outside", 0.9f) }));
            Assert.Throws<ArgumentException>(() => new SpriteAtlas(8, 8, new[] { Sprite("nan", float.NaN) }));
        }

        [Test]
        public void Library_AddAtlas_AssignsPagesAndFindsByName()
        {
            using var library = new SpriteLibrary(1);
            Assert.AreEqual(0, library.AddAtlas(new SpriteAtlas(8, 8, new[] { Sprite("a"), Sprite("b") })));
            Assert.AreEqual(1, library.AddAtlas(new SpriteAtlas(8, 8, new[] { Sprite("c") })));
            Assert.AreEqual(2, library.PageCount);
            Assert.AreEqual(3, library.Table.Count);
            var c = library.Find("c");
            Assert.AreEqual("c", library.NameOf(c));
            Assert.IsNull(library.NameOf(default));
            Assert.IsTrue(library.TryFind("a", out var a));
            Assert.AreNotEqual(a.Value, c.Value);
            Assert.IsFalse(library.TryFind("zzz", out _));
            Assert.Throws<FlintAssetException>(() => library.Find("zzz"));
        }

        [Test]
        public void Library_DuplicateNames_AreRejectedWithoutPartialAtlases()
        {
            using var library = new SpriteLibrary();
            library.AddAtlas(new SpriteAtlas(8, 8, new[] { Sprite("a") }));
            Assert.Throws<ArgumentException>(() => library.Add("a", default));
            Assert.Throws<FlintAssetException>(() => library.AddAtlas(new SpriteAtlas(8, 8, new[] { Sprite("fresh"), Sprite("a") })));
            Assert.AreEqual(1, library.Table.Count);
            Assert.AreEqual(1, library.PageCount);
            Assert.IsFalse(library.TryFind("fresh", out _));
        }
    }

    public sealed class SceneBinaryTests
    {
        private static Entity[] Instantiate(SceneTemplate template, float2 offset = default) =>
            Copy(template.Instantiate(offset));

        private static Entity[] Copy(NativeArray<Entity>.ReadOnly entities)
        {
            var copy = new Entity[entities.Length];
            for (var i = 0; i < copy.Length; i++) copy[i] = entities[i];
            return copy;
        }

        [Test]
        public void Scene_Instantiate_CreatesEntitiesComponentsAndReferences()
        {
            var asset = SceneAsset.Load(ContentSamples.Pair());
            Assert.AreEqual(2, asset.EntityCount);
            Assert.AreEqual(1, asset.IndexOf("pet"));
            Assert.AreEqual(-1, asset.IndexOf("nobody"));

            using var world = ContentSamples.World(out var positions, out var sprites, out var followers);
            using var library = ContentSamples.Library("spark", "hero");
            using var template = asset.Bind(world, ContentSamples.Schema(), library);
            Assert.AreEqual(0, world.EntityCount, "binding must not touch the world");

            var created = Instantiate(template);

            Assert.AreEqual(2, world.EntityCount);
            var hero = created[0];
            var pet = created[1];
            Assert.AreEqual(new float2(1, 2), positions.Get(hero).Value);
            Assert.AreEqual(library.Find("hero").Value, sprites.Get(hero).Sprite.Value);
            Assert.AreEqual(7u, sprites.Get(hero).Color);
            Assert.AreEqual((short)3, sprites.Get(hero).Layer);
            Assert.IsFalse(sprites.Has(pet));
            Assert.AreEqual(hero, followers.Get(pet).Target);
            Assert.AreEqual(library.Find("spark").Value, followers.Get(pet).Trail.Value);
        }

        [Test]
        public void Scene_InstantiateTwice_KeepsReferencesInsideEachInstance_AndOffsetsPositions()
        {
            using var world = ContentSamples.World(out var positions, out _, out var followers);
            using var library = ContentSamples.Library("hero", "spark");
            using var template = SceneAsset.Load(ContentSamples.Pair()).Bind(world, ContentSamples.Schema(), library);

            var first = Instantiate(template);
            world.DestroyEntity(first[0]);
            var second = Instantiate(template, new float2(10, 20));

            Assert.AreEqual(second[0], followers.Get(second[1]).Target);
            Assert.AreEqual(first[0], followers.Get(first[1]).Target, "the old instance keeps its now stale handle");
            Assert.AreEqual(new float2(11, 22), positions.Get(second[0]).Value);
            Assert.AreEqual(new float2(9, 20), positions.Get(second[1]).Value);
        }

        [Test]
        public void Scene_Offset_MovesSnapshotsButNotVelocities()
        {
            var schema = ContentSamples.Schema();
            var builder = new SceneBuilder(schema);
            var e = builder.AddEntity();
            builder.Set(e, new PreviousPosition2D { Value = 1 });
            builder.Set(e, new Velocity2D { Value = 1 });
            using var world = ContentSamples.World(out _, out _, out _);
            using var template = SceneAsset.Load(builder.ToBytes()).Bind(world, schema);

            var entity = Instantiate(template, new float2(5, 5))[0];

            Assert.AreEqual(new float2(6, 6), world.Store<PreviousPosition2D>().Get(entity).Value);
            Assert.AreEqual(new float2(1, 1), world.Store<Velocity2D>().Get(entity).Value);
        }

        [Test]
        public void Scene_NullReferencesAndSprites_StayNull()
        {
            var schema = ContentSamples.Schema();
            var builder = new SceneBuilder(schema);
            builder.Set(builder.AddEntity(), new Follower { Speed = 1 });
            using var world = ContentSamples.World(out _, out _, out var followers);
            using var template = SceneAsset.Load(builder.ToBytes()).Bind(world, schema);
            var entity = Instantiate(template)[0];
            Assert.AreEqual(Entity.Null, followers.Get(entity).Target);
            Assert.AreEqual(0, followers.Get(entity).Trail.Value);
        }

        [Test]
        public void Scene_Empty_Loads()
        {
            using var world = new World(1);
            var asset = SceneAsset.Load(new SceneBuilder(new ComponentSchema()).ToBytes());
            using var template = asset.Bind(world, new ComponentSchema());
            Assert.AreEqual(0, template.Instantiate().Length);
        }

        [Test]
        public void SceneBuilder_Set_ReplacesAndValidates()
        {
            var schema = ContentSamples.Schema();
            var builder = new SceneBuilder(schema);
            var e = builder.AddEntity("a");
            builder.Set(e, new Position2D { Value = 1 }).Set(e, new Position2D { Value = 2 });
            Assert.Throws<ArgumentException>(() => builder.AddEntity("a"));
            Assert.Throws<ArgumentOutOfRangeException>(() => builder.Set(1, default(Position2D)));
            Assert.Throws<ArgumentOutOfRangeException>(() => builder.Reference(-1));
            Assert.Throws<ArgumentException>(() => builder.Sprite(""));
            Assert.Throws<FlintAssetException>(() => builder.Set(e, default(HealthV2)));
            // A reference value that did not come from this builder is a programming error.
            builder.Set(e, new Follower { Target = new Entity(5, 3) });
            Assert.Throws<FlintAssetException>(() => builder.ToBytes());
        }

        [Test]
        public void SceneBuilder_ToBytes_DoesNotDependOnTheOrderOfSetCalls()
        {
            var schema = ContentSamples.Schema();
            byte[] Build(bool reversed)
            {
                var builder = new SceneBuilder(schema);
                var a = builder.AddEntity("a");
                var b = builder.AddEntity("b");
                var order = reversed ? new[] { b, a } : new[] { a, b };
                foreach (var e in order) builder.Set(e, new Velocity2D { Value = e });
                foreach (var e in order) builder.Set(e, new Position2D { Value = e });
                return builder.ToBytes();
            }

            CollectionAssert.AreEqual(Build(false), Build(true));
        }

        [Test]
        public void Scene_Capture_RoundTripsARandomWorld([Values(1, 2, 3, 4, 5)] int seed)
        {
            var random = new FlintRandom((ulong)seed);
            var schema = ContentSamples.Schema();
            using var library = ContentSamples.Library("a", "b", "c");
            using var world = ContentSamples.World(out var positions, out var sprites, out var followers);
            var count = random.NextInt(1, 60);
            using var entities = new NativeArray<Entity>(count, Allocator.Persistent);
            var live = entities;
            for (var i = 0; i < count; i++) live[i] = world.CreateEntity();
            for (var i = 0; i < count; i++)
            {
                if (random.NextInt(0, 3) > 0) positions.Add(live[i], new Position2D { Value = new float2(random.NextFloat(), random.NextFloat()) });
                if (random.NextInt(0, 2) > 0)
                    sprites.Add(live[i], new Sprite2D { Sprite = library.Find(new[] { "a", "b", "c" }[random.NextInt(0, 3)]), Color = random.NextUInt(), Scale = 1 });
                if (random.NextInt(0, 4) == 0)
                    followers.Add(live[i], new Follower { Target = random.NextInt(0, 3) == 0 ? Entity.Null : live[random.NextInt(0, count)], Speed = i });
            }

            var bytes = SceneBuilder.Capture(world, schema, entities, library).ToBytes();

            // A different library order and a world with other entities in it must not matter.
            using var otherLibrary = ContentSamples.Library("c", "x", "a", "b");
            using var other = ContentSamples.World(out var otherPositions, out var otherSprites, out var otherFollowers);
            for (var i = 0; i < 7; i++) other.CreateEntity();
            using var template = SceneAsset.Load(bytes).Bind(other, schema, otherLibrary);
            var created = Instantiate(template);

            for (var i = 0; i < count; i++)
            {
                var message = $"seed {seed} entity {i}";
                Assert.AreEqual(positions.TryGet(live[i], out var p), otherPositions.TryGet(created[i], out var q), message);
                Assert.AreEqual(p.Value, q.Value, message);
                Assert.AreEqual(sprites.TryGet(live[i], out var s), otherSprites.TryGet(created[i], out var t), message);
                if (sprites.Has(live[i]))
                {
                    Assert.AreEqual(library.NameOf(s.Sprite), otherLibrary.NameOf(t.Sprite), message);
                    Assert.AreEqual(s.Color, t.Color, message);
                }

                Assert.AreEqual(followers.TryGet(live[i], out var f), otherFollowers.TryGet(created[i], out var g), message);
                if (!followers.Has(live[i])) continue;
                Assert.AreEqual(f.Speed, g.Speed, message);
                var target = f.Target == Entity.Null ? Entity.Null : created[IndexOf(live, f.Target)];
                Assert.AreEqual(target, g.Target, message);
            }
        }

        private static int IndexOf(NativeArray<Entity> entities, Entity entity)
        {
            for (var i = 0; i < entities.Length; i++)
                if (entities[i] == entity) return i;
            return -1;
        }

        [Test]
        public void Scene_Capture_RejectsOutsideReferencesUnknownSpritesAndDeadEntities()
        {
            using var world = ContentSamples.World(out _, out var sprites, out var followers);
            var inside = world.CreateEntity();
            var outside = world.CreateEntity();
            followers.Add(inside, new Follower { Target = outside });
            using var list = new NativeArray<Entity>(new[] { inside }, Allocator.Persistent);
            Assert.Throws<FlintAssetException>(() => SceneBuilder.Capture(world, ContentSamples.Schema(), list));

            followers.Remove(inside);
            using var library = ContentSamples.Library("a");
            sprites.Add(inside, new Sprite2D { Sprite = library.Find("a") });
            Assert.Throws<FlintAssetException>(() => SceneBuilder.Capture(world, ContentSamples.Schema(), list));

            world.DestroyEntity(inside);
            Assert.Throws<ArgumentException>(() => SceneBuilder.Capture(world, ContentSamples.Schema(), list));
        }

        [Test]
        public void Scene_Bind_ReportsEveryMismatchBeforeTouchingTheWorld()
        {
            var asset = SceneAsset.Load(ContentSamples.Pair());
            using var library = ContentSamples.Library("hero", "spark");

            using var world = ContentSamples.World(out _, out _, out _);
            using var partialLibrary = ContentSamples.Library("hero");
            var missingSprite = Assert.Throws<FlintAssetException>(() => asset.Bind(world, ContentSamples.Schema(), partialLibrary));
            StringAssert.Contains("spark", missingSprite.Message);
            Assert.Throws<FlintAssetException>(() => asset.Bind(world, ContentSamples.Schema()));

            var unknown = Assert.Throws<FlintAssetException>(() => asset.Bind(world, ComponentSchema.CreateStandard(), library));
            StringAssert.Contains("test.follower", unknown.Message);

            using var bare = new World(8);
            bare.Register<Position2D>(8);
            Assert.Throws<FlintAssetException>(() => asset.Bind(bare, ContentSamples.Schema(), library));

            var resized = ComponentSchema.CreateStandard().Add<HealthV2>("test.follower");
            Assert.Throws<FlintAssetException>(() => asset.Bind(world, resized, library));

            Assert.AreEqual(0, world.EntityCount);
            Assert.AreEqual(0, bare.EntityCount);
        }

        [Test]
        public void Scene_Migration_UpgradesOldDataThroughEveryVersion()
        {
            var v1 = new ComponentSchema().Add<HealthV1>("health");
            var builder = new SceneBuilder(v1);
            builder.Set(builder.AddEntity(), new HealthV1 { Points = 30 });
            builder.Set(builder.AddEntity(), new HealthV1 { Points = 70 });
            var old = builder.ToBytes();

            var v3 = new ComponentSchema().Add<HealthV3>("health", version: 3)
                .Migrate<HealthV1, HealthV2>("health", 1, h => new HealthV2 { Points = h.Points, Maximum = 100 })
                .Migrate<HealthV2, HealthV3>("health", 2, h => new HealthV3 { Points = h.Points, Maximum = h.Maximum, Regeneration = 0.5f });
            using var world = new World(4);
            var health = world.Register<HealthV3>(4);
            using var template = SceneAsset.Load(old).Bind(world, v3);
            var created = template.Instantiate();

            Assert.AreEqual(30f, health.Get(created[0]).Points);
            Assert.AreEqual(70f, health.Get(created[1]).Points);
            Assert.AreEqual(100f, health.Get(created[1]).Maximum);
            Assert.AreEqual(0.5f, health.Get(created[1]).Regeneration);
        }

        [Test]
        public void Scene_Migration_FailsClearlyWhenAStepIsMissingWrongOrTheFileIsNewer()
        {
            var v1 = new ComponentSchema().Add<HealthV1>("health");
            var builder = new SceneBuilder(v1);
            builder.Set(builder.AddEntity(), new HealthV1 { Points = 1 });
            var old = SceneAsset.Load(builder.ToBytes());
            using var world = new World(4);
            world.Register<HealthV3>(4);
            world.Register<HealthV1>(4);

            var gap = new ComponentSchema().Add<HealthV3>("health", version: 3)
                .Migrate<HealthV1, HealthV2>("health", 1, h => default);
            StringAssert.Contains("version 2", Assert.Throws<FlintAssetException>(() => old.Bind(world, gap)).Message);

            var wrongSize = new ComponentSchema().Add<HealthV3>("health", version: 2)
                .Migrate<HealthV2, HealthV3>("health", 1, h => default);
            Assert.Throws<FlintAssetException>(() => old.Bind(world, wrongSize));

            var newer = new SceneBuilder(new ComponentSchema().Add<HealthV1>("health", version: 5));
            newer.Set(newer.AddEntity(), new HealthV1 { Points = 1 });
            StringAssert.Contains("newer", Assert.Throws<FlintAssetException>(() => SceneAsset.Load(newer.ToBytes()).Bind(world, v1)).Message);
        }

        [Test]
        public void Schema_RejectsDuplicatesBadVersionsAndPadding()
        {
            var schema = new ComponentSchema().Add<HealthV1>("health");
            Assert.AreEqual(1, schema.Count);
            Assert.Throws<ArgumentException>(() => schema.Add<HealthV2>("health"));
            Assert.Throws<ArgumentException>(() => schema.Add<HealthV1>("other"));
            Assert.Throws<ArgumentException>(() => schema.Add<HealthV2>(""));
            Assert.Throws<ArgumentOutOfRangeException>(() => schema.Add<HealthV2>("v", version: 0));
            Assert.Throws<ArgumentException>(() => schema.Add<PaddedComponent>("padded"));
            Assert.Throws<ArgumentException>(() => schema.Migrate<HealthV1, HealthV2>("nobody", 1, h => default));
            Assert.Throws<ArgumentOutOfRangeException>(() => schema.Migrate<HealthV1, HealthV2>("health", 1, h => default));
        }

        private struct PaddedComponent
        {
            public byte A;
            public int B;
        }

        // The committed file is the format's contract: today's code must keep reading it and writing the same bytes.
        [Test]
        public void Scene_GoldenFile_IsStableAndLoads()
        {
            var path = Path.GetFullPath("Packages/com.bilgehandk.flint.core/Tests/Golden/pair.scene.bytes");
            var expected = File.ReadAllBytes(path);
            CollectionAssert.AreEqual(expected, ContentSamples.Pair());

            using var world = ContentSamples.World(out var positions, out _, out _);
            using var library = ContentSamples.Library("hero", "spark");
            using var template = SceneAsset.Load(expected).Bind(world, ContentSamples.Schema(), library);
            Assert.AreEqual(new float2(1, 2), positions.Get(template.Instantiate()[0]).Value);
        }

        [Test]
        public void Scene_Load_RejectsEveryTruncation()
        {
            var bytes = ContentSamples.Pair();
            for (var length = 0; length < bytes.Length; length++)
            {
                var cut = new byte[length];
                Array.Copy(bytes, cut, length);
                Assert.Throws<FlintAssetException>(() => SceneAsset.Load(cut), $"length {length}");
            }
        }

        [Test]
        public void Scene_Load_RejectsEveryFlippedByte()
        {
            var bytes = ContentSamples.Pair();
            for (var i = 0; i < bytes.Length; i++)
            {
                var broken = (byte[])bytes.Clone();
                broken[i] ^= 0x41;
                Assert.Throws<FlintAssetException>(() => SceneAsset.Load(broken), $"byte {i}");
            }
        }

        // Hostile content with a correct checksum: the structural checks alone must hold.
        [Test]
        public void Scene_Load_SurvivesRandomCorruptionWithAValidChecksum([Values(1, 2, 3, 4)] int seed)
        {
            var random = new FlintRandom((ulong)seed);
            var original = ContentSamples.Pair();
            using var world = ContentSamples.World(out _, out _, out _);
            using var library = ContentSamples.Library("hero", "spark");
            var schema = ContentSamples.Schema();
            var accepted = 0;
            for (var round = 0; round < 3000; round++)
            {
                var broken = (byte[])original.Clone();
                var edits = random.NextInt(1, 6);
                for (var edit = 0; edit < edits; edit++)
                    broken[random.NextInt(ContentFormat.HeaderSize, broken.Length)] = (byte)random.NextInt(0, 256);
                ContentFormat.Seal(broken);

                var before = world.EntityCount;
                try
                {
                    using var template = SceneAsset.Load(broken).Bind(world, schema, library);
                    template.Instantiate();
                    accepted++;
                }
                catch (FlintAssetException)
                {
                    Assert.AreEqual(before, world.EntityCount, $"seed {seed} round {round}: a rejected scene changed the world");
                }
                catch (Exception exception)
                {
                    Assert.Fail($"seed {seed} round {round}: {exception}");
                }
            }

            Assert.Greater(accepted, 0, "some corruptions only change values and must stay loadable");
        }

        [Test]
        public void Scene_Load_RejectsOtherKindsAndNewerContainers()
        {
            var atlas = new SpriteAtlas(8, 8, new NamedSprite[0]).ToBytes();
            Assert.Throws<FlintAssetException>(() => SceneAsset.Load(atlas));
            Assert.Throws<FlintAssetException>(() => SpriteAtlas.Load(ContentSamples.Pair()));
            var newer = ContentSamples.Pair();
            newer[4] = 99;
            StringAssert.Contains("version", Assert.Throws<FlintAssetException>(() => SceneAsset.Load(newer)).Message);
            Assert.Throws<ArgumentNullException>(() => SceneAsset.Load((byte[])null));
        }

        [Test]
        public void Scene_Load_AcceptsNativeMemory()
        {
            using var native = new NativeArray<byte>(ContentSamples.Pair(), Allocator.Persistent);
            Assert.AreEqual(2, SceneAsset.Load(native.AsReadOnly()).EntityCount);
        }

        [Test]
        public void Template_Instantiate_DoesNotAllocate()
        {
            using var world = new World(4096);
            world.Register<Position2D>(4096);
            world.Register<Sprite2D>(4096);
            world.Register<Follower>(4096);
            using var library = ContentSamples.Library("hero", "spark");
            using var template = SceneAsset.Load(ContentSamples.Pair()).Bind(world, ContentSamples.Schema(), library);
            Action spawn = () => template.Instantiate(1);
            AllocAssert.Zero(spawn);
            Assert.AreEqual(0, world.GrowthCount);
        }

        [Test]
        public void Template_UseAfterDispose_Throws()
        {
            var world = ContentSamples.World(out _, out _, out _);
            using var library = ContentSamples.Library("hero", "spark");
            var asset = SceneAsset.Load(ContentSamples.Pair());
            var template = asset.Bind(world, ContentSamples.Schema(), library);
            var survivor = asset.Bind(world, ContentSamples.Schema(), library);
            template.Dispose();
            template.Dispose();
            Assert.Throws<ObjectDisposedException>(() => template.Instantiate());
            world.Dispose();
            Assert.Throws<ObjectDisposedException>(() => survivor.Instantiate());
            survivor.Dispose();
        }
    }

    public sealed class SceneJsonTests
    {
        private static readonly string Sample = @"{
  ""format"": ""flint.scene"",
  ""version"": 1,
  ""entities"": [
    { ""name"": ""hero"", ""components"": {
        ""flint.position"": { ""Value"": [1, 2] },
        ""flint.sprite"": { ""Sprite"": ""hero"", ""Color"": ""#FF8000"", ""Scale"": 3, ""Layer"": -2, ""Flags"": ""YSort"" } } },
    { ""components"": {
        ""test.follower"": { ""Target"": ""hero"", ""Trail"": null, ""Speed"": 2.5e1 },
        ""test.traits"": { ""Mood"": ""Angry"", ""Cell"": { ""x"": -3, ""y"": 4 } } } }
  ]
}";

        [Test]
        public void SceneJson_Compile_ProducesTheDescribedWorld()
        {
            var schema = ContentSamples.Schema();
            using var world = ContentSamples.World(out var positions, out var sprites, out var followers);
            using var library = ContentSamples.Library("hero");
            using var template = SceneAsset.Load(SceneJson.Compile(Sample, schema)).Bind(world, schema, library);
            var created = template.Instantiate();
            var hero = created[0];
            var other = created[1];

            Assert.AreEqual(new float2(1, 2), positions.Get(hero).Value);
            var sprite = sprites.Get(hero);
            Assert.AreEqual(0xFF0080FFu, sprite.Color, "#RRGGBB with opaque alpha, red in the lowest byte");
            Assert.AreEqual(new float2(3, 3), sprite.Scale);
            Assert.AreEqual((short)-2, sprite.Layer);
            Assert.AreEqual(SpriteFlags.YSort, sprite.Flags);
            Assert.AreEqual(hero, followers.Get(other).Target);
            Assert.AreEqual(25f, followers.Get(other).Speed);
            var traits = world.Store<Traits>().Get(other);
            Assert.AreEqual(Mood.Angry, traits.Mood);
            Assert.AreEqual(new int2(-3, 4), traits.Cell);
            Assert.AreEqual(uint.MaxValue, traits.Tint, "left out, so the schema default applies");
            Assert.AreEqual((short)1, traits.Rank);
        }

        [Test]
        public void SceneJson_Compile_UsesStandardDefaultsForSprites()
        {
            var schema = ComponentSchema.CreateStandard();
            var bytes = SceneJson.Compile(Scene(@"{ ""components"": { ""flint.sprite"": { ""Sprite"": ""a"" } } }"), schema);
            using var world = new World(1);
            var sprites = world.Register<Sprite2D>(1);
            using var library = ContentSamples.Library("a");
            using var template = SceneAsset.Load(bytes).Bind(world, schema, library);
            var sprite = sprites.Get(template.Instantiate()[0]);
            Assert.AreEqual(new float2(1, 1), sprite.Scale);
            Assert.AreEqual(uint.MaxValue, sprite.Color);
        }

        private static string Scene(string entities) =>
            "{ \"format\": \"flint.scene\", \"version\": 1, \"entities\": [" + entities + "] }";

        private static string Traits(string body) => Scene("{ \"components\": { \"test.traits\": {" + body + "} } }");

        private static IEnumerable<TestCaseData> BadContent()
        {
            TestCaseData Case(string name, string json, string expected) =>
                new TestCaseData(json, expected).SetName("SceneJson_Compile_Explains_" + name);
            yield return Case("Syntax", "{ \"format\": ", "line 1");
            yield return Case("TrailingComma", Scene("{},"), "line 1");
            yield return Case("TrailingText", Scene("") + "x", "line 1");
            yield return Case("DuplicateKey", "{ \"format\": 1, \"format\": 2 }", "format");
            yield return Case("WrongFormat", "{ \"format\": \"other\", \"version\": 1, \"entities\": [] }", "flint.scene");
            yield return Case("NewerVersion", "{ \"format\": \"flint.scene\", \"version\": 2, \"entities\": [] }", "version");
            yield return Case("UnknownRootKey", "{ \"format\": \"flint.scene\", \"version\": 1, \"entities\": [], \"extra\": 1 }", "extra");
            yield return Case("UnknownEntityKey", Scene("{ \"nmae\": \"x\" }"), "nmae");
            yield return Case("DuplicateName", Scene("{ \"name\": \"a\" }, { \"name\": \"a\" }"), "a");
            yield return Case("UnknownComponent", Scene("{ \"components\": { \"nope\": {} } }"), "nope");
            yield return Case("UnknownField", Traits("\"Moood\": 1"), "Moood");
            yield return Case("UnknownEnum", Traits("\"Mood\": \"Happy\""), "Happy");
            yield return Case("WrongType", Traits("\"Rank\": \"high\""), "Rank");
            yield return Case("Overflow", Traits("\"Rank\": 40000"), "Rank");
            yield return Case("NegativeUnsigned", Traits("\"Tint\": -1"), "Tint");
            yield return Case("Fraction", Traits("\"Level\": 1.5"), "Level");
            yield return Case("BadColor", Traits("\"Tint\": \"#12\""), "Tint");
            yield return Case("ShortVector", Traits("\"Cell\": [1]"), "Cell");
            yield return Case("NameNotText", Scene("{ \"name\": 5 }"), "must be a string");
            yield return Case("ComponentsNotAnObject", Scene("{ \"components\": 5 }"), "must be an object");
            yield return Case("SpriteNotAName", Scene("{ \"components\": { \"flint.sprite\": { \"Sprite\": 5 } } }"), "sprite name");
            yield return Case("UnknownTarget", Scene("{ \"components\": { \"test.follower\": { \"Target\": \"ghost\" } } }"), "ghost");
            yield return Case("HugeNumber", Scene("{ \"components\": { \"flint.position\": { \"Value\": [1e999, 0] } } }"), "Value");
            yield return Case("DeepNesting", new string('[', 5000), "deep");
        }

        [TestCaseSource(nameof(BadContent))]
        public void SceneJson_Compile_RejectsBadContent(string json, string expected)
        {
            var error = Assert.Throws<FlintAssetException>(() => SceneJson.Compile(json, ContentSamples.Schema()));
            StringAssert.Contains(expected, error.Message);
        }

        [Test]
        public void Json_ReadsTheRareEscapes_AndRefusesBrokenOnes()
        {
            Assert.AreEqual("\b\f\r", JsonParser.Parse("\"\\b\\f\\r\"").Text);
            Assert.Throws<FlintAssetException>(() => JsonParser.Parse("\"\\u12\""));
            Assert.Throws<FlintAssetException>(() => JsonParser.Parse("\"\\uzzzz\""));
            Assert.Throws<FlintAssetException>(() => JsonParser.Parse("\"\\q\""));
        }

        [Test]
        public void SceneJson_Compile_ReadsStringEscapes()
        {
            var bytes = SceneJson.Compile(Scene("{ \"name\": \"a\\n\\t\\\"\\\\\\/\\u00e9\" }"), new ComponentSchema());
            Assert.AreEqual(0, SceneAsset.Load(bytes).IndexOf("a\n\t\"\\/é"));
        }
    }

    public sealed unsafe class SpriteBatchTests
    {
        private static (World, ComponentStore<Sprite2D>, ComponentStore<Position2D>, SpriteLibrary) Scene(int count, Func<int, int> page)
        {
            var world = new World(count);
            var sprites = world.Register<Sprite2D>(count);
            var positions = world.Register<Position2D>(count);
            var library = new SpriteLibrary();
            for (var p = 0; p < 3; p++)
                library.Add("p" + p, new SpriteInfo { Uv = new float4(0, 0, 1, 1), Size = 1, Pivot = 0.5f, Page = p });
            for (var i = 0; i < count; i++)
            {
                var e = world.CreateEntity();
                positions.Add(e, default);
                sprites.Add(e, new Sprite2D { Sprite = library.Find("p" + page(i)), Color = (uint)i, Scale = 1 });
            }

            return (world, sprites, positions, library);
        }

        [Test]
        public void Prepare_Batches_AreMaximalRunsOfOnePageInDrawOrder([Values(1, 2, 3)] int seed)
        {
            var random = new FlintRandom((ulong)seed);
            var pages = new int[200];
            for (var i = 0; i < pages.Length; i++) pages[i] = random.NextInt(0, 5) == 0 ? random.NextInt(0, 3) : i / 50 % 3;
            var (world, sprites, positions, library) = Scene(pages.Length, i => pages[i]);
            using var _ = world;
            using var __ = library;
            using var queue = new SpriteRenderQueue(8);
            queue.Prepare(sprites, positions, library.Table, new Rect2D(-2, 2));

            var quad = 0;
            for (var b = 0; b < queue.BatchCount; b++)
            {
                var batch = queue.Batch(b);
                Assert.AreEqual(0, batch.Chunk);
                Assert.AreEqual(quad, batch.FirstQuad, $"seed {seed} batch {b}");
                Assert.Greater(batch.QuadCount, 0);
                for (var i = 0; i < batch.QuadCount; i++, quad++) Assert.AreEqual(pages[quad], batch.Page, $"seed {seed} quad {quad}");
                if (b > 0) Assert.AreNotEqual(queue.Batch(b - 1).Page, batch.Page, "adjacent batches must differ");
            }

            Assert.AreEqual(pages.Length, quad);
        }

        [Test]
        public void Prepare_Batches_SplitAtChunkBoundaries()
        {
            var count = QuadIndices.MaxQuadsPerChunk + 10;
            var (world, sprites, positions, library) = Scene(count, i => 1);
            using var _ = world;
            using var __ = library;
            using var queue = new SpriteRenderQueue(count);
            queue.Prepare(sprites, positions, library.Table, new Rect2D(-2, 2));

            Assert.AreEqual(2, queue.BatchCount);
            Assert.AreEqual(QuadIndices.MaxQuadsPerChunk, queue.Batch(0).QuadCount);
            Assert.AreEqual(1, queue.Batch(1).Chunk);
            Assert.AreEqual(0, queue.Batch(1).FirstQuad);
            Assert.AreEqual(10, queue.Batch(1).QuadCount);
            Assert.AreEqual(1, queue.Batch(1).Page);
            Assert.Throws<ArgumentOutOfRangeException>(() => queue.Batch(2));
            Assert.Throws<ArgumentOutOfRangeException>(() => queue.Batch(-1));
        }

        [Test]
        public void Prepare_Batches_AreEmptyWithoutVisibleSprites()
        {
            var (world, sprites, positions, library) = Scene(3, i => 0);
            using var _ = world;
            using var __ = library;
            using var queue = new SpriteRenderQueue(3);
            queue.Prepare(sprites, positions, library.Table, new Rect2D(100, 101));
            Assert.AreEqual(0, queue.BatchCount);
        }
    }
}
