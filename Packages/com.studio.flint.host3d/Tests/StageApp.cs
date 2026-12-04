using System;
using Flint.Core;
using Flint.Core3D;
using Flint.Host;
using Unity.Mathematics;
using UnityEngine;

namespace Flint.Host3D.Tests
{
    // A stage seen by the host's sprite camera, both looking along +z over (-5,-5)..(5,5).
    internal sealed class StageApp : IFlintApp, IUnderlayApp, IDisposable
    {
        public const uint White = uint.MaxValue;
        public const uint Red = 0xFF0000FF;
        public const uint Green = 0xFF00FF00;
        public const uint Blue = 0xFFFF0000;

        public readonly MeshStage Stage = new MeshStage();
        public readonly Mesh Quad = QuadMesh(new Vector3(0, 0, -1), 0);
        public readonly MeshId QuadId;
        private readonly Action<StageApp> build;
        private readonly SpriteTable table = new SpriteTable(1);
        private ComponentStore<Sprite2D> sprites;
        private ComponentStore<Position2D> positions;

        public World World;
        public ComponentStore<Mesh3D> Meshes;
        public ComponentStore<Position3D> Places;
        public ComponentStore<Scale3D> Sizes;
        public ComponentStore<BlobShadow3D> Shadows;

        public StageApp(Action<StageApp> build)
        {
            this.build = build;
            Stage.View = Camera3D.Orthographic(new float3(0, 0, -10), quaternion.identity, 5, 0.1f, 100);
            // Facing the light a surface has exactly its colour, away from it a quarter.
            Stage.Light = new Light3D { Direction = new float3(0, 0, 1), Color = new Color(0.75f, 0.75f, 0.75f), Ambient = new Color(0.25f, 0.25f, 0.25f) };
            Stage.Background = Color.black;
            QuadId = Stage.AddMesh(Quad);
        }

        public IUnderlay Underlay => Stage;

        public void Initialize(World world)
        {
            World = world;
            Meshes = world.Register<Mesh3D>(2048);
            Places = world.Register<Position3D>(2048);
            Sizes = world.Register<Scale3D>(2048);
            Shadows = world.Register<BlobShadow3D>(16);
            sprites = world.Register<Sprite2D>(8);
            positions = world.Register<Position2D>(8);
            build(this);
        }

        public Entity Add(float3 at, float3 size, uint color, MeshId mesh = default, MaterialId material = default)
        {
            var e = World.CreateEntity();
            Places.Add(e, new Position3D { Value = at });
            Sizes.Add(e, new Scale3D { Value = size });
            Meshes.Add(e, new Mesh3D { Mesh = mesh.Equals(default(MeshId)) ? QuadId : mesh, Material = material, Color = color });
            return e;
        }

        public void Sprite(float2 at, float size)
        {
            var e = World.CreateEntity();
            positions.Add(e, new Position2D { Value = at });
            var square = table.Add(new SpriteInfo { Uv = new float4(0, 0, 1, 1), Size = size, Pivot = 0.5f });
            sprites.Add(e, new Sprite2D { Sprite = square, Color = White, Scale = 1 });
        }

        public void FixedStep(World world, in InputState input, float deltaTime) { }

        public void Render(World world, RenderFrame frame)
        {
            Stage.Prepare(world, frame.Alpha, frame.Screen.Aspect);
            frame.Sprites.Prepare(sprites, positions, table, Rect2D.FromCamera(float2.zero, 5, 1));
        }

        public void Dispose()
        {
            Stage.Dispose();
            table.Dispose();
            UnityEngine.Object.Destroy(Quad);
        }

        // A square of size 1 around the origin, seen from -z, leaning back by rising z with y.
        public static Mesh QuadMesh(Vector3 normal, float lean)
        {
            var mesh = new Mesh
            {
                vertices = new[]
                {
                    new Vector3(-0.5f, -0.5f, -0.5f * lean), new Vector3(-0.5f, 0.5f, 0.5f * lean),
                    new Vector3(0.5f, 0.5f, 0.5f * lean), new Vector3(0.5f, -0.5f, -0.5f * lean),
                },
                normals = new[] { normal, normal, normal, normal },
                triangles = new[] { 0, 1, 2, 0, 2, 3 },
            };
            mesh.RecalculateBounds();
            return mesh;
        }
    }
}
