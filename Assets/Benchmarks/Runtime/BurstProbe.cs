using Unity.Burst;
using Unity.Collections;
using Unity.Jobs;

namespace Flint.Benchmarks
{
    /// <summary>
    /// Whether this player really runs jobs as Burst code. A stripped build can silently fall back to managed code, so
    /// every result file says it.
    /// </summary>
    public static class BurstProbe
    {
        /// <summary>Runs a job that can only tell whether it was compiled.</summary>
        public static bool IsCompiled()
        {
            using var result = new NativeArray<int>(1, Allocator.TempJob);
            new Probe { Result = result }.Run();
            return result[0] == 1;
        }

        [BurstCompile(CompileSynchronously = true)]
        private struct Probe : IJob
        {
            public NativeArray<int> Result;

            public void Execute()
            {
                var compiled = 1;
                Managed(ref compiled);
                Result[0] = compiled;
            }

            // Burst leaves this call out.
            [BurstDiscard]
            private static void Managed(ref int compiled) => compiled = 0;
        }
    }
}
