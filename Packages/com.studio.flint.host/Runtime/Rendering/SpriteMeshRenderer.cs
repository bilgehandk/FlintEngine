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
        private const float DrawDepthStep = 1e-4f;

        private struct DrawCall
        {
            public int Chunk;
            public int SubMesh;
            public int Page;
        }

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
        private readonly Material[] materials;
        private DrawCall[] draws = new DrawCall[8];
        private int drawCount;
        private NativeArray<ushort> indices;
        private RenderParams renderParams;
        private int chunkCount;
        private int growthCount;
        private bool disposed;

        /// <summary>Draws with <paramref name="material"/>, which must use <see cref="ShaderName"/> or a compatible shader.</summary>
        public SpriteMeshRenderer(Material material, int layer = 0) : this(new[] { material }, layer) { }

        /// <summary>
        /// Draws each atlas page with its own material: <paramref name="pages"/>[<see cref="SpriteInfo.Page"/>].
        /// </summary>
        public SpriteMeshRenderer(IReadOnlyList<Material> pages, int layer = 0)
        {
            if (pages == null) throw new ArgumentNullException(nameof(pages));
            if (pages.Count == 0) throw new ArgumentException("At least one material is needed.", nameof(pages));
            materials = new Material[pages.Count];
            for (var i = 0; i < materials.Length; i++)
            {
                materials[i] = pages[i];
                if (materials[i] == null) throw new ArgumentNullException(nameof(pages), $"The material of page {i} is missing.");
            }

            renderParams = new RenderParams(materials[0])
            {
                layer = layer,
                shadowCastingMode = ShadowCastingMode.Off,
                receiveShadows = false,
            };
            indices = new NativeArray<ushort>(QuadIndices.MaxQuadsPerChunk * 6, Allocator.Persistent, NativeArrayOptions.UninitializedMemory);
            QuadIndices.Fill(indices);
        }

        /// <summary>Draw calls issued per submit after the last upload: one per batch of the queue.</summary>
        public int DrawCount => drawCount;

        internal Material MaterialOf(int draw) => materials[Draws(draw).Page];

        // Transparent geometry is drawn back to front: every later draw sits a little closer to the camera.
        internal Bounds BoundsOf(int draw)
        {
            Draws(draw);
            var bounds = renderParams.worldBounds;
            var center = bounds.center;
            center.z -= draw * DrawDepthStep;
            bounds.center = center;
            return bounds;
        }

        private DrawCall Draws(int draw) =>
            (uint)draw < (uint)drawCount ? draws[draw] : throw new ArgumentOutOfRangeException(nameof(draw));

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

                var batches = queue.BatchCount;
                // Checked before anything changes, so a failed upload leaves the previous frame intact.
                for (var i = 0; i < batches; i++)
                    if ((uint)queue.Batch(i).Page >= (uint)materials.Length)
                        throw new InvalidOperationException(
                            $"A sprite uses atlas page {queue.Batch(i).Page}, but only {materials.Length} material(s) were given.");
                if (batches > draws.Length) draws = new DrawCall[Mathf.NextPowerOfTwo(batches)];

                chunkCount = queue.ChunkCount;
                drawCount = batches;
                var batch = 0;
                for (var chunk = 0; chunk < chunkCount; chunk++)
                {
                    var quads = queue.QuadsInChunk(chunk);
                    var mesh = Reserve(chunk, quads);
                    mesh.SetVertexBufferData(queue.ChunkVertices(chunk), 0, 0, quads * 4, 0, NoChecks);

                    var end = batch;
                    while (end < batches && queue.Batch(end).Chunk == chunk) end++;
                    if (mesh.subMeshCount != end - batch) SetSubMeshCount(mesh, chunk, end - batch);
                    for (var subMesh = 0; batch < end; batch++, subMesh++)
                    {
                        var run = queue.Batch(batch);
                        mesh.SetSubMesh(subMesh, new SubMeshDescriptor(run.FirstQuad * 6, run.QuadCount * 6)
                        {
                            firstVertex = run.FirstQuad * 4,
                            vertexCount = run.QuadCount * 4,
                            bounds = bounds,
                        }, NoChecks);
                        draws[batch] = new DrawCall { Chunk = chunk, SubMesh = subMesh, Page = run.Page };
                    }

                    mesh.bounds = bounds;
                }
            }
        }

        /// <summary>Issues <see cref="DrawCount"/> draws for the last upload.</summary>
        public void Submit()
        {
            ThrowIfDisposed();
            using (SubmitMarker.Auto())
            {
                for (var i = 0; i < drawCount; i++)
                {
                    var call = draws[i];
                    var parameters = renderParams;
                    parameters.material = materials[call.Page];
                    parameters.worldBounds = BoundsOf(i);
                    Graphics.RenderMesh(parameters, meshes[call.Chunk], call.SubMesh, Matrix4x4.identity);
                }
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
            drawCount = 0;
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
            // The room beyond what a frame writes must not hold whatever was in memory: Unity reads it when the number of
            // sub meshes changes and complains about bounds made of such numbers.
            using (var empty = new NativeArray<SpriteVertex>(capacity * 4, Allocator.Temp))
                mesh.SetVertexBufferData(empty, 0, 0, capacity * 4, 0, NoChecks);
            mesh.SetIndexBufferParams(capacity * 6, IndexFormat.UInt16);
            mesh.SetIndexBufferData(indices, 0, 0, capacity * 6, NoChecks);
            mesh.subMeshCount = 1;
            capacities[chunk] = capacity;
            growthCount++;
            return mesh;
        }

        // Changing the number of sub meshes may truncate the index buffer, so the shared pattern is written again.
        private void SetSubMeshCount(Mesh mesh, int chunk, int count)
        {
            mesh.subMeshCount = count;
            var capacity = capacities[chunk];
            mesh.SetIndexBufferParams(capacity * 6, IndexFormat.UInt16);
            mesh.SetIndexBufferData(indices, 0, 0, capacity * 6, NoChecks);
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
