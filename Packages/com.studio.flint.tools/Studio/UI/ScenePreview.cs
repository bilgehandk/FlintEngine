using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Flint.Core;
using Flint.Host;
using Flint.Tools;
using Unity.Mathematics;
using UnityEngine;
using UnityEngine.Rendering;

namespace Flint.Studio
{
    /// <summary>
    /// Draws a scene document into a texture with the engine's own render queue and sprite shader, from atlases compiled
    /// out of the source folder, so that the editor shows what the game will.
    /// </summary>
    public sealed unsafe class ScenePreview : IDisposable
    {
        private static readonly Color Background = new Color32(22, 24, 31, 255);

        private readonly SpriteLibrary library = new SpriteLibrary();
        private readonly List<string> names = new List<string>();
        private readonly List<Material> pages = new List<Material>();
        private readonly List<Texture2D> textures = new List<Texture2D>();
        private readonly Dictionary<string, (Texture texture, Rect uv)> pictures = new Dictionary<string, (Texture, Rect)>();
        private PreviewScene scene = new PreviewScene(64);
        private readonly SpriteStream stream = new SpriteStream(256);
        private readonly SpriteRenderQueue queue = new SpriteRenderQueue(256);
        private readonly Mesh mesh = new Mesh { hideFlags = HideFlags.HideAndDontSave, indexFormat = IndexFormat.UInt32 };
        private readonly UnityEngine.Rendering.CommandBuffer commands = new UnityEngine.Rendering.CommandBuffer { name = "Flint Studio" };
        private RenderTexture target;
        private readonly string sources;
        private SpacePreview space;
        private readonly List<string> atlasNames = new List<string>();
        private readonly Dictionary<string, (Texture2D texture, AtlasReport report, string phoneFormat)> atlases =
            new Dictionary<string, (Texture2D, AtlasReport, string)>();

        /// <summary>Compiles the atlases of <paramref name="sourceFolder"/> into <paramref name="cacheFolder"/> and loads them.</summary>
        public ScenePreview(string sourceFolder, string cacheFolder = "Library/FlintStudio")
        {
            sources = sourceFolder;
            try
            {
                ContentCompiler.CompileAtlases(sourceFolder, cacheFolder, cacheFolder);
                var shader = Shader.Find(SpriteMeshRenderer.ShaderName)
                             ?? throw new InvalidOperationException($"Shader {SpriteMeshRenderer.ShaderName} is missing.");
                foreach (var folder in Directory.GetDirectories(sourceFolder, "*.atlas").OrderBy(f => f, StringComparer.Ordinal))
                {
                    var name = Path.GetFileNameWithoutExtension(folder);
                    var atlas = SpriteAtlas.Load(File.ReadAllBytes(Path.Combine(cacheFolder, name + ".atlas.bytes")));
                    var texture = new Texture2D(2, 2, TextureFormat.RGBA32, false)
                        { filterMode = FilterMode.Point, wrapMode = TextureWrapMode.Clamp, hideFlags = HideFlags.HideAndDontSave };
                    textures.Add(texture);
                    texture.LoadImage(File.ReadAllBytes(Path.Combine(cacheFolder, name + ".png")));
                    pages.Add(new Material(shader) { mainTexture = texture, hideFlags = HideFlags.HideAndDontSave });
                    library.AddAtlas(atlas);
                    atlasNames.Add(name);
                    atlases[name] = (texture, AtlasReport.From(atlas), AtlasSettings.Load(folder).MobileCompression);
                    foreach (var sprite in atlas.Sprites)
                    {
                        names.Add(sprite.Name);
                        var uv = sprite.Info.Uv;
                        pictures[sprite.Name] = (texture, new Rect(uv.x, uv.y, uv.z - uv.x, uv.w - uv.y));
                    }
                }

                names.Sort(StringComparer.Ordinal);
            }
            catch
            {
                Dispose();
                throw;
            }
        }

        // The 3D side, made when first asked for: most scenes have no use for the models.
        internal SpacePreview Space => space ?? (space = new SpacePreview(sources));

        /// <summary>Names of every sprite the project's atlases hold.</summary>
        public IReadOnlyList<string> SpriteNames => names;
        /// <summary>Sprites drawn by the latest render.</summary>
        public int QuadCount { get; private set; }
        /// <summary>Draw calls of the latest render.</summary>
        public int DrawCalls { get; private set; }

        /// <summary>Names of the atlas pages, in drawing order.</summary>
        public IReadOnlyList<string> AtlasNames => atlasNames;

        /// <summary>The texture and report of an atlas page, or null.</summary>
        public (Texture2D texture, AtlasReport report)? Atlas(string name) =>
            name != null && atlases.TryGetValue(name, out var found) ? (found.texture, found.report) : ((Texture2D, AtlasReport)?)null;

        /// <summary>Size and pivot of a sprite, or null when there is none of that name.</summary>
        public SpriteInfo? Info(string name) =>
            library.TryFind(name, out var id) ? library.Table.Info(id) : (SpriteInfo?)null;

        /// <summary>The atlas texture and rectangle of a sprite, or null.</summary>
        public (Texture texture, Rect uv)? Picture(string name) =>
            pictures.TryGetValue(name, out var found) ? found : ((Texture, Rect)?)null;

        /// <summary>The loaded sprites, for tools that draw with the engine's own types.</summary>
        internal SpriteLibrary Library => library;

        /// <summary>Draws what the viewport sees into a texture of the given pixel size, reused between calls.</summary>
        public RenderTexture Render(SceneDocument document, SceneViewport viewport, int width, int height, TilemapDocument tiles = null,
            ScenePose pose = null, Func<int, bool> hidden = null)
        {
            var view = viewport.View;
            Prepare(document, view, tiles, pose, hidden);
            QuadCount = queue.QuadCount;
            DrawCalls = queue.BatchCount;
            return Draw(view, width, height);
        }

        /// <summary>Draws a stream of sprites, such as particles, as the game would.</summary>
        public RenderTexture Render(SpriteStream sprites, in Rect2D view, int width, int height)
        {
            if (sprites == null) throw new ArgumentNullException(nameof(sprites));
            scene.Clear(0);
            scene.Prepare(queue, library.Table, view, sprites);
            return Draw(view, width, height);
        }

        private RenderTexture Draw(in Rect2D view, int width, int height)
        {
            width = Mathf.Clamp(width, 1, 8192);
            height = Mathf.Clamp(height, 1, 8192);
            if (target == null || target.width != width || target.height != height)
            {
                Release(target);
                target = new RenderTexture(width, height, 0, RenderTextureFormat.ARGB32) { hideFlags = HideFlags.HideAndDontSave };
                target.Create();
            }

            Upload();

            commands.Clear();
            commands.SetRenderTarget(target);
            commands.ClearRenderTarget(true, true, Background);
            var projection = Matrix4x4.Ortho(view.Min.x, view.Max.x, view.Min.y, view.Max.y, -1, 1);
            commands.SetViewProjectionMatrices(Matrix4x4.identity, projection);
            for (var i = 0; i < queue.BatchCount; i++)
                commands.DrawMesh(mesh, Matrix4x4.identity, pages[queue.Batch(i).Page], i, 0);
            Graphics.ExecuteCommandBuffer(commands);
            return target;
        }

        /// <summary>
        /// What <paramref name="view"/> of the scene would cost, without drawing it. Texture memory is that of every page
        /// of the source folder, in its phone format when <paramref name="phone"/> is set.
        /// </summary>
        public SceneLoad Measure(SceneDocument document, in Rect2D view, TilemapDocument tiles, bool phone)
        {
            Prepare(document, view, tiles);
            var quads = new Rect2D[queue.QuadCount];
            for (var i = 0; i < quads.Length; i++)
            {
                var min = new float2(float.MaxValue);
                var max = new float2(float.MinValue);
                for (var corner = 0; corner < 4; corner++)
                {
                    var at = queue.Vertices[i * 4 + corner].Position.xy;
                    min = math.min(min, at);
                    max = math.max(max, at);
                }

                quads[i] = new Rect2D(min, max);
            }

            var load = new SceneLoad
            {
                Sprites = quads.Length, DrawCalls = queue.BatchCount, Overdraw = PerfReport.Overdraw(quads, view),
                Colliders = document.Entities.Count(e => e.Component("flint.collider") != null),
            };
            foreach (var name in atlasNames)
                load.TextureBytes += AtlasReport.Bytes(atlases[name].report.Size, phone ? atlases[name].phoneFormat : "none");
            return load;
        }

        // The document's entities become components, so that order, slices and masks are exactly the game's.
        private void Prepare(SceneDocument document, in Rect2D view, TilemapDocument tiles, ScenePose pose = null,
            Func<int, bool> hidden = null)
        {
            stream.Clear();
            var count = document.Entities.Count;
            if (count > scene.Capacity)
            {
                scene.Dispose();
                scene = new PreviewScene(math.max(count, scene.Capacity * 2));
            }

            scene.Clear(count);
            foreach (var entity in document.Entities) scene.Name(entity.Name);
            for (var i = 0; i < count; i++)
            {
                var id = document.Entities[i].Id;
                scene.AddMask(i, document, id, pose);
                if (hidden != null && hidden(id)) continue;
                if (!ScenePicker.TryReadSprite(document, id, out var name, out var sprite, out var position, pose)) continue;
                if (!library.TryFind(name, out sprite.Sprite)) continue;
                scene.AddSprite(i, document, id, sprite, position);
            }

            if (tiles != null) AddTiles(tiles, view);
            scene.Prepare(queue, library.Table, view, stream);
        }

        /// <inheritdoc />
        public void Dispose()
        {
            space?.Dispose();
            space = null;
            Release(target);
            target = null;
            foreach (var material in pages) Release(material);
            foreach (var texture in textures) Release(texture);
            pages.Clear();
            textures.Clear();
            Release(mesh);
            commands.Release();
            queue.Dispose();
            stream.Dispose();
            scene.Dispose();
            library.Dispose();
        }

        // Only the cells in view, placed exactly as the game's tile level places them.
        private void AddTiles(TilemapDocument tiles, in Rect2D view)
        {
            var first = math.max(tiles.CellAt(view.Min), tiles.Min);
            var last = math.min(tiles.CellAt(view.Max), tiles.Min + tiles.Size - 1);
            // One atlas page after the other, as the game draws them.
            for (var page = 0; page < pages.Count; page++)
            for (var y = first.y; y <= last.y; y++)
            for (var x = first.x; x <= last.x; x++)
            {
                var kind = tiles.KindAt(new int2(x, y));
                if (kind < 0 || !library.TryFind(tiles.Kinds[kind].Sprite, out var id) || library.Table.Info(id).Page != page) continue;
                TileLevel.Fill(library.Table.Info(id), tiles.TileSize, out var scale, out var offset);
                stream.Add(new Sprite2D { Sprite = id, Color = uint.MaxValue, Scale = scale, Layer = tiles.Layer },
                    tiles.CellMin(new int2(x, y)) + offset);
            }
        }

        // One sub mesh per batch. The editor can afford managed arrays and 32-bit indices.
        // The buffers only grow, so a preview that redraws every frame makes no garbage of its own.
        private Vector3[] vertexBuffer = new Vector3[0];
        private Color32[] colorBuffer = new Color32[0];
        private Vector2[] uvBuffer = new Vector2[0];
        private int[] indexBuffer = new int[0];

        private void Upload()
        {
            var count = queue.QuadCount * 4;
            if (vertexBuffer.Length < count)
            {
                var size = Mathf.Max(count, vertexBuffer.Length * 2);
                vertexBuffer = new Vector3[size];
                colorBuffer = new Color32[size];
                uvBuffer = new Vector2[size];
            }

            for (var i = 0; i < count; i++)
            {
                var vertex = queue.Vertices[i];
                vertexBuffer[i] = new Vector3(vertex.Position.x, vertex.Position.y, 0);
                var c = vertex.Color;
                colorBuffer[i] = new Color32((byte)c, (byte)(c >> 8), (byte)(c >> 16), (byte)(c >> 24));
                uvBuffer[i] = new Vector2(vertex.Uv.x, vertex.Uv.y);
            }

            mesh.Clear();
            mesh.SetVertices(vertexBuffer, 0, count);
            mesh.SetColors(colorBuffer, 0, count);
            mesh.SetUVs(0, uvBuffer, 0, count);
            mesh.subMeshCount = Mathf.Max(queue.BatchCount, 1);
            for (var b = 0; b < queue.BatchCount; b++)
            {
                var batch = queue.Batch(b);
                var first = batch.Chunk * QuadIndices.MaxQuadsPerChunk + batch.FirstQuad;
                var length = batch.QuadCount * 6;
                if (indexBuffer.Length < length) indexBuffer = new int[Mathf.Max(length, indexBuffer.Length * 2)];
                for (var q = 0; q < batch.QuadCount; q++)
                {
                    var v = (first + q) * 4;
                    var at = q * 6;
                    indexBuffer[at] = v;
                    indexBuffer[at + 1] = v + 1;
                    indexBuffer[at + 2] = v + 2;
                    indexBuffer[at + 3] = v + 2;
                    indexBuffer[at + 4] = v + 3;
                    indexBuffer[at + 5] = v;
                }

                mesh.SetTriangles(indexBuffer, 0, length, b, false);
            }
        }

        private static void Release(UnityEngine.Object item)
        {
            if (item != null) UnityEngine.Object.DestroyImmediate(item);
        }
    }
}
