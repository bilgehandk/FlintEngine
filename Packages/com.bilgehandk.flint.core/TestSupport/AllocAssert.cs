using System;
using NUnit.Framework;
using UnityEngine.Profiling;

namespace Flint.TestSupport
{
    /// <summary>
    /// Counts managed allocations on the current thread with the "GC.Alloc" profiler recorder.
    /// <c>GC.GetAllocatedBytesForCurrentThread</c> is not used: it always returns 0 on Unity's Mono.
    /// </summary>
    public static class AllocAssert
    {
        /// <summary>Returns the number of GC allocations made while running <paramref name="action"/>.</summary>
        public static int Count(Action action, int iterations)
        {
            var recorder = Recorder.Get("GC.Alloc");
            recorder.FilterToCurrentThread();
            recorder.enabled = false;
            recorder.enabled = true;
            for (var i = 0; i < iterations; i++) action();
            recorder.enabled = false;
            var count = recorder.sampleBlockCount;
            recorder.CollectFromAllThreads();
            return count;
        }

        /// <summary>Warms <paramref name="action"/> up, then asserts that it never allocates.</summary>
        public static void Zero(Action action, int iterations = 100, int warmup = 3)
        {
            for (var i = 0; i < warmup; i++) action();
            var count = Count(action, iterations);
            Assert.AreEqual(0, count, $"Expected 0 GC allocations over {iterations} iterations, got {count}.");
        }
    }
}
