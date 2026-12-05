using Flint.Core;
using Flint.Host;
using UnityEngine;

namespace Flint.Benchmarks
{
    /// <summary>Path A fed with records of 24 bytes a sprite: <see cref="SpriteInstanceRenderer"/>.</summary>
    public sealed class CompactPath : IRenderPath
    {
        private readonly BenchWorld world;
        private readonly SpriteRenderQueue queue;
        private readonly SpriteInstanceRenderer renderer;
        private readonly System.Diagnostics.Stopwatch watch = new System.Diagnostics.Stopwatch();

        /// <summary>Draws <paramref name="world"/> with the texture of <paramref name="material"/> (Flint/Sprite).</summary>
        public CompactPath(BenchWorld world, Material material)
        {
            this.world = world;
            queue = new SpriteRenderQueue(world.Count) { WantsInstances = true };
            renderer = new SpriteInstanceRenderer(new[] { material });
        }

        /// <inheritdoc />
        public string Name => "flintC";

        /// <inheritdoc />
        public double PrepareMs { get; private set; }

        /// <inheritdoc />
        public void Render()
        {
            watch.Restart();
            queue.Prepare(world.Sprites, world.Positions, world.Table, world.View);
            PrepareMs = watch.Elapsed.TotalMilliseconds;
            renderer.Draw(queue);
        }

        /// <inheritdoc />
        public void Dispose()
        {
            renderer.Dispose();
            queue.Dispose();
        }
    }
}
