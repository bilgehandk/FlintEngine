using System;
using Flint.Core;
using Unity.Profiling;

namespace Flint.Host
{
    /// <summary>Engine-free frame logic: fixed steps, one render call, then one draw.</summary>
    public sealed class HostLoop : IDisposable
    {
        private static readonly ProfilerMarker StepMarker = new ProfilerMarker("Flint.Host.FixedStep");
        private static readonly ProfilerMarker RenderMarker = new ProfilerMarker("Flint.Host.Render");
        private static readonly ProfilerMarker DrawMarker = new ProfilerMarker("Flint.Host.Draw");

        private readonly IFlintApp app;
        private readonly ISpriteDrawer drawer;
        private FixedTimestep time = new FixedTimestep(60);

        /// <summary>
        /// Creates the world and the sprite queue and initializes the app.
        /// <paramref name="drawer"/> may be null for headless runs; the loop does not own it.
        /// </summary>
        public HostLoop(IFlintApp app, int entityCapacity, ISpriteDrawer drawer = null, int spriteCapacity = 1024)
        {
            this.app = app ?? throw new ArgumentNullException(nameof(app));
            if (spriteCapacity < 0) throw new ArgumentOutOfRangeException(nameof(spriteCapacity));
            this.drawer = drawer;
            World = new World(entityCapacity);
            Sprites = new SpriteRenderQueue(spriteCapacity);
            try
            {
                app.Initialize(World);
            }
            catch
            {
                Dispose();
                throw;
            }
        }

        /// <summary>The simulated world.</summary>
        public World World { get; }

        /// <summary>The queue handed to <see cref="IFlintApp.Render"/> and drawn afterwards.</summary>
        public SpriteRenderQueue Sprites { get; }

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

            using (RenderMarker.Auto()) app.Render(World, time.Alpha, Sprites);
            if (drawer != null)
            {
                using (DrawMarker.Auto()) drawer.Draw(Sprites);
            }

            return steps;
        }

        /// <inheritdoc />
        public void Dispose()
        {
            Sprites.Dispose();
            World.Dispose();
        }
    }
}
