using System;
using System.Collections.Generic;
using System.Linq;
using Flint.TestSupport;
using NUnit.Framework;
using Unity.Mathematics;

namespace Flint.Core.Tests
{
    public sealed class ContactTrackerTests
    {
        private World world;
        private ComponentStore<Position2D> positions;
        private ComponentStore<Collider2D> colliders;
        private CollisionDetector detector;
        private ContactTracker tracker;

        [SetUp]
        public void SetUp()
        {
            world = new World(128);
            positions = world.Register<Position2D>(128);
            colliders = world.Register<Collider2D>(128);
            detector = new CollisionDetector(128, 512);
            tracker = new ContactTracker(512);
        }

        [TearDown]
        public void TearDown()
        {
            tracker.Dispose();
            detector.Dispose();
            world.Dispose();
        }

        private Entity Body(float x)
        {
            var e = world.CreateEntity();
            positions.Add(e, new Position2D { Value = new float2(x, 0) });
            colliders.Add(e, Collider2D.Box(0.5f));
            return e;
        }

        private void Step()
        {
            detector.Detect(colliders.View(), positions.View());
            tracker.Update(detector.Contacts);
        }

        private (Entity, Entity)[] Began() => Enumerable.Range(0, tracker.BeganCount).Select(i => (tracker.Began(i).A, tracker.Began(i).B)).ToArray();
        private (Entity, Entity)[] Ended() => Enumerable.Range(0, tracker.EndedCount).Select(i => (tracker.Ended(i).A, tracker.Ended(i).B)).ToArray();

        [Test]
        public void APair_BeginsOnce_Stays_AndEndsOnce()
        {
            var a = Body(0);
            var b = Body(5);
            Step();
            Assert.AreEqual(0, tracker.BeganCount);
            positions.Get(b).Value.x = 0.5f;
            Step();
            CollectionAssert.AreEqual(new[] { (a, b) }, Began(), "the lower entity first");
            Assert.AreEqual(0, tracker.EndedCount);
            Assert.IsTrue(tracker.Touching(a, b));
            Assert.IsTrue(tracker.Touching(b, a));
            Step();
            Assert.AreEqual(0, tracker.BeganCount);
            Assert.AreEqual(0, tracker.EndedCount);
            Assert.IsTrue(tracker.Touching(a, b));
            positions.Get(b).Value.x = 5;
            Step();
            CollectionAssert.AreEqual(new[] { (a, b) }, Ended());
            Assert.IsFalse(tracker.Touching(a, b));
            Step();
            Assert.AreEqual(0, tracker.EndedCount);
        }

        [Test]
        public void ThePairIsTheSame_HoweverTheDetectorOrdersIt()
        {
            var a = Body(0);
            var b = Body(0.5f);
            Step();
            // Moving a to the end of the store makes the detector report (b, a).
            colliders.Remove(a);
            colliders.Add(a, Collider2D.Box(0.5f));
            Step();
            Assert.AreEqual(0, tracker.BeganCount);
            Assert.AreEqual(0, tracker.EndedCount);
        }

        [Test]
        public void ADestroyedEntity_EndsItsContacts_AndItsSuccessorBeginsAnew()
        {
            var a = Body(0);
            var b = Body(0.5f);
            Step();
            world.DestroyEntity(b);
            var c = Body(0.5f);
            Assert.AreEqual(b.Index, c.Index, "the slot is reused");
            Step();
            CollectionAssert.AreEqual(new[] { (a, b) }, Ended());
            CollectionAssert.AreEqual(new[] { (a, c) }, Began());
        }

        [Test]
        public void Clear_ForgetsSilently()
        {
            Body(0);
            Body(0.5f);
            Step();
            tracker.Clear();
            Assert.AreEqual(0, tracker.BeganCount);
            Step();
            Assert.AreEqual(1, tracker.BeganCount);
        }

        [Test]
        public void Random_BeganAndEndedMatchSetDifferences()
        {
            var random = new FlintRandom(11);
            var bodies = new Entity[60];
            for (var i = 0; i < bodies.Length; i++) bodies[i] = Body(random.NextFloat(-10, 10));
            var before = new HashSet<(Entity, Entity)>();
            for (var step = 0; step < 50; step++)
            {
                foreach (var body in bodies) positions.Get(body).Value.x += random.NextFloat(-1, 1);
                Step();
                var now = new HashSet<(Entity, Entity)>();
                for (var i = 0; i < detector.Count; i++)
                {
                    var contact = detector[i];
                    now.Add(contact.A.Index < contact.B.Index ? (contact.A, contact.B) : (contact.B, contact.A));
                }

                CollectionAssert.AreEquivalent(now.Except(before).ToArray(), Began(), $"began in step {step}");
                CollectionAssert.AreEquivalent(before.Except(now).ToArray(), Ended(), $"ended in step {step}");
                before = now;
            }
        }

        [Test]
        public void Growth_IsCounted_AndUpdatingAllocatesNothing()
        {
            using var small = new ContactTracker(1);
            for (var i = 0; i < 6; i++) Body(0);
            detector.Detect(colliders.View(), positions.View());
            small.Update(detector.Contacts);
            Assert.AreEqual(15, small.BeganCount);
            Assert.Greater(small.GrowthCount, 0);
            AllocAssert.Zero(Step);
            Assert.AreEqual(0, tracker.GrowthCount);
        }

        [Test]
        public void Misuse_IsRefused()
        {
            Assert.Throws<ArgumentOutOfRangeException>(() => new ContactTracker(-1));
            Assert.Throws<ArgumentOutOfRangeException>(() => tracker.Began(0));
            Assert.Throws<ArgumentOutOfRangeException>(() => tracker.Ended(0));
            var disposed = new ContactTracker(4);
            disposed.Dispose();
            disposed.Dispose();
            Assert.Throws<ObjectDisposedException>(() => disposed.Update(default));
            Assert.AreEqual(0, disposed.BeganCount);
        }
    }
}
