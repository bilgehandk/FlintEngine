using System;
using System.Collections.Generic;
using System.IO;
using Flint.Core;
using Flint.Core3D;
using Flint.Host3D;
using Unity.Mathematics;
using UnityEditor;
using UnityEngine;

namespace Game.Editor
{
    /// <summary>
    /// Takes the pictures of the 3D documentation page: a card table with gems, built from meshes made in code and the
    /// Pisti card art, drawn by the engine's mesh stage. Part of <c>tools/screenshots.sh</c>.
    /// </summary>
    internal sealed class ThreeDCapture : IDisposable
    {
        private const string Atlas = "Assets/StreamingAssets/Flint/pisti.atlas.bytes";
        private const float CardWidth = 1.4f;
        private const float CardHeight = 2f;

        private readonly World world = new World(64);
        private readonly MeshStage stage = new MeshStage();
        private readonly SpriteLibrary sprites = new SpriteLibrary();
        private readonly List<UnityEngine.Object> made = new List<UnityEngine.Object>();
        private readonly Dictionary<string, MeshId> cards = new Dictionary<string, MeshId>();
        private readonly ComponentStore<Mesh3D> meshes;
        private readonly ComponentStore<Position3D> positions;
        private readonly ComponentStore<Rotation3D> rotations;
        private readonly ComponentStore<Scale3D> scales;
        private readonly ComponentStore<BlobShadow3D> shadows;
        private readonly MaterialId printed;
        private readonly MeshId box, gem;

        private ThreeDCapture()
        {
            meshes = world.Register<Mesh3D>(64);
            positions = world.Register<Position3D>(64);
            rotations = world.Register<Rotation3D>(64);
            scales = world.Register<Scale3D>(64);
            shadows = world.Register<BlobShadow3D>(64);
            sprites.AddAtlas(SpriteAtlas.Load(File.ReadAllBytes(Atlas)));
            var art = AssetDatabase.LoadAssetAtPath<Material>(PistiSetup.MaterialPath)
                      ?? throw new FileNotFoundException($"There is no material at {PistiSetup.MaterialPath}.");
            var material = new Material(Shader.Find(MeshStage.ShaderName)) { enableInstancing = true, mainTexture = art.mainTexture };
            made.Add(material);
            printed = stage.AddMaterial(material);
            box = Add(Box());
            gem = Add(Gem());
        }

        /// <summary>Writes three-d-table and three-d-above as PNG files into <paramref name="folder"/>.</summary>
        public static void Capture(string folder)
        {
            using var table = new ThreeDCapture();
            table.Lay();
            var from = new float3(0, 7.2f, -7.6f);
            table.stage.View = Camera3D.Perspective(from, Camera3D.LookAt(from, new float3(0, 0, -0.2f)), math.radians(38), 0.3f, 60);
            table.Save(Path.Combine(folder, "three-d-table.png"), 1280, 720);
            from = new float3(0, 12, -0.4f);
            table.stage.View = Camera3D.Orthographic(from, Camera3D.LookAt(from, new float3(0, 0, -0.4f), new float3(0, 0, 1)), 4, 0.3f, 40);
            table.Save(Path.Combine(folder, "three-d-above.png"), 1280, 720);
        }

        /// <inheritdoc/>
        public void Dispose()
        {
            stage.Dispose();
            world.Dispose();
            sprites.Dispose();
            foreach (var item in made) UnityEngine.Object.DestroyImmediate(item);
        }

        private void Lay()
        {
            stage.Background = new Color32(16, 18, 28, 255);
            // The table: a slab whose top is the ground.
            Place(box, new float3(0, -0.25f, 0), quaternion.identity, new float3(13, 0.5f, 8.4f), Tint(24, 104, 66));
            Place(box, new float3(0, -0.45f, 0), quaternion.identity, new float3(13.5f, 0.5f, 8.9f), Tint(112, 72, 44));

            // A hand, fanned and lifted towards the player.
            var hand = new[] { "card-As", "card-Kh", "card-10d", "card-Jc" };
            for (var i = 0; i < hand.Length; i++)
            {
                var side = i - 1.5f;
                var at = new float3(side * 1.25f, 0.85f - math.abs(side) * 0.08f, -2.55f + i * 0.02f);
                var turn = math.mul(quaternion.RotateY(side * 0.12f), quaternion.RotateX(math.radians(52)));
                Card(hand[i], at, turn);
                Shadow(at, 0.95f, 0.45f);
            }

            // Cards on the felt, one of them caught half way through being turned over.
            var flat = quaternion.RotateX(math.radians(90));
            Card("card-5h", new float3(-0.8f, 0.02f, 0.2f), math.mul(quaternion.RotateY(0.25f), flat));
            Card("card-Qd", new float3(0.1f, 0.04f, 0.35f), math.mul(quaternion.RotateY(-0.15f), flat));
            var flipping = new float3(2.3f, 1.15f, 0.2f);
            Card("card-7s", flipping, math.mul(quaternion.RotateZ(math.radians(62)), flat));
            Shadow(flipping, 1.1f, 0.5f);

            // The draw pile, face down.
            for (var i = 0; i < 14; i++)
                Card("card-back", new float3(-4.1f, 0.02f + i * 0.035f, 0.6f), math.mul(quaternion.RotateY(0.01f * (i % 3)), flat));

            // Gems hovering over the far side.
            var colours = new[] { Tint(235, 72, 94), Tint(78, 164, 255), Tint(255, 196, 62), Tint(110, 220, 130), Tint(186, 116, 255) };
            for (var i = 0; i < colours.Length; i++)
            {
                var at = new float3((i - 2) * 1.3f + 0.9f, 0.8f + 0.18f * (i % 2), 2.5f);
                Place(gem, at, quaternion.RotateY(0.4f + i * 0.55f), 0.85f, colours[i]);
                Shadow(at, 0.55f, 0.55f);
            }

            Place(gem, new float3(4.7f, 0.45f, -0.7f), math.mul(quaternion.RotateZ(0.5f), quaternion.RotateY(0.3f)),
                new float3(0.75f, 0.75f, 0.75f), colours[2]);
        }

        private void Card(string name, float3 at, quaternion turn)
        {
            if (!cards.TryGetValue(name, out var mesh)) cards.Add(name, mesh = Add(RoundedCard(sprites.Table.Info(sprites.Find(name)))));
            Place(mesh, at, turn, 1, uint.MaxValue, printed);
            // The other side, so that a turned card is never see through.
            if (name == "card-back") return;
            if (!cards.TryGetValue("card-back", out var back)) cards.Add("card-back", back = Add(RoundedCard(sprites.Table.Info(sprites.Find("card-back")))));
            Place(back, at + math.mul(turn, new float3(0, 0, 0.012f)), math.mul(turn, quaternion.RotateY(math.PI)), 1, uint.MaxValue, printed);
        }

        private Entity Place(MeshId mesh, float3 at, quaternion turn, float3 size, uint colour, MaterialId material = default)
        {
            var entity = world.CreateEntity();
            positions.Add(entity, new Position3D { Value = at });
            rotations.Add(entity, new Rotation3D { Value = turn });
            scales.Add(entity, new Scale3D { Value = size });
            meshes.Add(entity, new Mesh3D { Mesh = mesh, Material = material, Color = colour });
            return entity;
        }

        private void Shadow(float3 under, float radius, float strength)
        {
            var entity = world.CreateEntity();
            positions.Add(entity, new Position3D { Value = under });
            shadows.Add(entity, new BlobShadow3D { Radius = radius, Strength = strength, Ground = 0.005f });
        }

        private MeshId Add(Mesh mesh)
        {
            made.Add(mesh);
            return stage.AddMesh(mesh);
        }

        private static uint Tint(byte r, byte g, byte b) => 0xFF000000u | (uint)b << 16 | (uint)g << 8 | r;

        // A card facing -z with rounded corners, showing one sprite of the atlas.
        private static Mesh RoundedCard(in SpriteInfo sprite)
        {
            const float radius = 0.12f;
            const int steps = 5;
            var outline = new List<Vector3>();
            var corners = new[] { new float2(-1, -1), new float2(-1, 1), new float2(1, 1), new float2(1, -1) };
            // Clockwise as seen from -z, one quarter circle per corner.
            var starts = new[] { 270f, 180f, 90f, 0f };
            for (var c = 0; c < 4; c++)
            {
                var center = corners[c] * (new float2(CardWidth, CardHeight) * 0.5f - radius);
                for (var s = 0; s <= steps; s++)
                {
                    var angle = math.radians(starts[c] - 90f * s / steps);
                    outline.Add(new Vector3(center.x + math.cos(angle) * radius, center.y + math.sin(angle) * radius, 0));
                }
            }

            var vertices = new List<Vector3> { Vector3.zero };
            vertices.AddRange(outline);
            var uvs = new List<Vector2>();
            var uv = sprite.Uv;
            foreach (var v in vertices)
                uvs.Add(new Vector2(math.lerp(uv.x, uv.z, v.x / CardWidth + 0.5f), math.lerp(uv.y, uv.w, v.y / CardHeight + 0.5f)));
            var triangles = new List<int>();
            for (var i = 0; i < outline.Count; i++) triangles.AddRange(new[] { 0, 1 + i, 1 + (i + 1) % outline.Count });
            var mesh = new Mesh { name = "Card" };
            mesh.SetVertices(vertices);
            mesh.SetUVs(0, uvs);
            mesh.SetTriangles(triangles, 0);
            mesh.RecalculateNormals();
            mesh.RecalculateBounds();
            return mesh;
        }

        private static Mesh Box()
        {
            var corners = new Vector3[8];
            for (var i = 0; i < 8; i++) corners[i] = new Vector3((i & 1) - 0.5f, (i >> 1 & 1) - 0.5f, (i >> 2 & 1) - 0.5f);
            return Faceted("Box", corners,
                0, 2, 3, 0, 3, 1, 5, 7, 6, 5, 6, 4, 4, 6, 2, 4, 2, 0, 1, 3, 7, 1, 7, 5, 2, 6, 7, 2, 7, 3, 4, 0, 1, 4, 1, 5);
        }

        private static Mesh Gem()
        {
            var points = new[]
            {
                new Vector3(0, 0.6f, 0), new Vector3(0.45f, 0, 0), new Vector3(0, 0, 0.45f), new Vector3(-0.45f, 0, 0),
                new Vector3(0, 0, -0.45f), new Vector3(0, -0.6f, 0),
            };
            return Faceted("Gem", points, 0, 1, 4, 0, 2, 1, 0, 3, 2, 0, 4, 3, 5, 4, 1, 5, 1, 2, 5, 2, 3, 5, 3, 4);
        }

        // Vertices of their own for every triangle, so that each face is flat.
        private static Mesh Faceted(string name, Vector3[] points, params int[] corners)
        {
            var vertices = new Vector3[corners.Length];
            var triangles = new int[corners.Length];
            for (var i = 0; i < corners.Length; i++)
            {
                vertices[i] = points[corners[i]];
                triangles[i] = i;
            }

            var mesh = new Mesh { name = name, vertices = vertices, triangles = triangles };
            mesh.RecalculateNormals();
            mesh.RecalculateBounds();
            return mesh;
        }

        private void Save(string path, int width, int height)
        {
            var target = new RenderTexture(width, height, 24, RenderTextureFormat.ARGB32) { antiAliasing = 4 };
            var holder = new GameObject("Capture");
            var camera = holder.AddComponent<Camera>();
            camera.targetTexture = target;
            camera.allowMSAA = true;
            camera.enabled = false;
            var picture = new Texture2D(width, height, TextureFormat.RGB24, false);
            var before = RenderTexture.active;
            try
            {
                stage.Prepare(world, 1, (float)width / height);
                stage.Present(camera);
                var eye = Array.Find(Resources.FindObjectsOfTypeAll<Camera>(), c => c.name == "Flint 3D View" && c.targetTexture == target)
                          ?? throw new InvalidOperationException("The stage made no camera.");
                eye.Render();
                RenderTexture.active = target;
                picture.ReadPixels(new Rect(0, 0, width, height), 0, 0);
                eye.targetTexture = null;
                File.WriteAllBytes(path, picture.EncodeToPNG());
            }
            finally
            {
                RenderTexture.active = before;
                camera.targetTexture = null;
                UnityEngine.Object.DestroyImmediate(holder);
                UnityEngine.Object.DestroyImmediate(picture);
                target.Release();
                UnityEngine.Object.DestroyImmediate(target);
            }
        }
    }
}
