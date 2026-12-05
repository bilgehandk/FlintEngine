using System;
using System.Collections.Generic;
using Flint.Core;
using Flint.Core3D;
using Flint.Host3D;
using Flint.Tools;
using Unity.Mathematics;
using UnityEngine;

namespace Flint.Studio
{
    // Draws and picks the 3D entities of a document with the game's own stage, from the models of the source folder.
    internal sealed class SpacePreview : IDisposable
    {
        private readonly MeshStage stage;
        private readonly Dictionary<string, (float3 center, float3 extents)> sizes =
            new Dictionary<string, (float3, float3)>(StringComparer.Ordinal);
        private readonly List<string> meshNames = new List<string>();
        private readonly List<string> materialNames = new List<string>();
        private readonly List<Entity> entities = new List<Entity>();
        private readonly Dictionary<Entity, int> ids = new Dictionary<Entity, int>();
        private readonly SpaceGrid ground = new SpaceGrid();
        private readonly UnityEngine.Rendering.CommandBuffer commands = new UnityEngine.Rendering.CommandBuffer { name = "Flint Studio 3D" };
        private World world;
        private int capacity;
        private RenderTexture target;

        public SpacePreview(string sourceFolder)
        {
            var models = ContentCompiler.ReadModels(sourceFolder);
            stage = new MeshStage(math.max(models.Count, 1)) { Background = new Color32(22, 24, 31, 255) };
            try
            {
                foreach (var pair in models)
                {
                    var mesh = pair.Value.Mesh;
                    stage.AddMesh(pair.Key, mesh);
                    meshNames.Add(pair.Key);
                    var min = new float3(float.MaxValue);
                    var max = new float3(float.MinValue);
                    foreach (var position in mesh.Positions)
                    {
                        min = math.min(min, position);
                        max = math.max(max, position);
                    }

                    sizes[pair.Key] = ((min + max) * 0.5f, (max - min) * 0.5f);
                    if (pair.Value.Material == null) continue;
                    stage.AddMaterial(pair.Key, pair.Value.Material);
                    materialNames.Add(pair.Key);
                }
            }
            catch
            {
                stage.Dispose();
                throw;
            }
        }

        // The meshes and materials scenes may name.
        public IReadOnlyList<string> MeshNames => meshNames;
        public IReadOnlyList<string> MaterialNames => materialNames;
        // Meshes of the latest picture and the calls they took.
        public int InstanceCount => stage.Queue.InstanceCount;
        public int DrawCalls => stage.Queue.BatchCount;

        // How the animator shows one entity right now, or null.
        public ScenePose Posing { get; set; }

        public bool Knows(string mesh) => mesh != null && sizes.ContainsKey(mesh);

        public RenderTexture Render(SceneDocument document, in Camera3D camera, int width, int height, Func<int, bool> hidden,
            GridPlan? grid = null)
        {
            width = Mathf.Clamp(width, 1, 8192);
            height = Mathf.Clamp(height, 1, 8192);
            if (target == null || target.width != width || target.height != height)
            {
                Release();
                target = new RenderTexture(width, height, 24, RenderTextureFormat.ARGB32) { hideFlags = HideFlags.HideAndDontSave };
                target.Create();
            }

            Fill(document, hidden);
            stage.View = camera;
            stage.Prepare(world, 1, (float)width / height);
            commands.Clear();
            commands.SetRenderTarget(target);
            stage.Record(commands, (float)width / height);
            if (grid.HasValue) ground.Record(commands, grid.Value);
            Graphics.ExecuteCommandBuffer(commands);
            return target;
        }

        // The entity under a screen point: a cross within the radius first, as crosses are drawn on top, then the nearest mesh.
        public int Pick(SceneDocument document, in Camera3D camera, float2 size, float2 pointer, float radius, Func<int, bool> hidden)
        {
            var best = -1;
            var nearest = radius;
            foreach (var entity in document.Entities)
            {
                if (hidden != null && hidden(entity.Id)) continue;
                if (!SceneSpace.TryRead(document, entity.Id, Posing, out var placed) || Knows(placed.Mesh)) continue;
                if (!Gizmo3D.TryProject(camera, size, placed.Position, out var at) || math.distance(at, pointer) > nearest) continue;
                nearest = math.distance(at, pointer);
                best = entity.Id;
            }

            if (best >= 0) return best;
            Fill(document, hidden);
            stage.View = camera;
            var normalized = pointer / size;
            return stage.TryPick(world, new float2(normalized.x, 1 - normalized.y), size.x / size.y, out var found) ? ids[found] : -1;
        }

        // The eight corners of the box around an entity's mesh, turned and scaled with it; bit 0 of the index is x, 1 y, 2 z.
        public bool TryCorners(SceneDocument document, int id, float3[] corners)
        {
            if (!SceneSpace.TryRead(document, id, Posing, out var placed) || !Knows(placed.Mesh)) return false;
            var (center, extents) = sizes[placed.Mesh];
            for (var i = 0; i < 8; i++)
            {
                var side = new float3((i & 1) == 0 ? -1 : 1, (i & 2) == 0 ? -1 : 1, (i & 4) == 0 ? -1 : 1);
                corners[i] = placed.Position + math.mul(placed.Rotation, (center + extents * side) * placed.Scale);
            }

            return true;
        }

        // The box around what these entities take in space; an entity without a mesh counts as its position.
        public bool TryExtent(SceneDocument document, IEnumerable<int> chosen, out float3 min, out float3 max)
        {
            min = float.MaxValue;
            max = float.MinValue;
            var corners = new float3[8];
            var any = false;
            foreach (var id in chosen)
            {
                if (!SceneSpace.TryRead(document, id, Posing, out var placed)) continue;
                any = true;
                if (!TryCorners(document, id, corners))
                {
                    min = math.min(min, placed.Position);
                    max = math.max(max, placed.Position);
                    continue;
                }

                foreach (var corner in corners)
                {
                    min = math.min(min, corner);
                    max = math.max(max, corner);
                }
            }

            return any;
        }

        public void Dispose()
        {
            Release();
            commands.Release();
            ground.Dispose();
            world?.Dispose();
            stage.Dispose();
        }

        private void Release()
        {
            if (target == null) return;
            target.Release();
            if (Application.isPlaying) UnityEngine.Object.Destroy(target);
            else UnityEngine.Object.DestroyImmediate(target);
            target = null;
        }

        // The document's meshes as components, rebuilt for every picture.
        private void Fill(SceneDocument document, Func<int, bool> hidden)
        {
            var count = document.Entities.Count;
            if (world == null || count > capacity)
            {
                world?.Dispose();
                capacity = math.max(count, math.max(capacity * 2, 64));
                world = new World(capacity);
                world.Register<Mesh3D>(capacity);
                world.Register<Position3D>(capacity);
                world.Register<Rotation3D>(capacity);
                world.Register<Scale3D>(capacity);
                world.Register<BlobShadow3D>(capacity);
                entities.Clear();
            }

            foreach (var entity in entities) world.DestroyEntity(entity);
            entities.Clear();
            ids.Clear();
            foreach (var written in document.Entities)
            {
                if (hidden != null && hidden(written.Id)) continue;
                if (!SceneSpace.TryRead(document, written.Id, Posing, out var placed)) continue;
                var entity = world.CreateEntity();
                entities.Add(entity);
                ids[entity] = written.Id;
                world.Store<Position3D>().Add(entity, new Position3D { Value = placed.Position });
                world.Store<Rotation3D>().Add(entity, new Rotation3D { Value = placed.Rotation });
                world.Store<Scale3D>().Add(entity, new Scale3D { Value = placed.Scale });
                AddShadow(document, written.Id, entity);
                var names = (AssetNames3D)stage.Names;
                if (!names.TryFindMesh(placed.Mesh, out var mesh)) continue;
                names.TryFindMaterial(placed.Material, out var material);
                world.Store<Mesh3D>().Add(entity, new Mesh3D { Mesh = mesh, Material = material, Color = placed.Color });
            }
        }

        private void AddShadow(SceneDocument document, int id, Entity entity)
        {
            var radius = document.Get(id, "flint3d.blob-shadow", "Radius");
            if (radius == null) return;
            world.Store<BlobShadow3D>().Add(entity, new BlobShadow3D
            {
                Radius = (float)radius.AsNumber(),
                Strength = (float)document.Get(id, "flint3d.blob-shadow", "Strength").AsNumber(),
                Ground = (float)document.Get(id, "flint3d.blob-shadow", "Ground").AsNumber(),
            });
        }
    }
}
