using System.Linq;
using NUnit.Framework;

namespace Flint.Studio.Tests
{
    public sealed class ConsoleLogTests
    {
        [Test]
        public void Messages_AreCounted_CollapsedWhenRepeated_AndTheOldestDropped()
        {
            var log = new ConsoleLog(3);
            var changes = 0;
            log.Changed += () => changes++;

            log.Add(ConsoleLevel.Info, "a");
            log.Add(ConsoleLevel.Error, "b", "at X");
            log.Add(ConsoleLevel.Error, "b", "at X");
            log.Add(ConsoleLevel.Warning, "c");
            log.Add(ConsoleLevel.Info, "d");

            CollectionAssert.AreEqual(new[] { "b", "c", "d" }, log.Entries.Select(e => e.Message));
            Assert.AreEqual(2, log.Entries[0].Repeats);
            Assert.AreEqual("at X", log.Entries[0].Detail);
            Assert.AreEqual(2, log.Count(ConsoleLevel.Error));
            Assert.AreEqual(1, log.Count(ConsoleLevel.Info));
            Assert.AreEqual(5, changes);
        }

        [Test]
        public void Filtering_ByLevelAndText_AndClearing()
        {
            var log = new ConsoleLog();
            log.Add(ConsoleLevel.Info, "Saved arcade");
            log.Add(ConsoleLevel.Error, "No sprite");
            log.Add(ConsoleLevel.Warning, "Slow sprite");

            CollectionAssert.AreEqual(new[] { "No sprite", "Slow sprite" },
                log.Filter(false, true, true, "SPRITE").Select(e => e.Message));
            CollectionAssert.AreEqual(new[] { "Saved arcade" }, log.Filter(true, false, false, "").Select(e => e.Message));
            log.Clear();
            Assert.AreEqual(0, log.Entries.Count);
            Assert.AreEqual(0, log.Count(ConsoleLevel.Error));
        }
    }
}
