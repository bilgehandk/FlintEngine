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

        /// <summary>Draws <paramref name="world"/> with <paramref name="material"/> (Flint/Sprite).</summary>
        public MeshPath(BenchWorld world, Material material)
        {
            this.world = world;
            queue = new SpriteRenderQueue(world.Count);
            renderer = new SpriteMeshRenderer(material);
        }

        /// <inheritdoc />
        public string Name => "mesh";

        /// <inheritdoc />
        public void Render()
        {
            queue.Prepare(world.Sprites, world.Positions, world.Table, world.View);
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
