using System;
using Flint.TestSupport;
using NUnit.Framework;
using Unity.PerformanceTesting;

namespace Flint.Core.Perf
{
    public sealed class TextPerfTests
    {
        // Far more texts than a screen shows in a frame.
        [Test, Performance, Category("Performance")]
        public void TextTable_Look10kUp()
        {
            const int count = 500;
            var keys = new string[count];
            var values = new string[count][];
            for (var i = 0; i < count; i++)
            {
                keys[i] = "key." + i;
                values[i] = new[] { "en" + i, "tr" + i };
            }

            var texts = new TextTable(new[] { "en", "tr" }, keys, values);
            var sum = 0;
            Action frame = () =>
            {
                for (var i = 0; i < 10_000; i++) sum += texts.Get(keys[i % count]).Length;
            };
            PerfGate.Measure("text.lookup.10k", 2.0, frame, samples: 100);
            Assert.Greater(sum, 0);
            AllocAssert.Zero(frame);
        }
    }
}
