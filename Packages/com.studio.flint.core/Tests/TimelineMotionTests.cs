using System;
using System.Collections.Generic;
using Flint.TestSupport;
using NUnit.Framework;
using Unity.Jobs;
using Unity.Mathematics;

namespace Flint.Core.Tests
{
    // Curves between keys, events on the way and blending from one clip into another.
    public sealed class TimelineMotionTests
    {
        private const string Json = @"{ ""format"": ""flint.timeline"", ""version"": 1, ""clips"": [
  { ""entity"": ""hero"", ""name"": ""walk"", ""length"": 1, ""loop"": ""loop"",
    ""events"": [ { ""t"": 0, ""name"": ""left"" }, { ""t"": 0.5, ""name"": ""right"" } ],
    ""tracks"": [ { ""property"": ""position.x"", ""keys"": [ { ""t"": 0, ""v"": 0, ""ease"": ""curve"", ""curve"": [0.42, 0, 1, 1] }, { ""t"": 1, ""v"": 8 } ] } ] },
  { ""entity"": ""hero"", ""name"": ""hop"", ""length"": 1, ""loop"": ""pingpong"", ""events"": [ { ""t"": 0.25, ""name"": ""up"" }, { ""t"": 1, ""name"": ""top"" } ], ""tracks"": [] },
  { ""entity"": ""hero"", ""name"": ""hit"", ""length"": 1, ""events"": [ { ""t"": 0.5, ""name"": ""right"" }, { ""t"": 1, ""name"": ""end"" } ],
    ""tracks"": [ { ""property"": ""position.x"", ""keys"": [ { ""t"": 0, ""v"": 10 } ] }, { ""property"": ""scale.x"", ""keys"": [ { ""t"": 0, ""v"": 3 } ] } ] },
  { ""entity"": ""hero"", ""name"": ""still"", ""length"": 1, ""tracks"": [ { ""property"": ""position.y"", ""keys"": [ { ""t"": 0, ""v"": 2 } ] } ] } ] }";

        private TimelineLibrary library;
        private TimelineEvents events;
        private World world;
        private ComponentStore<Timeline2D> timelines;
        private ComponentStore<Position2D> positions;
        private ComponentStore<Sprite2D> sprites;
        private Entity hero;

        [SetUp]
        public void SetUp()
        {
            library = new TimelineLibrary();
            library.Add(TimelineAsset.Load(TimelineJson.Compile(Json)));
            events = new TimelineEvents(8);
            world = new World(4);
            timelines = world.Register<Timeline2D>(4);
            positions = world.Register<Position2D>(4);
            sprites = world.Register<Sprite2D>(4);
            hero = world.CreateEntity();
            positions.Add(hero, default);
            sprites.Add(hero, new Sprite2D { Scale = 1, Color = uint.MaxValue });
        }

        [TearDown]
        public void TearDown()
        {
            world.Dispose();
            events.Dispose();
            library.Dispose();
        }

        private void Play(string clip, float speed = 1) =>
            timelines.Set(hero, Timeline2D.Play(library.Find("hero", clip), default, sprites.Get(hero), default, speed));

        private void Step(float deltaTime) => new PlayTimelinesJob
        {
            Timelines = timelines.View(), Positions = positions.View(), Sprites = sprites.View(),
            Clips = library.View(), Events = events.View(), DeltaTime = deltaTime,
        }.Run();

        private string Heard()
        {
            var names = new List<string>();
            for (var i = 0; i < events.Count; i++)
            {
                Assert.AreEqual(hero, events[i].Entity);
                names.Add(library.NameOfEvent(events[i].Name));
            }

            return string.Join(" ", names);
        }

        private float X => positions.Get(hero).Value.x;

        [Test]
        public void Bezier_FollowsItsHandles()
        {
            Assert.AreEqual(0.3f, Easing.Bezier(new float4(0.25f, 0.25f, 0.75f, 0.75f), 0.3f), 1e-4f);
            // The values CSS gives for ease-in-out and a curve that overshoots.
            Assert.AreEqual(0.5f, Easing.Bezier(new float4(0.42f, 0, 0.58f, 1), 0.5f), 1e-4f);
            Assert.AreEqual(0.3154f, Easing.Bezier(new float4(0.42f, 0, 1, 1), 0.5f), 1e-3f);
            Assert.Greater(Easing.Bezier(new float4(0.3f, 1.6f, 0.6f, 1.2f), 0.7f), 1);
            Assert.AreEqual(0, Easing.Bezier(new float4(1, 0, 0, 1), -2));
            Assert.AreEqual(1, Easing.Bezier(new float4(1, 0, 0, 1), 2));
            // Steep handles, where Newton's method alone would stray.
            Assert.AreEqual(0.5f, Easing.Bezier(new float4(1, 0, 0, 1), 0.5f), 1e-3f);
        }

        [Test]
        public void CurveKeys_SurviveCompiling_AndShapeTheMotion()
        {
            var clip = TimelineAsset.Load(TimelineJson.Compile(Json)).Clips[0];
            Assert.AreEqual(Ease.Curve, clip.Tracks[0].Keys[0].Ease);
            Assert.AreEqual(new float4(0.42f, 0, 1, 1), clip.Tracks[0].Keys[0].Curve);
            Play("walk");

            Step(0.5f);

            Assert.AreEqual(8 * 0.3154f, X, 1e-2f);
        }

        [Test]
        public void Events_SurviveCompiling()
        {
            var clip = TimelineAsset.Load(TimelineJson.Compile(Json)).Clips[0];

            Assert.AreEqual(2, clip.Events.Count);
            Assert.AreEqual("right", clip.Events[1].Name);
            Assert.AreEqual(0.5f, clip.Events[1].Time);
        }

        [TestCase(@"""events"": [ { ""t"": 2, ""name"": ""a"" } ]", "t")]
        [TestCase(@"""events"": [ { ""t"": 0.5, ""name"": """" } ]", "name")]
        [TestCase(@"""events"": [ { ""t"": 0.5, ""name"": ""a"" }, { ""t"": 0.25, ""name"": ""b"" } ]", "order")]
        [TestCase(@"""tracks2"": 1", "tracks2")]
        [TestCase(@"""events"": [], ""tracks"": [ { ""property"": ""alpha"", ""keys"": [ { ""t"": 0, ""v"": 1, ""ease"": ""curve"" } ] } ]", "curve")]
        [TestCase(@"""tracks"": [ { ""property"": ""alpha"", ""keys"": [ { ""t"": 0, ""v"": 1, ""ease"": ""curve"", ""curve"": [2, 0, 1, 1] } ] } ]", "between 0 and 1")]
        [TestCase(@"""tracks"": [ { ""property"": ""alpha"", ""keys"": [ { ""t"": 0, ""v"": 1, ""curve"": [0, 0, 1, 1] } ] } ]", "curve")]
        public void Compile_RefusesBadCurvesAndEvents(string rest, string says)
        {
            if (!rest.Contains("\"tracks\"")) rest += @", ""tracks"": []";
            var json = @"{ ""format"": ""flint.timeline"", ""version"": 1, ""clips"": [ { ""entity"": ""a"", ""name"": ""c"", ""length"": 1, " + rest + " } ] }";

            var error = Assert.Throws<FlintAssetException>(() => TimelineJson.Compile(json));

            StringAssert.Contains(says, error.Message);
        }

        [Test]
        public void Events_AreReportedOnce_AsTheyArePassed_AlsoRoundTheLoop()
        {
            Play("walk");

            Step(0.25f);
            Assert.AreEqual("left", Heard(), "the start counts when playing begins");
            Step(0.25f);
            Assert.AreEqual("right", Heard());
            Step(0.25f);
            Assert.AreEqual(string.Empty, Heard(), "the queue holds one step");
            Step(0.5f);
            Assert.AreEqual("left", Heard());
        }

        [Test]
        public void Events_AreReportedBackwards_InThatOrder()
        {
            Play("walk", -1);

            Step(0.75f);

            Assert.AreEqual("left right", Heard());
        }

        [Test]
        public void Events_OfAPingPong_AreReportedBothWays()
        {
            Play("hop");

            Step(0.9f);
            Assert.AreEqual("up", Heard());
            Step(0.5f);
            Assert.AreEqual("top", Heard(), "once at the turn");
            Step(0.5f);
            Assert.AreEqual("up", Heard());
        }

        [Test]
        public void Events_OfAClipPlayedOnce_EndWithIt_AndALongStepReportsEachOnce()
        {
            Play("hit");

            Step(30);
            Assert.AreEqual("right end", Heard());
            Step(1);
            Assert.AreEqual(string.Empty, Heard());

            Play("walk");
            Step(30.75f);
            Assert.AreEqual("left right left", Heard(), "one round, with both ends of it");
        }

        [Test]
        public void AFullQueue_CountsWhatItLoses_AndNoQueueCostsNothing()
        {
            events.Dispose();
            events = new TimelineEvents(1);
            Play("walk");

            Step(0.75f);

            Assert.AreEqual(1, events.Count);
            Assert.AreEqual(1, events.Dropped);
            new PlayTimelinesJob { Timelines = timelines.View(), Positions = positions.View(), Clips = library.View(), DeltaTime = 1 }.Run();
        }

        [Test]
        public void CrossFade_BlendsFromTheOldClipIntoTheNew()
        {
            Play("still");
            Step(0.1f);
            timelines.Get(hero).CrossFade(library.Find("hero", "hit"), 1);

            Step(0.5f);

            // Half way: x from untouched 0 to 10, y from 2 back to 0, width from 1 to 3.
            Assert.AreEqual(5, X, 1e-4f);
            Assert.AreEqual(1, positions.Get(hero).Value.y, 1e-4f);
            Assert.AreEqual(2, sprites.Get(hero).Scale.x, 1e-4f);
            Assert.IsTrue(timelines.Get(hero).Fading);
            Assert.AreEqual("right", Heard(), "events come from the new clip");

            Step(0.5f);

            Assert.AreEqual(10, X, 1e-4f);
            Assert.AreEqual(0, positions.Get(hero).Value.y, 1e-4f);
            Assert.AreEqual(3, sprites.Get(hero).Scale.x, 1e-4f);
            Assert.IsFalse(timelines.Get(hero).Fading);
        }

        [Test]
        public void CrossFade_OfNoLength_Switches()
        {
            Play("still");
            timelines.Get(hero).CrossFade(library.Find("hero", "hit"), 0);

            Step(0.1f);

            Assert.AreEqual(10, X, 1e-4f);
            Assert.IsFalse(timelines.Get(hero).Fading);
        }

        [Test]
        public void EventsAndFading_DoNotAllocate()
        {
            Play("walk");
            Action step = () =>
            {
                timelines.Get(hero).CrossFade(library.Find("hero", "walk"), 1);
                Step(0.6f);
            };
            step();

            AllocAssert.Zero(step);
        }
    }
}
