using System;
using System.Collections.Generic;
using Flint.Core;
using Unity.Collections;
using Unity.Profiling;
using UnityEngine;
using UnityEngine.Rendering;

namespace Flint.Host
{
    /// <summary>
    /// Draws a <see cref="SpriteRenderQueue"/> as one dynamic mesh per 16-bit index chunk with <c>Graphics.RenderMesh</c>.
    /// Meshes are reused across frames and only grow, so steady state uploads and draws without managed allocations.
    /// </summary>
    public sealed class SpriteMeshRenderer : ISpriteDrawer, IDisposable
    {
        /// <summary>Name of the shader that understands the <see cref="SpriteVertex"/> layout.</summary>
        public const string ShaderName = "Flint/Sprite";

        private const MeshUpdateFlags NoChecks = MeshUpdateFlags.DontValidateIndices | MeshUpdateFlags.DontResetBoneBounds |
                                                 MeshUpdateFlags.DontNotifyMeshUsers | MeshUpdateFlags.DontRecalculateBounds;
        private const float Depth = 1;

        private static readonly ProfilerMarker UploadMarker = new ProfilerMarker("Flint.Render.Upload");
        private static readonly ProfilerMarker SubmitMarker = new ProfilerMarker("Flint.Render.Submit");

        private static readonly VertexAttributeDescriptor[] Layout =
        {
            new VertexAttributeDescriptor(VertexAttribute.Position, VertexAttributeFormat.Float32, 3),
            new VertexAttributeDescriptor(VertexAttribute.Color, VertexAttributeFormat.UNorm8, 4),
            new VertexAttributeDescriptor(VertexAttribute.TexCoord0, VertexAttributeFormat.Float32, 2),
        };

        private readonly List<Mesh> meshes = new List<Mesh>();
        private readonly List<int> capacities = new List<int>();
        private NativeArray<ushort> indices;
        private RenderParams renderParams;
        private int chunkCount;
        private int growthCount;
        private bool disposed;

        /// <summary>Draws with <paramref name="material"/>, which must use <see cref="ShaderName"/> or a compatible shader.</summary>
        public SpriteMeshRenderer(Material material, int layer = 0)
        {
            if (material == null) throw new ArgumentNullException(nameof(material));
            renderParams = new RenderParams(material)
            {
                layer = layer,
                shadowCastingMode = ShadowCastingMode.Off,
                receiveShadows = false,
            };
            indices = new NativeArray<ushort>(QuadIndices.MaxQuadsPerChunk * 6, Allocator.Persistent, NativeArrayOptions.UninitializedMemory);
            QuadIndices.Fill(indices);
        }

        /// <summary>Chunks holding geometry after the last upload.</summary>
        public int ChunkCount => chunkCount;
        /// <summary>How many times a mesh was created or enlarged.</summary>
        public int GrowthCount => growthCount;
        /// <summary>Culling bounds of the last upload.</summary>
        public Bounds WorldBounds => renderParams.worldBounds;

        internal Mesh MeshAt(int chunk)
        {
            if ((uint)chunk >= (uint)chunkCount) throw new ArgumentOutOfRangeException(nameof(chunk));
            return meshes[chunk];
        }

        /// <inheritdoc />
        public void Draw(SpriteRenderQueue queue)
        {
            Upload(queue);
            Submit();
        }

        /// <summary>Copies the queue's vertices into the chunk meshes.</summary>
        public void Upload(SpriteRenderQueue queue)
        {
            ThrowIfDisposed();
            if (queue == null) throw new ArgumentNullException(nameof(queue));
            using (UploadMarker.Auto())
            {
                var view = queue.View;
                var min = new Vector3(view.Min.x, view.Min.y, -Depth);
                var max = new Vector3(view.Max.x, view.Max.y, Depth);
                var bounds = new Bounds((min + max) * 0.5f, max - min);
                renderParams.worldBounds = bounds;

                chunkCount = queue.ChunkCount;
                for (var chunk = 0; chunk < chunkCount; chunk++)
                {
                    var quads = queue.QuadsInChunk(chunk);
                    var mesh = Reserve(chunk, quads);
                    mesh.SetVertexBufferData(queue.ChunkVertices(chunk), 0, 0, quads * 4, 0, NoChecks);
                    mesh.SetSubMesh(0, new SubMeshDescriptor(0, quads * 6)
                    {
                        firstVertex = 0,
                        vertexCount = quads * 4,
                        bounds = bounds,
                    }, NoChecks);
                    mesh.bounds = bounds;
                }
            }
        }

        /// <summary>Issues one draw per chunk of the last upload.</summary>
        public void Submit()
        {
            ThrowIfDisposed();
            using (SubmitMarker.Auto())
            {
                for (var chunk = 0; chunk < chunkCount; chunk++)
                    Graphics.RenderMesh(renderParams, meshes[chunk], 0, Matrix4x4.identity);
            }
        }

        /// <inheritdoc />
        public void Dispose()
        {
            if (disposed) return;
            disposed = true;
            for (var i = 0; i < meshes.Count; i++) DestroyObject(meshes[i]);
            meshes.Clear();
            capacities.Clear();
            chunkCount = 0;
            indices.Dispose();
        }

        // Capacities are powers of two up to the chunk limit, so a slowly growing scene reallocates rarely.
        private Mesh Reserve(int chunk, int quads)
        {
            if (chunk == meshes.Count)
            {
                var created = new Mesh { name = $"Flint Sprites {chunk}" };
                created.MarkDynamic();
                meshes.Add(created);
                capacities.Add(0);
            }

            var mesh = meshes[chunk];
            if (quads <= capacities[chunk]) return mesh;

            var capacity = Math.Min(Mathf.NextPowerOfTwo(quads), QuadIndices.MaxQuadsPerChunk);
            mesh.SetVertexBufferParams(capacity * 4, Layout);
            mesh.SetIndexBufferParams(capacity * 6, IndexFormat.UInt16);
            mesh.SetIndexBufferData(indices, 0, 0, capacity * 6, NoChecks);
            mesh.subMeshCount = 1;
            capacities[chunk] = capacity;
            growthCount++;
            return mesh;
        }

        private void ThrowIfDisposed()
        {
            if (disposed) throw new ObjectDisposedException(nameof(SpriteMeshRenderer));
        }

        private static void DestroyObject(UnityEngine.Object target)
        {
            if (Application.isPlaying) UnityEngine.Object.Destroy(target);
            else UnityEngine.Object.DestroyImmediate(target);
        }
    }
}
