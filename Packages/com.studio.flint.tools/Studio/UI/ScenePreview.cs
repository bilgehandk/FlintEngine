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
        private readonly World world = new World(1);
        private readonly ComponentStore<Sprite2D> sprites;
        private readonly ComponentStore<Position2D> positions;
        private readonly SpriteStream stream = new SpriteStream(256);
        private readonly SpriteRenderQueue queue = new SpriteRenderQueue(256);
        private readonly Mesh mesh = new Mesh { hideFlags = HideFlags.HideAndDontSave, indexFormat = IndexFormat.UInt32 };
        private readonly UnityEngine.Rendering.CommandBuffer commands = new UnityEngine.Rendering.CommandBuffer { name = "Flint Studio" };
        private RenderTexture target;
        private readonly List<string> atlasNames = new List<string>();
        private readonly Dictionary<string, (Texture2D texture, AtlasReport report, string phoneFormat)> atlases =
            new Dictionary<string, (Texture2D, AtlasReport, string)>();

        /// <summary>Compiles the atlases of <paramref name="sourceFolder"/> into <paramref name="cacheFolder"/> and loads them.</summary>
        public ScenePreview(string sourceFolder, string cacheFolder = "Library/FlintStudio")
        {
            sprites = world.Register<Sprite2D>(1);
            positions = world.Register<Position2D>(1);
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
        public RenderTexture Render(SceneDocument document, SceneViewport viewport, int width, int height, TilemapDocument tiles = null)
        {
            var view = viewport.View;
            Prepare(document, view, tiles);
            QuadCount = queue.QuadCount;
            DrawCalls = queue.BatchCount;
            return Draw(view, width, height);
        }

        /// <summary>Draws a stream of sprites, such as particles, as the game would.</summary>
        public RenderTexture Render(SpriteStream sprites, in Rect2D view, int width, int height)
        {
            if (sprites == null) throw new ArgumentNullException(nameof(sprites));
            queue.Prepare(this.sprites, positions, library.Table, view, sprites);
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

        private void Prepare(SceneDocument document, in Rect2D view, TilemapDocument tiles)
        {
            stream.Clear();
            foreach (var entity in document.Entities)
            {
                if (!ScenePicker.TryReadSprite(document, entity.Id, out var name, out var sprite, out var position)) continue;
                if (!library.TryFind(name, out sprite.Sprite)) continue;
                stream.Add(sprite, position);
            }

            if (tiles != null) AddTiles(tiles, view);
            queue.Prepare(sprites, positions, library.Table, view, stream);
        }

        /// <inheritdoc />
        public void Dispose()
        {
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
            world.Dispose();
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
        private void Upload()
        {
            var quads = queue.QuadCount;
            var vertices = new Vector3[quads * 4];
            var colors = new Color32[quads * 4];
            var uvs = new Vector2[quads * 4];
            for (var i = 0; i < vertices.Length; i++)
            {
                var vertex = queue.Vertices[i];
                vertices[i] = new Vector3(vertex.Position.x, vertex.Position.y, 0);
                var c = vertex.Color;
                colors[i] = new Color32((byte)c, (byte)(c >> 8), (byte)(c >> 16), (byte)(c >> 24));
                uvs[i] = new Vector2(vertex.Uv.x, vertex.Uv.y);
            }

            mesh.Clear();
            mesh.vertices = vertices;
            mesh.colors32 = colors;
            mesh.uv = uvs;
            mesh.subMeshCount = Mathf.Max(queue.BatchCount, 1);
            for (var b = 0; b < queue.BatchCount; b++)
            {
                var batch = queue.Batch(b);
                var first = batch.Chunk * QuadIndices.MaxQuadsPerChunk + batch.FirstQuad;
                var indices = new int[batch.QuadCount * 6];
                for (var q = 0; q < batch.QuadCount; q++)
                {
                    var v = (first + q) * 4;
                    var at = q * 6;
                    indices[at] = v;
                    indices[at + 1] = v + 1;
                    indices[at + 2] = v + 2;
                    indices[at + 3] = v + 2;
                    indices[at + 4] = v + 3;
                    indices[at + 5] = v;
                }

                mesh.SetTriangles(indices, b, false);
            }
        }

        private static void Release(UnityEngine.Object item)
        {
            if (item != null) UnityEngine.Object.DestroyImmediate(item);
        }
    }
}
