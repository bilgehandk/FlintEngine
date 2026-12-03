using Flint.Core;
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

        private static Color32[] Draw(string name)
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
            var world = new BenchWorld(150, Rect2D.FromCamera(float2.zero, 9, camera.aspect), 7);
            IRenderPath path = null;
            var read = new Texture2D(Width, Height, TextureFormat.RGBA32, false);
            var previous = RenderTexture.active;
            try
            {
                path = name == "c0" ? new SpriteRendererPath(world, texture, true)
                    : name == "c1" ? new SpriteRendererPath(world, texture, false)
                    : name == "c2" ? (IRenderPath)new ExpertMeshPath(world, material)
                    : new MeshPath(world, material);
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
