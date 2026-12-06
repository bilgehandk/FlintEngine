using System;
using System.Collections.Generic;
using Flint.Core;
using Unity.Burst;
using Unity.Collections;
using Unity.Collections.LowLevel.Unsafe;
using Unity.Jobs;
using Unity.Mathematics;
using Unity.Profiling;
using UnityEngine;
using UnityEngine.Experimental.Rendering;
using UnityEngine.Rendering;

namespace Flint.Host
{
    /// <summary>
    /// Draws a queue that holds records (<see cref="SpriteRenderQueue.WantsInstances"/>): 24 bytes a sprite go to the
    /// GPU and the vertex shader makes the corners. A frame the queue wrote as vertices is handed to a
    /// <see cref="SpriteMeshRenderer"/>. Needs a device where <see cref="IsSupported"/> is true. On Metal the records
    /// are written straight into the GPU's memory on the job threads; call <see cref="Draw"/> once a frame.
    /// </summary>
    public sealed class SpriteInstanceRenderer : ISpriteDrawer, IDisposable
    {
        /// <summary>Name of the shader that expands the records.</summary>
        public const string ShaderName = "Flint/SpriteCompact";

        /// <summary>Name of the shader that reads the records from textures, for devices without buffers in vertex shaders.</summary>
        public const string TextureShaderName = "Flint/SpriteCompactTexture";

        // A record is two texels of four floats; a row of the texture holds 1,024 records.
        private const int RecordsPerRow = 1024;
        private const int SpriteFloats = 9;

        private const float Depth = 1;
        private const float DrawDepthStep = 1e-4f;
        // One more than the frames Unity lets the GPU lag behind, and one to spare.
        private const int InFlight = 4;
        private const int CopyBlock = 65536;

        private static readonly ProfilerMarker UploadMarker = new ProfilerMarker("Flint.Render.Upload");
        private static readonly int RecordsId = Shader.PropertyToID("_Instances");
        private static readonly int SpritesId = Shader.PropertyToID("_Sprites");
        private static readonly int FirstId = Shader.PropertyToID("_First");
        private static readonly int RecordTextureId = Shader.PropertyToID("_InstanceTexture");
        private static readonly int SpriteTextureId = Shader.PropertyToID("_SpriteTexture");

        private readonly Material[] materials, pages;
        private readonly SpriteMeshRenderer vertices;
        private readonly int layer;
        private readonly MaterialPropertyBlock properties = new MaterialPropertyBlock();
        // The records of the last frames. Written straight into the GPU's memory, a frame must not land in a buffer the
        // GPU still reads, so they take turns.
        private readonly GraphicsBuffer[] ring;
        private readonly bool direct, asTexture;
        private Texture2D recordTexture, spriteTexture;
        // Two triangles of four corners, so the vertex shader runs four times a sprite and not six.
        private readonly GraphicsBuffer corners;
        private GraphicsBuffer sprites;
        private int turn;
        private bool disposed;

        /// <summary>
        /// Draws each atlas page with the texture of its material in <paramref name="pages"/>, which must use
        /// <see cref="SpriteMeshRenderer.ShaderName"/>.
        /// </summary>
        public SpriteInstanceRenderer(IReadOnlyList<Material> pages, int layer = 0)
            : this(pages, layer, WritesDirectly(SystemInfo.graphicsDeviceType, Application.platform), !BuffersSupported) { }

        // Verified on macOS only: frames captured at full speed match the mesh path. Elsewhere Unity copies.
        internal static bool WritesDirectly(GraphicsDeviceType api, RuntimePlatform platform) =>
            api == GraphicsDeviceType.Metal && (platform == RuntimePlatform.OSXPlayer || platform == RuntimePlatform.OSXEditor);

        internal SpriteInstanceRenderer(IReadOnlyList<Material> pages, int layer, bool direct, bool asTexture = false)
        {
            if (asTexture ? !TexturesSupported : !BuffersSupported)
                throw new NotSupportedException(asTexture
                    ? "This device cannot read float textures in a vertex shader."
                    : "This device cannot read buffers in a vertex shader.");
            this.asTexture = asTexture;
            this.direct = direct && !asTexture;
            ring = new GraphicsBuffer[this.direct ? InFlight : 1];
            // Checks the pages as well.
            vertices = new SpriteMeshRenderer(pages, layer);
            this.layer = layer;
            var shader = Shader.Find(asTexture ? TextureShaderName : ShaderName);
            this.pages = new Material[pages.Count];
            materials = new Material[pages.Count];
            for (var i = 0; i < materials.Length; i++)
            {
                this.pages[i] = pages[i];
                materials[i] = new Material(shader) { name = $"Flint Sprite Records {i}" };
                Follow(i);
            }

            corners = new GraphicsBuffer(GraphicsBuffer.Target.Index, 6, sizeof(ushort));
            corners.SetData(new ushort[] { 0, 1, 2, 2, 3, 0 });
        }

        /// <summary>
        /// Whether this device can run the compact path: with buffers where vertex shaders can read them, with textures
        /// (WebGL 2) where they cannot.
        /// </summary>
        public static bool IsSupported => BuffersSupported || TexturesSupported;

        internal static bool BuffersSupported
        {
            get
            {
                if (!SystemInfo.supportsComputeShaders || SystemInfo.maxComputeBufferInputsVertex < 2) return false;
                var shader = Shader.Find(ShaderName);
                return shader != null && shader.isSupported;
            }
        }

        internal static bool TexturesSupported
        {
            get
            {
                if (SystemInfo.maxTextureSize < RecordsPerRow * 2) return false;
                if (!SystemInfo.IsFormatSupported(GraphicsFormat.R32G32B32A32_SFloat, GraphicsFormatUsage.Sample)
                    || !SystemInfo.IsFormatSupported(GraphicsFormat.R32_SFloat, GraphicsFormatUsage.Sample)) return false;
                var shader = Shader.Find(TextureShaderName);
                return shader != null && shader.isSupported;
            }
        }

        /// <summary>Draw calls of the last frame.</summary>
        public int DrawCount { get; private set; }

        internal Material MaterialOf(int page) => materials[page];

        // A game may change the picture or the place in the queue of a page while it runs.
        private void Follow(int page)
        {
            var from = pages[page];
            var to = materials[page];
            var texture = from.mainTexture;
            if (to.mainTexture != texture) to.mainTexture = texture;
            if (to.renderQueue != from.renderQueue) to.renderQueue = from.renderQueue;
        }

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
                Upload(queue, count);
                // A table is small and can change at any time.
                var table = queue.Table;
                if (asTexture) UploadTable(table);
                else
                {
                    Reserve(ref sprites, table.Count, UnsafeUtility.SizeOf<SpriteInfo>());
                    sprites.SetData(table.AsArray(), 0, 0, table.Count);
                }
            }

            var view = queue.View;
            var min = new Vector3(view.Min.x, view.Min.y, -Depth);
            var max = new Vector3(view.Max.x, view.Max.y, Depth);
            if (asTexture)
            {
                properties.SetTexture(RecordTextureId, recordTexture);
                properties.SetTexture(SpriteTextureId, spriteTexture);
            }
            else
            {
                properties.SetBuffer(RecordsId, Records);
                properties.SetBuffer(SpritesId, sprites);
            }
            for (var i = 0; i < batches; i++)
            {
                var batch = queue.Batch(i);
                // Transparent geometry is drawn back to front: every later draw sits a little closer to the camera.
                var center = (min + max) * 0.5f;
                center.z -= i * DrawDepthStep;
                properties.SetInt(FirstId, batch.FirstQuad);
                Follow(batch.Page);
                var parameters = new RenderParams(materials[batch.Page])
                {
                    layer = layer, matProps = properties, worldBounds = new Bounds(center, max - min),
                };
                Graphics.RenderPrimitivesIndexed(parameters, MeshTopology.Triangles, corners, 6, 0, batch.QuadCount);
            }
        }

        // The buffer of the last draw.
        internal GraphicsBuffer Records => ring[turn];

        private void Upload(SpriteRenderQueue queue, int count)
        {
            var stride = UnsafeUtility.SizeOf<SpriteInstance2D>();
            if (asTexture)
            {
                UploadTexture(queue, count);
                return;
            }

            if (!direct)
            {
                Reserve(ref ring[0], count, stride);
                ring[0].SetData(queue.InstanceArray(), 0, 0, count);
                return;
            }

            turn = (turn + 1) % InFlight;
            Reserve(ref ring[turn], count, stride, GraphicsBuffer.UsageFlags.LockBufferForWrite);
            var mapped = ring[turn].LockBufferForWrite<SpriteInstance2D>(0, count);
            new CopyJob { From = queue.InstanceArray(), To = mapped }.Schedule((count + CopyBlock - 1) / CopyBlock, 1).Complete();
            ring[turn].UnlockBufferAfterWrite<SpriteInstance2D>(count);
        }

        // Row after row, two texels a record. Every number is exact in a float, so no device can bend one.
        private unsafe void UploadTexture(SpriteRenderQueue queue, int count)
        {
            var rows = Mathf.Max(1, (count + RecordsPerRow - 1) / RecordsPerRow);
            if (recordTexture == null || recordTexture.height < rows)
            {
                if (recordTexture != null) DestroyTexture(recordTexture);
                recordTexture = new Texture2D(RecordsPerRow * 2, Mathf.NextPowerOfTwo(rows), GraphicsFormat.R32G32B32A32_SFloat,
                    TextureCreationFlags.None) { name = "Flint Sprite Records", filterMode = FilterMode.Point };
            }

            var raw = recordTexture.GetRawTextureData<float4>();
            new TexelJob { From = queue.Instances, To = (float4*)raw.GetUnsafePtr(), Count = count }.Schedule((count + CopyBlock - 1) / CopyBlock, 1).Complete();
            recordTexture.Apply(false);
        }

        // Nine floats a sprite, one sprite a row.
        private void UploadTable(SpriteTable table)
        {
            var rows = Mathf.Max(1, table.Count);
            if (spriteTexture == null || spriteTexture.height < rows)
            {
                if (spriteTexture != null) DestroyTexture(spriteTexture);
                spriteTexture = new Texture2D(SpriteFloats, Mathf.NextPowerOfTwo(Mathf.Max(rows, 16)), GraphicsFormat.R32_SFloat,
                    TextureCreationFlags.None) { name = "Flint Sprite Table", filterMode = FilterMode.Point };
            }

            var raw = spriteTexture.GetRawTextureData<SpriteInfo>();
            NativeArray<SpriteInfo>.Copy(table.AsArray(), 0, raw, 0, table.Count);
            spriteTexture.Apply(false);
        }

        private static void DestroyTexture(Texture2D texture)
        {
            if (Application.isPlaying) UnityEngine.Object.Destroy(texture);
            else UnityEngine.Object.DestroyImmediate(texture);
        }

        /// <inheritdoc />
        public void Dispose()
        {
            if (disposed) return;
            disposed = true;
            if (recordTexture != null) DestroyTexture(recordTexture);
            if (spriteTexture != null) DestroyTexture(spriteTexture);
            corners.Dispose();
            foreach (var buffer in ring) buffer?.Dispose();
            sprites?.Dispose();
            vertices.Dispose();
            foreach (var material in materials)
                if (Application.isPlaying) UnityEngine.Object.Destroy(material);
                else UnityEngine.Object.DestroyImmediate(material);
        }

        // Copying a million records is milliseconds for one thread.
        [BurstCompile(CompileSynchronously = true)]
        private struct CopyJob : IJobParallelFor
        {
            [ReadOnly] public NativeArray<SpriteInstance2D> From;
            [NativeDisableParallelForRestriction] public NativeArray<SpriteInstance2D> To;

            public void Execute(int block)
            {
                var from = block * CopyBlock;
                NativeArray<SpriteInstance2D>.Copy(From, from, To, from, Math.Min(CopyBlock, To.Length - from));
            }
        }

        // The records as floats that hold every part exactly: the halves of the scale and of the colour are integers
        // below 65,536, the sprite is below 16,777,216.
        [BurstCompile(CompileSynchronously = true)]
        private unsafe struct TexelJob : IJobParallelFor
        {
            [NativeDisableUnsafePtrRestriction] public SpriteInstance2D* From;
            [NativeDisableUnsafePtrRestriction] public float4* To;
            public int Count;

            // Pointers and no bounds checks: where Burst is missing (WebGL) this is plain code, and every step shows.
            public void Execute(int block)
            {
                var start = block * CopyBlock;
                var end = Math.Min(start + CopyBlock, Count);
                var from = From + start;
                var to = To + 2 * start;
                for (var i = start; i < end; i++, from++, to += 2)
                {
                    to[0] = new float4(from->Position, from->Rotation, from->Sprite);
                    to[1] = new float4(from->Scale.x.value, from->Scale.y.value, from->Color & 0xFFFF, from->Color >> 16);
                }
            }
        }

        // Powers of two, so that a slowly growing scene reallocates rarely.
        private static void Reserve(ref GraphicsBuffer buffer, int count, int stride,
            GraphicsBuffer.UsageFlags usage = GraphicsBuffer.UsageFlags.None)
        {
            if (buffer != null && buffer.count >= count) return;
            buffer?.Dispose();
            buffer = new GraphicsBuffer(GraphicsBuffer.Target.Structured, usage, Mathf.NextPowerOfTwo(Mathf.Max(count, 16)), stride);
        }
    }
}
