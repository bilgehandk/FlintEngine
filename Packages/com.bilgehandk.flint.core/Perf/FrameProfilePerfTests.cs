using System;
using Flint.TestSupport;
using NUnit.Framework;
using Unity.PerformanceTesting;

namespace Flint.Core.Perf
{
    public sealed class FrameProfilePerfTests
    {
        // What an open debugger costs every time it reads ten seconds of frames.
        [Test, Performance, Category("Performance")]
        public void Profile_AverageAndWorstOf600()
        {
            var profile = new FrameProfile(600);
            for (var i = 0; i < 700; i++) profile.Add(new FrameSample { Step = i, Total = i, Entities = i });
            var total = 0f;

            Action step = () => total += profile.Average().Total + profile.Worst().Total;

            PerfGate.Measure("profile.summary.600", 0.1, step, samples: 100);
            Assert.Greater(total, 0);
        }
    }
}
