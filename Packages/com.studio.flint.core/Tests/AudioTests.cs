using System;
using Flint.TestSupport;
using NUnit.Framework;

namespace Flint.Core.Tests
{
    public sealed class AudioTests
    {
        private static readonly SoundCatalog Catalog = new SoundCatalog(new[] { "shot", "hit", "music", "step" }, new[] { 1f, 0.5f, 10f, 0.1f });
        private static SoundId Shot => Catalog.Find("shot");
        private static SoundId Hit => Catalog.Find("hit");
        private static SoundId Music => Catalog.Find("music");
        private static SoundId Step => Catalog.Find("step");

        [Test]
        public void Catalog_FindsSoundsByName()
        {
            Assert.AreEqual(4, Catalog.Count);
            Assert.AreEqual(0.5f, Catalog.Length(Hit));
            Assert.IsTrue(Catalog.TryFind("music", out var found));
            Assert.AreEqual(Music, found);
            Assert.IsFalse(Catalog.TryFind("nothing", out var missing));
            Assert.IsFalse(Catalog.TryFind(null, out _));
            Assert.AreEqual(default(SoundId), missing);
            Assert.Throws<ArgumentException>(() => Catalog.Find("nothing"));
            Assert.AreEqual(0, Catalog.Length(default));
            Assert.AreEqual(0, SoundCatalog.Empty.Count);
        }

        [Test]
        public void Catalog_RejectsInvalidData()
        {
            Assert.Throws<ArgumentNullException>(() => new SoundCatalog(null, new float[0]));
            Assert.Throws<ArgumentNullException>(() => new SoundCatalog(new string[0], null));
            Assert.Throws<ArgumentException>(() => new SoundCatalog(new[] { "a" }, new float[0]));
            Assert.Throws<ArgumentException>(() => new SoundCatalog(new[] { "a", "a" }, new[] { 1f, 1f }));
            Assert.Throws<ArgumentException>(() => new SoundCatalog(new[] { "" }, new[] { 1f }));
            Assert.Throws<ArgumentException>(() => new SoundCatalog(new[] { "a" }, new[] { -1f }));
            Assert.Throws<ArgumentException>(() => new SoundCatalog(new[] { "a" }, new[] { float.NaN }));
        }

        [Test]
        public void Queue_KeepsRequestsInOrder_AndClamps()
        {
            var queue = new AudioQueue(4);
            queue.Play(Shot);
            queue.Play(Hit, volume: 7, pitch: -1, priority: 3);
            Assert.AreEqual(2, queue.Count);
            Assert.AreEqual(Shot, queue[0].Sound);
            Assert.AreEqual(1, queue[0].Volume);
            Assert.AreEqual(1, queue[0].Pitch);
            Assert.AreEqual(1, queue[1].Volume);
            Assert.AreEqual(1, queue[1].Pitch);
            Assert.AreEqual(3, queue[1].Priority);
            queue.Clear();
            Assert.AreEqual(0, queue.Count);
            Assert.Throws<ArgumentOutOfRangeException>(() => _ = queue[0]);
        }

        [Test]
        public void Queue_IgnoresSilentAndUnknownRequests()
        {
            var queue = new AudioQueue(4);
            queue.Play(default);
            queue.Play(Shot, volume: 0);
            queue.Play(Shot, volume: float.NaN);
            Assert.AreEqual(0, queue.Count);
            Assert.AreEqual(0, queue.Dropped);
        }

        [Test]
        public void Queue_MergesTheSameSound_KeepingTheLoudestAndTheHighestPriority()
        {
            var queue = new AudioQueue(4);
            queue.Play(Shot, volume: 0.4f, pitch: 1, priority: 5);
            queue.Play(Shot, volume: 0.8f, pitch: 2, priority: 1);
            queue.Play(Shot, volume: 0.1f, pitch: 3);
            Assert.AreEqual(1, queue.Count);
            Assert.AreEqual(0.8f, queue[0].Volume);
            Assert.AreEqual(2, queue[0].Pitch);
            Assert.AreEqual(5, queue[0].Priority);
        }

        [Test]
        public void Queue_WhenFull_KeepsTheMoreImportantSound()
        {
            var queue = new AudioQueue(2);
            queue.Play(Shot, priority: 2);
            queue.Play(Hit, priority: 1);
            queue.Play(Step, priority: 1);
            Assert.AreEqual(Hit, queue[1].Sound, "an equal priority does not push anything out");
            queue.Play(Music, priority: 9);
            Assert.AreEqual(Music, queue[1].Sound);
            Assert.AreEqual(2, queue.Count);
            Assert.AreEqual(2, queue.Dropped);
            Assert.Throws<ArgumentOutOfRangeException>(() => new AudioQueue(0));
        }

        private static SoundRequest Request(SoundId sound, int priority = 0, float pitch = 1) =>
            new SoundRequest { Sound = sound, Volume = 1, Pitch = pitch, Priority = priority };

        [Test]
        public void Voices_UsesFreeVoicesFirst_AndFreesThemWhenTheSoundEnds()
        {
            var voices = new VoicePool(2);
            Assert.AreEqual(2, voices.Count);
            Assert.AreEqual(0, voices.Acquire(Request(Shot), 0, 1));
            Assert.AreEqual(1, voices.Acquire(Request(Hit), 0, 0.5f));
            Assert.IsTrue(voices.IsBusy(1, 0.4));
            Assert.IsFalse(voices.IsBusy(1, 0.5));
            Assert.AreEqual(1, voices.Acquire(Request(Step), 0.6, 0.1f));
        }

        [Test]
        public void Voices_PitchChangesHowLongAVoiceIsBusy()
        {
            var voices = new VoicePool(1);
            voices.Acquire(Request(Shot, pitch: 2), 10, 1);
            Assert.IsTrue(voices.IsBusy(0, 10.49));
            Assert.IsFalse(voices.IsBusy(0, 10.5));
        }

        [Test]
        public void Voices_WhenAllBusy_StealTheLeastImportant_ThenTheOldest()
        {
            var voices = new VoicePool(3);
            voices.Acquire(Request(Music, priority: 5), 0, 10);
            voices.Acquire(Request(Shot, priority: 1), 0.1, 10);
            voices.Acquire(Request(Hit, priority: 1), 0.2, 10);
            Assert.AreEqual(1, voices.Acquire(Request(Step, priority: 1), 0.3, 10), "the older of the two least important");
            Assert.AreEqual(2, voices.Acquire(Request(Step, priority: 1), 0.4, 10));
            Assert.AreEqual(-1, voices.Acquire(Request(Step, priority: 0), 0.5, 10), "nothing less important is playing");
            Assert.AreEqual(1, voices.Dropped);
        }

        [Test]
        public void Voices_Clear_FreesEverything()
        {
            var voices = new VoicePool(1);
            voices.Acquire(Request(Music, priority: 9), 0, 10);
            voices.Clear();
            Assert.IsFalse(voices.IsBusy(0, 0));
            Assert.AreEqual(0, voices.Acquire(Request(Step), 0, 1));
            Assert.Throws<ArgumentOutOfRangeException>(() => new VoicePool(0));
            Assert.Throws<ArgumentOutOfRangeException>(() => voices.IsBusy(1, 0));
        }

        [Test]
        public void QueueAndVoices_DoNotAllocate()
        {
            var queue = new AudioQueue(4);
            var voices = new VoicePool(4);
            var now = 0.0;
            Action frame = () =>
            {
                queue.Play(Shot);
                queue.Play(Hit, priority: 2);
                queue.Play(Shot, volume: 0.5f);
                for (var i = 0; i < queue.Count; i++) voices.Acquire(queue[i], now, Catalog.Length(queue[i].Sound));
                queue.Clear();
                now += 0.016;
            };
            AllocAssert.Zero(frame);
        }
    }
}
