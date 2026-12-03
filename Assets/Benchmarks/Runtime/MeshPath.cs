using Flint.Core;
using Flint.Host;
using UnityEngine;

namespace Flint.Benchmarks
{
    /// <summary>Path A, the engine default: CPU written quad vertices in dynamic meshes.</summary>
    public sealed class MeshPath : IRenderPath
    {
        private readonly BenchWorld world;
        private readonly SpriteRenderQueue queue;
        private readonly SpriteMeshRenderer renderer;
        private readonly System.Diagnostics.Stopwatch watch = new System.Diagnostics.Stopwatch();

        /// <summary>Draws <paramref name="world"/> with <paramref name="material"/> (Flint/Sprite).</summary>
        public MeshPath(BenchWorld world, Material material)
        {
            this.world = world;
            queue = new SpriteRenderQueue(world.Count);
            renderer = new SpriteMeshRenderer(material);
        }

        /// <inheritdoc />
        public string Name => "flintA";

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
