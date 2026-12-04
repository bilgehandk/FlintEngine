using Flint.Core;
using NUnit.Framework;
using Unity.Jobs;

namespace Flint.Core.Tests
{
    public sealed class DocsExampleTimelineMotionTests
    {
        [Test]
        public void Docs_TimelineEventsExample_HearsAndBlends()
        {
            using var library = new TimelineLibrary();
            library.Add(TimelineAsset.Load(TimelineJson.Compile(@"{ ""format"": ""flint.timeline"", ""version"": 1, ""clips"": [
              { ""entity"": ""hero"", ""name"": ""walk"", ""length"": 1, ""loop"": ""loop"", ""events"": [ { ""t"": 0.5, ""name"": ""step"" } ], ""tracks"": [] },
              { ""entity"": ""hero"", ""name"": ""stand"", ""length"": 1, ""tracks"": [] } ] }")));
            using var world = new World(4);
            var positions = world.Register<Position2D>(4);
            var timelines = world.Register<Timeline2D>(4);
            var hero = world.CreateEntity();
            timelines.Add(hero, Timeline2D.Play(library.Find("hero", "walk"), default, default, default));
            var steps = 0;

            // snippet:timeline-events
            // Once: a queue with room for one step's events, and the numbers of the names to listen for.
            using var events = new TimelineEvents(64);
            var footstep = library.EventId("step");

            // In every FixedStep: run the job, then read what it passed.
            new PlayTimelinesJob
            {
                Timelines = timelines.View(), Positions = positions.View(), Clips = library.View(),
                Events = events.View(), DeltaTime = 0.6f,
            }.Run();
            for (var i = 0; i < events.Count; i++)
                if (events[i].Name == footstep) steps++; // play a sound at events[i].Entity

            // Blend into another clip over a fifth of a second.
            timelines.Get(hero).CrossFade(library.Find("hero", "stand"), 0.2f);
            // endsnippet

            Assert.AreEqual(1, steps);
            Assert.IsTrue(timelines.Get(hero).Fading);
        }
    }
}
