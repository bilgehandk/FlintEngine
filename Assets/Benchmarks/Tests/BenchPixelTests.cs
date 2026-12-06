using Flint.Core;
using Flint.Host;
using NUnit.Framework;
using Unity.Mathematics;
using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering;

namespace Flint.Benchmarks.Tests
{
    // A comparison is only worth something when every path draws the same picture. Needs a graphics device.
    public sealed class BenchPixelTests
    {
        private const int Width = 256, Height = 144;

        private static Color32[] Draw(string name, bool mixed = false)
        {
            var texture = BenchTexture.Create();
            var material = new Material(Shader.Find("Flint/Sprite")) { mainTexture = texture };
            var camera = new GameObject("Bench camera").AddComponent<Camera>();
            camera.orthographic = true;
            camera.orthographicSize = 9;
            camera.aspect = (float)Width / Height;
            camera.clearFlags = CameraClearFlags.SolidColor;
            camera.backgroundColor = Color.black;
            camera.transform.position = new Vector3(0, 0, -10);
            camera.allowHDR = false;
            camera.allowMSAA = false;
            var target = new RenderTexture(Width, Height, 24, RenderTextureFormat.ARGB32);
            camera.targetTexture = target;
            var world = new BenchWorld(150, Rect2D.FromCamera(float2.zero, 9, camera.aspect), 7, mixed);
            IRenderPath path = null;
            var read = new Texture2D(Width, Height, TextureFormat.RGBA32, false);
            var previous = RenderTexture.active;
            try
            {
                path = name == "c0" ? new SpriteRendererPath(world, texture, true)
                    : name == "c1" ? new SpriteRendererPath(world, texture, false)
                    : name == "c2" ? (IRenderPath)new ExpertMeshPath(world, material)
                    : name == "flintC" ? new CompactPath(world, material)
                    : (IRenderPath)new MeshPath(world, material);
                // The path is made first: what moves and animates afterwards must still reach the screen.
                // Only one submission: within one editor frame every earlier one would be drawn on top of it.
                for (var step = 0; mixed && step < 20; step++) world.Step(1f / 30);

                path.Render();
                camera.Render();
                RenderTexture.active = target;
                read.ReadPixels(new Rect(0, 0, Width, Height), 0, 0);
                return read.GetPixels32();
            }
            finally
            {
                RenderTexture.active = previous;
                path?.Dispose();
                world.Dispose();
                camera.targetTexture = null;
                Object.DestroyImmediate(camera.gameObject);
                Object.DestroyImmediate(target);
                Object.DestroyImmediate(read);
                Object.DestroyImmediate(material);
                Object.DestroyImmediate(texture);
            }
        }

        private static int Lit(Color32[] pixels)
        {
            var count = 0;
            foreach (var p in pixels)
                if (p.r + p.g + p.b > 30) count++;
            return count;
        }

        // Pixels that differ clearly.
        private static int Different(Color32[] a, Color32[] b)
        {
            var count = 0;
            for (var i = 0; i < a.Length; i++)
                if (Mathf.Abs(a[i].r - b[i].r) + Mathf.Abs(a[i].g - b[i].g) + Mathf.Abs(a[i].b - b[i].b) > 24) count++;
            return count;
        }

        // The compact path is the same renderer fed differently: it may differ by one step of a channel at an edge.
        [Test]
        public void TheCompactPath_DrawsTheSamePixels()
        {
            Needs();
            var mesh = Draw("flintA");
            var compact = Draw("flintC");
            Assert.Greater(Lit(mesh), 3000);
            Same(mesh, compact);
        }

        // Two pages, turned, mirrored, tilted and streamed sprites in several layers.
        [Test]
        public void TheCompactRenderer_DrawsEverySortOfPlainSpriteTheSame()
        {
            Needs();
            var mesh = DrawMixed(false);
            var compact = DrawMixed(true);
            Assert.Greater(Lit(mesh), 3000);
            Same(mesh, compact);
        }

        // WebGL 2 reads no buffers in a vertex shader: there the records come in textures. Any device that has the
        // texture format runs that path, so it is checked against the mesh here.
        [Test]
        public void TheCompactRenderer_ReadingTextures_DrawsEverySortOfPlainSpriteTheSame()
        {
            Needs();
            if (!SpriteInstanceRenderer.TexturesSupported) Assert.Ignore("Needs integer textures in a vertex shader.");
            var mesh = DrawMixed(false);
            var compact = DrawMixed(true, true);
            Assert.Greater(Lit(mesh), 3000);
            Same(mesh, compact);
        }

        private static void Needs()
        {
            if (SystemInfo.graphicsDeviceType == GraphicsDeviceType.Null)
                Assert.Ignore("Needs a graphics device; tools/test.sh playmode runs it with one.");
        }

        private static void Same(Color32[] expected, Color32[] actual)
        {
            var worst = 0;
            for (var i = 0; i < expected.Length; i++)
                worst = Mathf.Max(worst, Mathf.Abs(expected[i].r - actual[i].r), Mathf.Abs(expected[i].g - actual[i].g),
                    Mathf.Abs(expected[i].b - actual[i].b));
            Assert.LessOrEqual(worst, 1, "the largest difference of a channel");
        }

        private static Color32[] DrawMixed(bool compact, bool texture = false)
        {
            var first = BenchTexture.Create();
            // A second page that looks different: the disc fading to the right.
            var second = new Texture2D(32, 32, TextureFormat.RGBA32, false) { wrapMode = TextureWrapMode.Clamp };
            for (var y = 0; y < 32; y++)
            for (var x = 0; x < 32; x++) second.SetPixel(x, y, new Color32(255, 255, 255, (byte)(255 - x * 7)));
            second.Apply();
            var pages = new[]
            {
                new Material(Shader.Find("Flint/Sprite")) { mainTexture = first },
                new Material(Shader.Find("Flint/Sprite")) { mainTexture = second },
            };
            using var world = new World(200);
            var sprites = world.Register<Sprite2D>(200);
            var positions = world.Register<Position2D>(200);
            var tilts = world.Register<Tilt2D>(200);
            using var table = new SpriteTable(2);
            var ids = new[]
            {
                table.Add(new SpriteInfo { Uv = new float4(0, 0, 1, 1), Size = new float2(1, 2), Pivot = new float2(0.5f, 0) }),
                table.Add(new SpriteInfo { Uv = new float4(0.25f, 0, 1, 0.75f), Size = 1.5f, Pivot = 0.25f, Page = 1 }),
            };
            using var stream = new SpriteStream(50);
            var random = new FlintRandom(5);
            for (var i = 0; i < 150; i++)
            {
                var sprite = new Sprite2D
                {
                    // Runs of a page, so that several batches take turns.
                    Sprite = ids[i / 13 % 2], Color = random.NextUInt() | 0xC0000000u,
                    // Halves and quarters, which the half precision of a record holds exactly.
                    Scale = new float2(i % 4 == 0 ? -1.5f : 1.25f, i % 7 == 0 ? -0.5f : 1.75f),
                    Rotation = i % 3 == 0 ? 0 : random.NextFloat(-3, 3), Layer = (short)(i % 3),
                };
                var position = new float2(random.NextFloat(-15, 15), random.NextFloat(-8, 8));
                if (i >= 120)
                {
                    stream.Add(sprite, position);
                    continue;
                }

                var e = world.CreateEntity();
                positions.Add(e, new Position2D { Value = position });
                sprites.Add(e, sprite);
                // Half a turn about the vertical axis is a mirror that half precision holds exactly.
                if (i % 5 == 0) tilts.Add(e, new Tilt2D { Angles = new float2(0, math.PI) });
            }

            var camera = new GameObject("Bench camera").AddComponent<Camera>();
            camera.orthographic = true;
            camera.orthographicSize = 9;
            camera.aspect = (float)Width / Height;
            camera.clearFlags = CameraClearFlags.SolidColor;
            camera.backgroundColor = Color.black;
            camera.transform.position = new Vector3(0, 0, -10);
            camera.allowHDR = false;
            camera.allowMSAA = false;
            var target = new RenderTexture(Width, Height, 24, RenderTextureFormat.ARGB32);
            camera.targetTexture = target;
            var read = new Texture2D(Width, Height, TextureFormat.RGBA32, false);
            var previous = RenderTexture.active;
            using var queue = new SpriteRenderQueue(200) { Tilts = tilts, WantsInstances = compact };
            ISpriteDrawer drawer = compact ? new SpriteInstanceRenderer(pages, 0, false, texture) : (ISpriteDrawer)new SpriteMeshRenderer(pages);
            try
            {
                queue.Prepare(sprites, positions, table, Rect2D.FromCamera(float2.zero, 9, camera.aspect), stream);
                Assert.AreEqual(compact, queue.Instanced);
                drawer.Draw(queue);
                camera.Render();
                RenderTexture.active = target;
                read.ReadPixels(new Rect(0, 0, Width, Height), 0, 0);
                return read.GetPixels32();
            }
            finally
            {
                RenderTexture.active = previous;
                ((System.IDisposable)drawer).Dispose();
                camera.targetTexture = null;
                Object.DestroyImmediate(camera.gameObject);
                Object.DestroyImmediate(target);
                Object.DestroyImmediate(read);
                foreach (var page in pages) Object.DestroyImmediate(page);
                Object.DestroyImmediate(first);
                Object.DestroyImmediate(second);
            }
        }

        [TestCase("c1")]
        [TestCase("c2")]
        [TestCase("flintC")]
        public void EveryPath_DrawsTheMixedSceneAsFlintDoes(string name)
        {
            Needs();
            var flint = Draw("flintA", true);
            var other = Draw(name, true);
            Assert.Greater(Lit(flint), 3000, "Flint draws the sprites");
            Assert.AreEqual(Lit(flint), Lit(other), Lit(flint) * 0.03, "as much is covered");
            // SpriteRenderers of one layer may overlap in another order.
            var allowed = name == "c1" ? flint.Length / 4 : flint.Length / 500;
            Assert.LessOrEqual(Different(flint, other), allowed);
        }

        [TestCase("c0")]
        [TestCase("c1")]
        [TestCase("c2")]
        public void EveryBaseline_DrawsWhatFlintDraws(string name)
        {
            if (SystemInfo.graphicsDeviceType == GraphicsDeviceType.Null)
                Assert.Ignore("Needs a graphics device; tools/test.sh playmode runs it with one.");
            var flint = Draw("flintA");
            var other = Draw(name);
            Assert.Greater(Lit(flint), 3000, "Flint draws the sprites");
            Assert.AreEqual(Lit(flint), Lit(other), Lit(flint) * 0.03, "as much is covered");
            // SpriteRenderers of one layer may overlap in another order.
            var allowed = name == "c2" ? flint.Length / 500 : flint.Length / 4;
            Assert.LessOrEqual(Different(flint, other), allowed);
        }
    }
}
