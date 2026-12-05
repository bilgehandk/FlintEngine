using System;
using System.Collections.Generic;
using Flint.Core;
using Unity.Collections.LowLevel.Unsafe;
using Unity.Profiling;
using UnityEngine;

namespace Flint.Host
{
    /// <summary>
    /// Draws a queue that holds records (<see cref="SpriteRenderQueue.WantsInstances"/>): 24 bytes a sprite go to the
    /// GPU and the vertex shader makes the corners. A frame the queue wrote as vertices is handed to a
    /// <see cref="SpriteMeshRenderer"/>. Needs a device where <see cref="IsSupported"/> is true.
    /// </summary>
    public sealed class SpriteInstanceRenderer : ISpriteDrawer, IDisposable
    {
        /// <summary>Name of the shader that expands the records.</summary>
        public const string ShaderName = "Flint/SpriteCompact";

        private const float Depth = 1;
        private const float DrawDepthStep = 1e-4f;

        private static readonly ProfilerMarker UploadMarker = new ProfilerMarker("Flint.Render.Upload");
        private static readonly int RecordsId = Shader.PropertyToID("_Instances");
        private static readonly int SpritesId = Shader.PropertyToID("_Sprites");
        private static readonly int FirstId = Shader.PropertyToID("_First");

        private readonly Material[] materials;
        private readonly SpriteMeshRenderer vertices;
        private readonly int layer;
        private readonly MaterialPropertyBlock properties = new MaterialPropertyBlock();
        private GraphicsBuffer records, sprites;
        private bool disposed;

        /// <summary>
        /// Draws each atlas page with the texture of its material in <paramref name="pages"/>, which must use
        /// <see cref="SpriteMeshRenderer.ShaderName"/>.
        /// </summary>
        public SpriteInstanceRenderer(IReadOnlyList<Material> pages, int layer = 0)
        {
            if (!IsSupported) throw new NotSupportedException("This device cannot read buffers in a vertex shader.");
            // Checks the pages as well.
            vertices = new SpriteMeshRenderer(pages, layer);
            this.layer = layer;
            var shader = Shader.Find(ShaderName);
            if (shader == null) throw new InvalidOperationException($"The shader {ShaderName} is not in the player.");
            materials = new Material[pages.Count];
            for (var i = 0; i < materials.Length; i++) materials[i] = new Material(shader) { mainTexture = pages[i].mainTexture };
        }

        /// <summary>Whether this device can run the compact path. WebGL cannot.</summary>
        public static bool IsSupported => SystemInfo.supportsComputeShaders && SystemInfo.maxComputeBufferInputsVertex >= 2;

        /// <summary>Draw calls of the last frame.</summary>
        public int DrawCount { get; private set; }

        /// <inheritdoc />
        public void Draw(SpriteRenderQueue queue)
        {
            if (disposed) throw new ObjectDisposedException(nameof(SpriteInstanceRenderer));
            if (queue == null) throw new ArgumentNullException(nameof(queue));
            if (!queue.Instanced)
            {
                vertices.Draw(queue);
                DrawCount = vertices.DrawCount;
                return;
            }

            var batches = queue.BatchCount;
            for (var i = 0; i < batches; i++)
                if ((uint)queue.Batch(i).Page >= (uint)materials.Length)
                    throw new InvalidOperationException(
                        $"A sprite uses atlas page {queue.Batch(i).Page}, but only {materials.Length} material(s) were given.");
            DrawCount = batches;
            if (batches == 0) return;
            using (UploadMarker.Auto())
            {
                var count = queue.QuadCount;
                Reserve(ref records, count, UnsafeUtility.SizeOf<SpriteInstance2D>());
                records.SetData(queue.InstanceArray(), 0, 0, count);
                // A table is small and can change at any time.
                var table = queue.Table;
                Reserve(ref sprites, table.Count, UnsafeUtility.SizeOf<SpriteInfo>());
                sprites.SetData(table.AsArray(), 0, 0, table.Count);
            }

            var view = queue.View;
            var min = new Vector3(view.Min.x, view.Min.y, -Depth);
            var max = new Vector3(view.Max.x, view.Max.y, Depth);
            properties.SetBuffer(RecordsId, records);
            properties.SetBuffer(SpritesId, sprites);
            for (var i = 0; i < batches; i++)
            {
                var batch = queue.Batch(i);
                // Transparent geometry is drawn back to front: every later draw sits a little closer to the camera.
                var center = (min + max) * 0.5f;
                center.z -= i * DrawDepthStep;
                properties.SetInt(FirstId, batch.FirstQuad);
                var parameters = new RenderParams(materials[batch.Page])
                {
                    layer = layer, matProps = properties, worldBounds = new Bounds(center, max - min),
                };
                Graphics.RenderPrimitives(parameters, MeshTopology.Triangles, 6, batch.QuadCount);
            }
        }

        /// <inheritdoc />
        public void Dispose()
        {
            if (disposed) return;
            disposed = true;
            records?.Dispose();
            sprites?.Dispose();
            vertices.Dispose();
            foreach (var material in materials)
                if (Application.isPlaying) UnityEngine.Object.Destroy(material);
                else UnityEngine.Object.DestroyImmediate(material);
        }

        // Powers of two, so that a slowly growing scene reallocates rarely.
        private static void Reserve(ref GraphicsBuffer buffer, int count, int stride)
        {
            if (buffer != null && buffer.count >= count) return;
            buffer?.Dispose();
            buffer = new GraphicsBuffer(GraphicsBuffer.Target.Structured, Mathf.NextPowerOfTwo(Mathf.Max(count, 16)), stride);
        }
    }
}
