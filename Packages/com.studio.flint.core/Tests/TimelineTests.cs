using System;
using Flint.TestSupport;
using NUnit.Framework;
using Unity.Jobs;
using Unity.Mathematics;

namespace Flint.Core.Tests
{
    public sealed class TimelineTests
    {
        private const string Json = @"{ ""format"": ""flint.timeline"", ""version"": 1, ""clips"": [
  { ""entity"": ""hero"", ""name"": ""idle"", ""length"": 2, ""loop"": ""loop"", ""tracks"": [
    { ""property"": ""position.x"", ""keys"": [ { ""t"": 0, ""v"": 0 }, { ""t"": 1, ""v"": 4 }, { ""t"": 2, ""v"": 0 } ] },
    { ""property"": ""rotation.z"", ""keys"": [ { ""t"": 0, ""v"": 0 }, { ""t"": 2, ""v"": 180 } ] },
    { ""property"": ""rotation.y"", ""keys"": [ { ""t"": 1, ""v"": 60 } ] },
    { ""property"": ""scale.x"", ""keys"": [ { ""t"": 0, ""v"": 1, ""ease"": ""step"" }, { ""t"": 1, ""v"": 3 } ] },
    { ""property"": ""alpha"", ""keys"": [ { ""t"": 0, ""v"": 1, ""ease"": ""quadIn"" }, { ""t"": 2, ""v"": 0 } ] } ] },
  { ""entity"": ""door"", ""name"": ""open"", ""length"": 1, ""tracks"": [
    { ""property"": ""position.y"", ""keys"": [ { ""t"": 0, ""v"": 0 }, { ""t"": 1, ""v"": 2 } ] } ] } ] }";

        private TimelineLibrary library;
        private World world;
        private ComponentStore<Timeline2D> timelines;
        private ComponentStore<Position2D> positions;
        private ComponentStore<Sprite2D> sprites;
        private ComponentStore<Tilt2D> tilts;

        [SetUp]
        public void SetUp()
        {
            library = new TimelineLibrary();
            library.Add(TimelineAsset.Load(TimelineJson.Compile(Json)));
            world = new World(8);
            timelines = world.Register<Timeline2D>(8);
            positions = world.Register<Position2D>(8);
            sprites = world.Register<Sprite2D>(8);
            tilts = world.Register<Tilt2D>(8);
        }

        [TearDown]
        public void TearDown()
        {
            world.Dispose();
            library.Dispose();
        }

        private static Sprite2D Base() => new Sprite2D { Color = 0xC8404040u, Scale = new float2(2, 5), Rotation = 0.25f };

        private Entity Spawn(string entity, string clip)
        {
            var e = world.CreateEntity();
            var position = new Position2D { Value = new float2(10, 20) };
            positions.Add(e, position);
            sprites.Add(e, Base());
            tilts.Add(e, new Tilt2D { Angles = new float2(0.1f, 0.2f) });
            timelines.Add(e, Timeline2D.Play(library.Find(entity, clip), position, Base(), new Tilt2D { Angles = new float2(0.1f, 0.2f) }));
            return e;
        }

        private void Step(float deltaTime) => new PlayTimelinesJob
        {
            Timelines = timelines.View(), Positions = positions.View(), Sprites = sprites.View(), Tilts = tilts.View(),
            Clips = library.View(), DeltaTime = deltaTime,
        }.Run();

        [Test]
        public void Compile_RoundTrips_AndTurnsDegreesIntoRadians()
        {
            var asset = TimelineAsset.Load(TimelineJson.Compile(Json));

            Assert.AreEqual(2, asset.Clips.Count);
            var idle = asset.Clips[0];
            Assert.AreEqual("hero", idle.Entity);
            Assert.AreEqual("idle", idle.Name);
            Assert.AreEqual(2, idle.Length);
            Assert.AreEqual(TimelineLoop.Loop, idle.Loop);
            Assert.AreEqual(TimelineLoop.Once, asset.Clips[1].Loop);
            Assert.AreEqual(5, idle.Tracks.Count);
            Assert.AreEqual(TimelineProperty.RotationZ, idle.Tracks[1].Property);
            Assert.AreEqual(math.PI, idle.Tracks[1].Keys[1].Value, 1e-5f);
            Assert.AreEqual(Ease.Step, idle.Tracks[3].Keys[0].Ease);
            Assert.IsTrue(idle.TrySample(TimelineProperty.PositionX, 0.5f, out var x));
            Assert.AreEqual(2, x, 1e-5f);
            Assert.IsFalse(idle.TrySample(TimelineProperty.ScaleY, 0.5f, out _));
        }

        [TestCase(@"""entity"": ""a"", ""name"": ""c"", ""length"": 0, ""tracks"": []", "length")]
        [TestCase(@"""entity"": """", ""name"": ""c"", ""length"": 1, ""tracks"": []", "entity")]
        [TestCase(@"""entity"": ""a"", ""name"": ""c"", ""length"": 1, ""loop"": ""twice"", ""tracks"": []", "loop")]
        [TestCase(@"""entity"": ""a"", ""name"": ""c"", ""length"": 1, ""tracks"": [ { ""property"": ""position.z"", ""keys"": [] } ]", "property")]
        [TestCase(@"""entity"": ""a"", ""name"": ""c"", ""length"": 1, ""tracks"": [ { ""property"": ""alpha"", ""keys"": [] } ]", "key")]
        [TestCase(@"""entity"": ""a"", ""name"": ""c"", ""length"": 1, ""tracks"": [ { ""property"": ""alpha"", ""keys"": [ { ""t"": 2, ""v"": 1 } ] } ]", "t")]
        [TestCase(@"""entity"": ""a"", ""name"": ""c"", ""length"": 1, ""tracks"": [ { ""property"": ""alpha"", ""keys"": [ { ""t"": 0.5, ""v"": 1 }, { ""t"": 0.5, ""v"": 0 } ] } ]", "later")]
        [TestCase(@"""entity"": ""a"", ""name"": ""c"", ""length"": 1, ""tracks"": [ { ""property"": ""alpha"", ""keys"": [ { ""t"": 0, ""v"": 1, ""ease"": ""bounce"" } ] } ]", "ease")]
        [TestCase(@"""entity"": ""a"", ""name"": ""c"", ""length"": 1, ""tracks"": [ { ""property"": ""alpha"", ""keys"": [ { ""t"": 0, ""v"": 1 } ] }, { ""property"": ""alpha"", ""keys"": [ { ""t"": 0, ""v"": 1 } ] } ]", "twice")]
        public void Compile_RefusesBadClips(string clip, string says)
        {
            var json = @"{ ""format"": ""flint.timeline"", ""version"": 1, ""clips"": [ { " + clip + " } ] }";

            var error = Assert.Throws<FlintAssetException>(() => TimelineJson.Compile(json));

            StringAssert.Contains(says, error.Message);
            StringAssert.Contains("Line", error.Message);
        }

        [Test]
        public void Load_RefusesDamagedFiles()
        {
            var bytes = TimelineJson.Compile(Json);
            Array.Resize(ref bytes, bytes.Length - 1);

            Assert.Throws<FlintAssetException>(() => TimelineAsset.Load(bytes));
        }

        [Test]
        public void Library_FindsClipsByEntityAndName_AndTheFirstOfAnEntity()
        {
            Assert.IsTrue(library.TryFind("door", "open", out _));
            Assert.IsFalse(library.TryFind("door", "idle", out _));
            Assert.Throws<FlintAssetException>(() => library.Find("door", "idle"));
            Assert.Throws<FlintAssetException>(() => library.Add(TimelineAsset.Load(TimelineJson.Compile(Json))));
            Assert.IsTrue(library.Has(library.Find("hero", "idle"), TimelineProperty.RotationY));
            Assert.IsFalse(library.Has(library.Find("door", "open"), TimelineProperty.RotationY));
        }

        [Test]
        public void Job_PosesTheEntityFromItsBase()
        {
            var e = Spawn("hero", "idle");

            Step(0.5f);

            Assert.AreEqual(new float2(12, 20), positions.Get(e).Value);
            Assert.AreEqual(0.25f + math.PI / 4, sprites.Get(e).Rotation, 1e-5f);
            Assert.AreEqual(new float2(2, 5), sprites.Get(e).Scale);
            // Alpha 200 times 1 - quadIn(0.25) = 0.9375.
            Assert.AreEqual(0xBC404040u, sprites.Get(e).Color);
            Assert.AreEqual(0.1f, tilts.Get(e).Angles.x, 1e-6f);
            Assert.AreEqual(0.2f + math.PI / 3, tilts.Get(e).Angles.y, 1e-5f);

            Step(0.5f);

            Assert.AreEqual(new float2(14, 20), positions.Get(e).Value);
            Assert.AreEqual(new float2(6, 5), sprites.Get(e).Scale);
        }

        [Test]
        public void Job_LeavesAloneWhatHasNoTrack()
        {
            var e = Spawn("door", "open");
            ref var position = ref positions.Get(e);
            position.Value.x = -3;
            sprites.Get(e).Rotation = 2;

            Step(0.25f);

            Assert.AreEqual(new float2(-3, 20.5f), positions.Get(e).Value);
            Assert.AreEqual(2, sprites.Get(e).Rotation);
            Assert.AreEqual(Base().Color, sprites.Get(e).Color);
        }

        [Test]
        public void Job_Once_StopsAtTheEndOfItsDirection()
        {
            var e = Spawn("door", "open");

            Step(5);

            Assert.AreEqual(22, positions.Get(e).Value.y, 1e-5f);
            Assert.IsTrue(timelines.Get(e).Finished);
            timelines.Get(e).Speed = -1;
            Step(0.5f);
            Assert.AreEqual(21, positions.Get(e).Value.y, 1e-5f);
            Assert.IsFalse(timelines.Get(e).Finished);
        }

        [Test]
        public void Job_Loop_StartsOver_AlsoBackwards()
        {
            var e = Spawn("hero", "idle");

            Step(2.5f);
            Assert.AreEqual(0.5f, timelines.Get(e).Time, 1e-5f);
            Assert.AreEqual(12, positions.Get(e).Value.x, 1e-4f);

            timelines.Get(e).Speed = -1;
            Step(1);
            Assert.AreEqual(1.5f, timelines.Get(e).Time, 1e-5f);
        }

        [TestCase(TimelineLoop.Once, 2.5f, 2f)]
        [TestCase(TimelineLoop.Once, -1f, 0f)]
        [TestCase(TimelineLoop.Loop, 4.5f, 0.5f)]
        [TestCase(TimelineLoop.PingPong, 1.5f, 1.5f)]
        [TestCase(TimelineLoop.PingPong, 2.5f, 1.5f)]
        [TestCase(TimelineLoop.PingPong, -0.5f, 0.5f)]
        [TestCase(TimelineLoop.PingPong, 4.5f, 0.5f)]
        [TestCase(TimelineLoop.Loop, float.NaN, 0f)]
        public void LocalTime_FoldsTheTimeIntoTheClip(TimelineLoop loop, float time, float expected) =>
            Assert.AreEqual(expected, TimelineClipData.LocalTime(2, loop, time), 1e-5f);

        [Test]
        public void Job_PingPong_GoesThereAndBack()
        {
            library.Add(new TimelineAsset(new[]
            {
                new TimelineClipData("bob", "swing", 1, TimelineLoop.PingPong, new[]
                {
                    new TimelineTrackData(TimelineProperty.PositionX, new[] { new TimelineKey(0, 0), new TimelineKey(1, 10) }),
                }),
            }));
            var e = Spawn("bob", "swing");

            Step(1.25f);

            Assert.AreEqual(17.5f, positions.Get(e).Value.x, 1e-4f);
            Step(1);
            Assert.AreEqual(12.5f, positions.Get(e).Value.x, 1e-4f);
        }

        [Test]
        public void Job_SkipsUnknownClipsAndMissingComponents()
        {
            var bare = world.CreateEntity();
            timelines.Add(bare, Timeline2D.Play(library.Find("hero", "idle"), default, default, default));
            var unknown = world.CreateEntity();
            positions.Add(unknown, new Position2D { Value = 7 });
            timelines.Add(unknown, default);

            Step(1);

            Assert.AreEqual(new float2(7, 7), positions.Get(unknown).Value);
            Assert.AreEqual(1, timelines.Get(bare).Time);
        }

        [Test]
        public void Job_DoesNotAllocate()
        {
            Spawn("hero", "idle");
            Spawn("door", "open");
            Action step = () => Step(1f / 60);
            step();

            AllocAssert.Zero(step);
        }
    }
}
