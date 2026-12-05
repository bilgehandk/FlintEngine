using System;
using Flint.Core;
using Unity.Burst;
using Unity.Collections;
using Unity.Jobs;
using Unity.Mathematics;
using UnityEngine;
using UnityEngine.Rendering;

namespace Flint.Benchmarks
{
    /// <summary>
    /// The quads a Unity expert would write by hand for this scene: one Burst job over the positions, the layer order
    /// settled once, no culling or sorting per frame, scenery written once and only the sprites that move or animate
    /// written again. It uses nothing of Flint's renderer.
    /// </summary>
    public sealed class ExpertQuads : IDisposable
    {
        /// <summary>The vertex of the quads.</summary>
        public struct Vertex
        {
            /// <summary>World position.</summary>
            public float3 Position;
            /// <summary>Packed RGBA bytes.</summary>
            public uint Color;
            /// <summary>Texture coordinate.</summary>
            public float2 Uv;
        }

        private readonly BenchWorld world;
        private NativeArray<int> places;
        private NativeArray<uint> colors;
        private NativeArray<float4> frames;
        private NativeArray<Vertex> vertices;

        /// <summary>Fixes where every sprite of the world is drawn: by layer, then in the order they were made.</summary>
        public unsafe ExpertQuads(BenchWorld world)
        {
            this.world = world;
            places = new NativeArray<int>(world.Count, Allocator.Persistent);
            colors = new NativeArray<uint>(world.Count, Allocator.Persistent);
            vertices = new NativeArray<Vertex>(world.Count * 4, Allocator.Persistent);
            var table = world.Table.AsArray();
            frames = new NativeArray<float4>(table.Length, Allocator.Persistent);
            for (var i = 0; i < table.Length; i++) frames[i] = table[i].Uv;
            var sprites = world.Sprites.View();
            var next = new int[BenchWorld.Layers + 1];
            for (var i = 0; i < world.Count; i++) next[sprites.Data[i].Layer + 1]++;
            for (var i = 1; i < next.Length; i++) next[i] += next[i - 1];
            for (var i = 0; i < world.Count; i++)
            {
                places[i] = next[sprites.Data[i].Layer]++;
                colors[i] = sprites.Data[i].Color;
            }

            Job().Schedule(world.Count, 1024).Complete();
        }

        /// <summary>Writes the quads of the sprites that move or animate as they are now; returns all quads.</summary>
        public NativeArray<Vertex> Write()
        {
            // The movers and, right after them, the animated: what comes later never changes.
            Job().Schedule(world.Movers + world.Animations.Count, 1024).Complete();
            return vertices;
        }

        private QuadJob Job() => new QuadJob
        {
            Positions = world.Positions.View(), Sprites = world.Sprites.View(), Places = places, Colors = colors, Frames = frames, Vertices = vertices,
        };

        /// <inheritdoc />
        public void Dispose()
        {
            places.Dispose();
            colors.Dispose();
            frames.Dispose();
            vertices.Dispose();
        }

        [BurstCompile(CompileSynchronously = true)]
        private unsafe struct QuadJob : IJobParallelFor
        {
            [ReadOnly] public ComponentView<Position2D> Positions;
            [ReadOnly] public ComponentView<Sprite2D> Sprites;
            [ReadOnly] public NativeArray<int> Places;
            [ReadOnly] public NativeArray<uint> Colors;
            [ReadOnly] public NativeArray<float4> Frames;
            [NativeDisableParallelForRestriction] public NativeArray<Vertex> Vertices;

            public void Execute(int i)
            {
                var min = Positions.Data[i].Value - 0.5f;
                var max = min + 1;
                var color = Colors[i];
                var uv = Frames[Sprites.Data[i].Sprite.Value - 1];
                var at = Places[i] * 4;
                Vertices[at] = new Vertex { Position = new float3(min, 0), Color = color, Uv = uv.xy };
                Vertices[at + 1] = new Vertex { Position = new float3(min.x, max.y, 0), Color = color, Uv = uv.xw };
                Vertices[at + 2] = new Vertex { Position = new float3(max, 0), Color = color, Uv = uv.zw };
                Vertices[at + 3] = new Vertex { Position = new float3(max.x, min.y, 0), Color = color, Uv = uv.zy };
            }
        }
    }

    /// <summary>Path C2: <see cref="ExpertQuads"/> in one dynamic mesh with 32 bit indices and one draw.</summary>
    public sealed class ExpertMeshPath : IRenderPath
    {
        private const MeshUpdateFlags Trust = MeshUpdateFlags.DontRecalculateBounds | MeshUpdateFlags.DontValidateIndices
            | MeshUpdateFlags.DontNotifyMeshUsers | MeshUpdateFlags.DontResetBoneBounds;

        private readonly ExpertQuads quads;
        private readonly Mesh mesh;
        private readonly RenderParams parameters;
        private readonly System.Diagnostics.Stopwatch watch = new System.Diagnostics.Stopwatch();

        /// <summary>Draws <paramref name="world"/> with <paramref name="material"/>, the same shader Flint uses.</summary>
        public ExpertMeshPath(BenchWorld world, Material material)
        {
            quads = new ExpertQuads(world);
            mesh = new Mesh { name = "Expert quads" };
            mesh.MarkDynamic();
            mesh.SetVertexBufferParams(world.Count * 4,
                new VertexAttributeDescriptor(VertexAttribute.Position, VertexAttributeFormat.Float32, 3),
                new VertexAttributeDescriptor(VertexAttribute.Color, VertexAttributeFormat.UNorm8, 4),
                new VertexAttributeDescriptor(VertexAttribute.TexCoord0, VertexAttributeFormat.Float32, 2));
            var indices = new NativeArray<int>(world.Count * 6, Allocator.Temp);
            for (var i = 0; i < world.Count; i++)
            {
                var first = i * 4;
                var at = i * 6;
                indices[at] = first;
                indices[at + 1] = first + 1;
                indices[at + 2] = first + 2;
                indices[at + 3] = first;
                indices[at + 4] = first + 2;
                indices[at + 5] = first + 3;
            }

            mesh.SetIndexBufferParams(indices.Length, IndexFormat.UInt32);
            mesh.SetIndexBufferData(indices, 0, 0, indices.Length, Trust);
            indices.Dispose();
            mesh.subMeshCount = 1;
            var size = world.View.Max - world.View.Min;
            var center = (world.View.Max + world.View.Min) / 2;
            var bounds = new Bounds(new Vector3(center.x, center.y, 0), new Vector3(size.x + 2, size.y + 2, 2));
            mesh.SetSubMesh(0, new SubMeshDescriptor(0, world.Count * 6) { vertexCount = world.Count * 4, bounds = bounds }, Trust);
            mesh.bounds = bounds;
            parameters = new RenderParams(material) { worldBounds = mesh.bounds };
        }

        /// <inheritdoc />
        public string Name => "c2";

        /// <inheritdoc />
        public double PrepareMs { get; private set; }

        /// <inheritdoc />
        public void Render()
        {
            watch.Restart();
            var vertices = quads.Write();
            PrepareMs = watch.Elapsed.TotalMilliseconds;
            mesh.SetVertexBufferData(vertices, 0, 0, vertices.Length, 0, Trust);
            Graphics.RenderMesh(parameters, mesh, 0, Matrix4x4.identity);
        }

        /// <inheritdoc />
        public void Dispose()
        {
            quads.Dispose();
            if (Application.isPlaying) UnityEngine.Object.Destroy(mesh);
            else UnityEngine.Object.DestroyImmediate(mesh);
        }
    }
}
