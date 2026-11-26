using Flint.Core;
using Unity.Collections;
using Unity.Collections.LowLevel.Unsafe;
using UnityEngine;

namespace Flint.Benchmarks
{
    /// <summary>
    /// Path B: the CPU culls, sorts and writes 32 bytes per sprite (<see cref="SpriteInstanceWriter"/>); the vertex shader
    /// expands the quads from structured buffers and one <c>Graphics.RenderPrimitives</c> call draws everything.
    /// Needs structured buffers in vertex shaders, which WebGL does not have.
    /// </summary>
    public sealed unsafe class InstancedPath : IRenderPath
    {
        private static readonly int InstancesId = Shader.PropertyToID("_Instances");
        private static readonly int SpritesId = Shader.PropertyToID("_Sprites");

        private readonly BenchWorld world;
        private readonly SpriteInstanceWriter writer;
        private readonly GraphicsBuffer instances;
        private readonly GraphicsBuffer table;
        private readonly System.Diagnostics.Stopwatch watch = new System.Diagnostics.Stopwatch();
        private RenderParams renderParams;

        /// <summary>True when the device can run this path.</summary>
        public static bool IsSupported => SystemInfo.supportsComputeShaders && SystemInfo.maxComputeBufferInputsVertex >= 2;

        /// <summary>Draws <paramref name="world"/> with <paramref name="material"/> (Flint/SpriteInstanced).</summary>
        public InstancedPath(BenchWorld world, Material material)
        {
            this.world = world;
            writer = new SpriteInstanceWriter(world.Count);
            instances = new GraphicsBuffer(GraphicsBuffer.Target.Structured, Mathf.Max(world.Count, 1), sizeof(SpriteInstance));
            table = new GraphicsBuffer(GraphicsBuffer.Target.Structured, world.Table.Count, sizeof(SpriteInfo));
            var definitions = NativeArrayUnsafeUtility.ConvertExistingDataToNativeArray<SpriteInfo>(world.Table.Pointer, world.Table.Count, Allocator.None);
#if ENABLE_UNITY_COLLECTIONS_CHECKS
            NativeArrayUnsafeUtility.SetAtomicSafetyHandle(ref definitions, AtomicSafetyHandle.GetTempMemoryHandle());
#endif
            table.SetData(definitions);

            var properties = new MaterialPropertyBlock();
            properties.SetBuffer(InstancesId, instances);
            properties.SetBuffer(SpritesId, table);
            var min = world.View.Min;
            var max = world.View.Max;
            renderParams = new RenderParams(material)
            {
                matProps = properties,
                worldBounds = new Bounds(new Vector3((min.x + max.x) / 2, (min.y + max.y) / 2, 0), new Vector3(max.x - min.x, max.y - min.y, 2)),
            };
        }

        /// <inheritdoc />
        public string Name => "instanced";

        /// <inheritdoc />
        public double PrepareMs { get; private set; }

        /// <inheritdoc />
        public void Render()
        {
            watch.Restart();
            writer.Prepare(world.Sprites, world.Positions, world.Table, world.View);
            PrepareMs = watch.Elapsed.TotalMilliseconds;
            if (writer.Count == 0) return;
            instances.SetData(writer.AsArray());
            Graphics.RenderPrimitives(renderParams, MeshTopology.Triangles, 6, writer.Count);
        }

        /// <inheritdoc />
        public void Dispose()
        {
            instances.Dispose();
            table.Dispose();
            writer.Dispose();
        }
    }
}
