using System;
using Flint.Core;
using Unity.Profiling;

namespace Flint.Host
{
    /// <summary>Engine-free frame logic: fixed steps followed by one render call.</summary>
    public sealed class HostLoop : IDisposable
    {
        private static readonly ProfilerMarker StepMarker = new ProfilerMarker("Flint.Host.FixedStep");
        private static readonly ProfilerMarker RenderMarker = new ProfilerMarker("Flint.Host.Render");

        private readonly IFlintApp app;
        private FixedTimestep time = new FixedTimestep(60);

        /// <summary>Creates the world and initializes the app.</summary>
        public HostLoop(IFlintApp app, int entityCapacity)
        {
            this.app = app ?? throw new ArgumentNullException(nameof(app));
            World = new World(entityCapacity);
            try
            {
                app.Initialize(World);
            }
            catch
            {
                World.Dispose();
                throw;
            }
        }

        /// <summary>The simulated world.</summary>
        public World World { get; }

        /// <summary>Number of fixed steps simulated so far.</summary>
        public long Tick => time.Tick;

        /// <summary>Runs one frame and returns the number of fixed steps it simulated.</summary>
        public int Frame(double deltaTime)
        {
            var steps = time.Advance(deltaTime);
            var step = (float)time.Step;
            for (var i = 0; i < steps; i++)
            {
                using (StepMarker.Auto()) app.FixedStep(World, step);
            }

            using (RenderMarker.Auto()) app.Render(World, time.Alpha);
            return steps;
        }

        /// <inheritdoc />
        public void Dispose() => World.Dispose();
    }
}
