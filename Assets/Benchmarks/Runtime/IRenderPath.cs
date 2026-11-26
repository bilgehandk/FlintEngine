using System;

namespace Flint.Benchmarks
{
    /// <summary>One way of putting a <see cref="BenchWorld"/> on screen.</summary>
    public interface IRenderPath : IDisposable
    {
        /// <summary>Short identifier used in result files.</summary>
        string Name { get; }

        /// <summary>Does this frame's CPU work and submits the draws.</summary>
        void Render();

        /// <summary>Milliseconds the last <see cref="Render"/> spent before handing data to the GPU (cull, sort, write).</summary>
        double PrepareMs { get; }
    }
}
