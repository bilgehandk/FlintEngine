using System;
using System.Collections;
using Flint.Core;
using Flint.Core3D;
using Flint.Host;
using Flint.TestSupport;
using NUnit.Framework;
using Unity.Mathematics;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.TestTools;

namespace Flint.Host3D.Tests
{
    // What the 3D stage really puts on the screen.
    public sealed class MeshStagePixelTests
    {
        private const int Size = 100;

        // Runs the app on a real host for a few frames and hands over the picture; 10 pixels are one unit.
        private static IEnumerator Shoot(StageApp app, Action<Texture2D> check)
        {
            if (SystemInfo.graphicsDeviceType == GraphicsDeviceType.Null)
                Assert.Ignore("Needs a graphics device; run PlayMode tests without -nographics.");

            var target = new RenderTexture(Size, Size, 24, RenderTextureFormat.ARGB32, RenderTextureReadWrite.Linear) { filterMode = FilterMode.Point };
            var cameraObject = new GameObject("View");
            var camera = cameraObject.AddComponent<Camera>();
            camera.targetTexture = target;
            camera.clearFlags = CameraClearFlags.SolidColor;
            camera.backgroundColor = Color.magenta;
            var material = new Material(Shader.Find(SpriteMeshRenderer.ShaderName));
            var go = new GameObject("Host");
            var host = go.AddComponent<FlintHost>();
            host.ViewCamera = camera;
            host.SpriteMaterial = material;
            var picture = new Texture2D(Size, Size, TextureFormat.RGBA32, false);
            try
            {
                host.Run(app);
                for (var i = 0; i < 4; i++) yield return null;
                var previous = RenderTexture.active;
                RenderTexture.active = target;
                picture.ReadPixels(new Rect(0, 0, Size, Size), 0, 0);
                RenderTexture.active = previous;
                check(picture);
            }
            finally
            {
                // At once: a render texture must not be released while a camera still draws into it.
                UnityEngine.Object.DestroyImmediate(go);
                app.Dispose();
                UnityEngine.Object.DestroyImmediate(cameraObject);
                UnityEngine.Object.Destroy(material);
                UnityEngine.Object.Destroy(picture);
                target.Release();
                UnityEngine.Object.Destroy(target);
            }
        }

        private static void Pixel(Texture2D picture, float x, float y, int r, int g, int b, string what)
        {
            var seen = (Color32)picture.GetPixel((int)((x + 5) * 10), (int)((y + 5) * 10));
            Assert.IsTrue(math.abs(seen.r - r) <= 3 && math.abs(seen.g - g) <= 3 && math.abs(seen.b - b) <= 3, $"{what}: {seen}");
        }

        [UnityTest]
        public IEnumerator Meshes_AreDrawnWithDepth_UnderTheSprites()
        {
            var app = new StageApp(a =>
            {
                a.Add(new float3(0, 0, 0), 4, StageApp.Green);
                // Added later and farther away: depth, not the order of drawing, hides it.
                a.Add(new float3(1, 0, 5), 6, StageApp.Blue);
                a.Sprite(new float2(-1.5f, 0), 1);
            });
            app.Stage.Background = new Color(0.2f, 0.4f, 0.6f);

            return Shoot(app, picture =>
            {
                Pixel(picture, 0.55f, 0.05f, 0, 255, 0, "the near quad");
                Pixel(picture, 3.55f, 0.05f, 0, 0, 255, "the far quad beside it");
                Pixel(picture, -1.45f, 0.05f, 255, 255, 255, "the sprite over both");
                Pixel(picture, -4.45f, 4.05f, 51, 102, 153, "the stage's background, not the sprite camera's");
            });
        }

        [UnityTest]
        public IEnumerator Light_FollowsTheSurface_AlsoWhenScaledUnevenly()
        {
            Mesh leaning = null;
            var app = new StageApp(a =>
            {
                leaning = StageApp.QuadMesh(new Vector3(0, 1, -1).normalized, 1);
                var id = a.Stage.AddMesh(leaning);
                var away = StageApp.QuadMesh(new Vector3(0, 0, 1), 0);
                a.Add(new float3(-2.5f, 0, 0), 2, StageApp.White, a.Stage.AddMesh(away));
                // Stretched three times in height the surface faces the camera more: 0.316 up, 0.949 towards it.
                a.Add(new float3(2.5f, 0, 0), new float3(2, 3, 1), StageApp.White, id);
            });

            return Shoot(app, picture =>
            {
                Pixel(picture, -2.45f, 0.05f, 64, 64, 64, "facing away: the ambient light alone");
                var lit = (int)math.round((0.25f + 0.75f * 3 / math.sqrt(10f)) * 255);
                Pixel(picture, 2.55f, 0.05f, lit, lit, lit, "the stretched slope");
                UnityEngine.Object.Destroy(leaning);
            });
        }

        [UnityTest]
        public IEnumerator ABlobShadow_DarkensTheGround_SoftlyTowardsItsEdge()
        {
            var app = new StageApp(a =>
            {
                // Looking straight down at the ground.
                a.Stage.View = Camera3D.Orthographic(new float3(0, 10, 0),
                    Camera3D.LookAt(new float3(0, 10, 0), 0, new float3(0, 0, 1)), 5, 0.1f, 100);
                var e = a.World.CreateEntity();
                a.Places.Add(e, new Position3D { Value = new float3(0, 2, 0) });
                a.Shadows.Add(e, new BlobShadow3D { Radius = 3, Strength = 0.8f });
            });
            app.Stage.Background = Color.white;

            return Shoot(app, picture =>
            {
                Pixel(picture, 0.05f, 0.05f, 51, 51, 51, "the middle");
                Pixel(picture, 4.05f, 4.05f, 255, 255, 255, "outside");
                var halfway = picture.GetPixel(65, 50).r;
                Assert.That(halfway, Is.InRange(0.3f, 0.7f), "soft on the way out");
            });
        }

        [UnityTest]
        public IEnumerator ManyInstances_KeepTheirOwnColours_AcrossBatches()
        {
            const int count = 1600;
            var app = new StageApp(a =>
            {
                for (var i = 0; i < count; i++)
                    a.Add(new float3(i % 40 * 0.25f - 4.875f, i / 40 * 0.25f - 4.875f, 0), 0.25f, 0xFF000000u | (uint)(i % 251) | (uint)(i / 251 * 40) << 8);
            });

            return Shoot(app, picture =>
            {
                Assert.AreEqual(2, app.Stage.Queue.BatchCount);
                var wrong = 0;
                for (var i = 0; i < count; i++)
                {
                    var seen = (Color32)picture.GetPixel((int)((i % 40 * 0.25f + 0.125f) * 10), (int)((i / 40 * 0.25f + 0.125f) * 10));
                    if (math.abs(seen.r - i % 251) > 3 || math.abs(seen.g - i / 251 * 40) > 3) wrong++;
                }

                Assert.AreEqual(0, wrong);
            });
        }

        [UnityTest]
        public IEnumerator AModelFile_NamedByAScene_IsSeenFromItsFront()
        {
            var texture = new Texture2D(2, 2);
            texture.SetPixels(new[] { Color.red, Color.red, Color.red, Color.red });
            var glb = new GlbBuilder();
            // A square of size 4 that faces the viewer of the file.
            var positions = glb.Floats("VEC3", -2, -2, 0, 2, -2, 0, 2, 2, 0, -2, 2, 0);
            var uvs = glb.Floats("VEC2", 0, 1, 1, 1, 1, 0, 0, 0);
            var indices = glb.Shorts(0, 1, 2, 0, 2, 3);
            var view = glb.View(texture.EncodeToPNG());
            glb.Meshes = $@"{{ ""primitives"": [ {{ ""attributes"": {{ ""POSITION"": {positions}, ""TEXCOORD_0"": {uvs} }}, ""indices"": {indices}, ""material"": 0 }} ] }}";
            glb.Materials = @"{ ""pbrMetallicRoughness"": { ""baseColorTexture"": { ""index"": 0 } } }";
            glb.Textures = @"{ ""source"": 0 }";
            glb.Images = $@"{{ ""bufferView"": {view}, ""mimeType"": ""image/png"" }}";
            UnityEngine.Object.Destroy(texture);
            var model = GlbReader.Read(glb.ToBytes());
            var schema = ComponentSchema.CreateStandard().Add3D();
            var scene = SceneJson.Compile(@"{ ""format"": ""flint.scene"", ""version"": 1, ""entities"": [
              { ""components"": { ""flint3d.position"": {}, ""flint3d.mesh"": { ""Mesh"": ""tile"", ""Material"": ""tile"" } } } ] }", schema);
            var app = new StageApp(a =>
            {
                a.Stage.AddMesh("tile", model.Mesh);
                a.Stage.AddMaterial("tile", model.Material);
                using var template = SceneAsset.Load(scene).Bind(a.World, schema, names: a.Stage.Names);
                template.Instantiate();
            });

            return Shoot(app, picture =>
            {
                Pixel(picture, 0.55f, 0.55f, 255, 0, 0, "the front of the model, in its texture");
                Pixel(picture, 3.05f, 0.05f, 0, 0, 0, "beside it");
            });
        }

        [UnityTest]
        public IEnumerator AnOwnMaterial_AndAPerspectiveCamera_AreUsed()
        {
            var texture = new Texture2D(1, 1);
            texture.SetPixel(0, 0, new Color(1, 0, 0));
            texture.Apply();
            Material own = null;
            var app = new StageApp(a =>
            {
                own = new Material(Shader.Find(MeshStage.ShaderName)) { enableInstancing = true, mainTexture = texture };
                var material = a.Stage.AddMaterial(own);
                // Twice as far, half as large.
                a.Add(new float3(-2.5f, 0, 0), 2, StageApp.White, default, material);
                a.Add(new float3(5, 0, 10), 2, StageApp.White);
                a.Stage.View = Camera3D.Perspective(new float3(0, 0, -10), quaternion.identity, 2 * math.atan(0.5f), 0.1f, 100);
            });

            return Shoot(app, picture =>
            {
                Pixel(picture, -2.45f, 0.05f, 255, 0, 0, "the textured one");
                Pixel(picture, -2.45f, 0.85f, 255, 0, 0, "as large as in the plane of the sprites");
                Pixel(picture, 2.55f, 0.05f, 255, 255, 255, "the far one, halfway to the middle");
                Pixel(picture, 2.55f, 0.85f, 0, 0, 0, "and smaller");
                UnityEngine.Object.Destroy(own);
                UnityEngine.Object.Destroy(texture);
            });
        }
    }
}
