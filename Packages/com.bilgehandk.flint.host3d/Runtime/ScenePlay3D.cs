using System;
using System.Collections.Generic;
using Flint.Core;
using Flint.Core3D;
using Flint.Host;
using Unity.Jobs;
using Unity.Mathematics;
using UnityEngine;

namespace Flint.Host3D
{
    /// <summary>
    /// Plays the meshes of a scene in a <see cref="ScenePlayApp"/>: loads the compiled models, and shows all of them
    /// from the front and above, as no camera is part of a scene yet.
    /// </summary>
    public sealed class ScenePlay3D : IScenePlayExtension
    {
        /// <summary>The ending of a compiled mesh.</summary>
        public const string MeshSuffix = ".mesh.bytes";
        /// <summary>The ending of a compiled material.</summary>
        public const string MaterialSuffix = ".material.bytes";
        /// <summary>How steeply the scene is looked down on, in radians.</summary>
        public const float Pitch = 0.75f;

        private readonly string[] meshFiles;
        private readonly string[] materialFiles;
        private readonly List<AssetRequest> requests = new List<AssetRequest>();
        private float framedFor;

        /// <summary>
        /// Plays with these compiled files; a scene names each mesh and material as its file is called, without the ending.
        /// </summary>
        public ScenePlay3D(IReadOnlyList<string> meshFiles, IReadOnlyList<string> materialFiles = null)
        {
            if (meshFiles == null) throw new ArgumentNullException(nameof(meshFiles));
            this.meshFiles = Copy(meshFiles);
            this.materialFiles = Copy(materialFiles ?? Array.Empty<string>());
        }

        /// <summary>The picture, once built.</summary>
        public MeshStage Stage { get; private set; }

        /// <inheritdoc />
        public IUnderlay Underlay => framedFor > 0 ? Stage : null;

        /// <inheritdoc />
        public bool IsLoaded
        {
            get
            {
                foreach (var request in requests)
                    if (!request.IsDone) return false;
                return true;
            }
        }

        /// <inheritdoc />
        public void Register(ComponentSchema schema)
        {
            if (schema == null) throw new ArgumentNullException(nameof(schema));
            if (!schema.Contains("flint3d.mesh")) schema.Add3D();
        }

        /// <inheritdoc />
        public void Load(IAssetProvider assets)
        {
            if (assets == null) throw new ArgumentNullException(nameof(assets));
            foreach (var file in meshFiles) requests.Add(assets.Load(file));
            foreach (var file in materialFiles) requests.Add(assets.Load(file));
        }

        /// <inheritdoc />
        public IAssetNames Build()
        {
            for (var i = 0; i < requests.Count; i++)
                if (!requests[i].Succeeded)
                    throw new InvalidOperationException($"The scene could not be loaded: {File(i)}: {requests[i].Error}");

            Stage = new MeshStage(math.max(meshFiles.Length, 1)) { Background = new Color32(22, 24, 31, 255) };
            for (var i = 0; i < meshFiles.Length; i++)
                Stage.AddMesh(NameOf(meshFiles[i], MeshSuffix), MeshAsset.Load(requests[i].GetBytes()));
            for (var i = 0; i < materialFiles.Length; i++)
                Stage.AddMaterial(NameOf(materialFiles[i], MaterialSuffix), MaterialAsset.Load(requests[meshFiles.Length + i].GetBytes()));
            return Stage.Names;
        }

        /// <inheritdoc />
        public void StartTimeline(World world, Entity entity, TimelineLibrary clips, TimelineId clip)
        {
            if (world == null) throw new ArgumentNullException(nameof(world));
            if (clips == null) throw new ArgumentNullException(nameof(clips));
            var positions = world.Store<Position3D>();
            if (!positions.Has(entity)) return;
            if (!world.TryStore(out ComponentStore<TimelineBase3D> bases)) bases = world.Register<TimelineBase3D>(positions.Count);

            var rotations = world.Store<Rotation3D>();
            if ((clips.Has(clip, TimelineProperty.RotationX) || clips.Has(clip, TimelineProperty.RotationY)
                 || clips.Has(clip, TimelineProperty.RotationZ)) && !rotations.Has(entity))
                rotations.Add(entity, new Rotation3D { Value = quaternion.identity });
            var scales = world.Store<Scale3D>();
            if ((clips.Has(clip, TimelineProperty.ScaleX) || clips.Has(clip, TimelineProperty.ScaleY)
                 || clips.Has(clip, TimelineProperty.ScaleZ)) && !scales.Has(entity))
                scales.Add(entity, new Scale3D { Value = 1 });

            var start = new TimelineBase3D
            {
                Position = positions.Get(entity).Value,
                Rotation = rotations.TryGet(entity, out var rotation) ? rotation.Value : quaternion.identity,
                Scale = scales.TryGet(entity, out var scale) ? scale.Value : new float3(1),
            };
            bases.Add(entity, start);
            // What moves is drawn between two steps.
            var previous = world.Store<Previous3D>();
            if (!previous.Has(entity))
                previous.Add(entity, new Previous3D { Position = start.Position, Rotation = start.Rotation, Scale = start.Scale });
        }

        /// <inheritdoc />
        public void PoseTimelines(World world, TimelineView clips, float deltaTime)
        {
            if (!world.TryStore(out ComponentStore<TimelineBase3D> bases)) return;
            // At the start there is nothing to come from: the previous transform is the posed one.
            if (deltaTime != 0) Snapshot(world);
            new PoseTimelines3DJob
            {
                Bases = bases.View(), Timelines = world.Store<Timeline2D>().View(), Positions = world.Store<Position3D>().View(),
                Rotations = world.Store<Rotation3D>().View(), Scales = world.Store<Scale3D>().View(), Clips = clips,
            }.Run();
            if (deltaTime == 0) Snapshot(world);
        }

        private static void Snapshot(World world) => new SnapshotTransformsJob
        {
            Positions = world.Store<Position3D>().View(), Rotations = world.Store<Rotation3D>().View(),
            Scales = world.Store<Scale3D>().View(), Previous = world.Store<Previous3D>().View(),
        }.Run();

        /// <inheritdoc />
        public void Render(World world, RenderFrame frame)
        {
            if (Stage == null) return;
            var aspect = math.max(frame.Screen.Aspect, 0.01f);
            // Framed once for each shape of the screen; what moves afterwards does not drag the camera along.
            if (aspect != framedFor && Stage.TryExtent(world, out var min, out var max))
            {
                var view = new OrbitView { Pitch = Pitch };
                view.Frame(min, max, aspect);
                Stage.View = view.Camera;
                framedFor = aspect;
            }

            Stage.Prepare(world, frame.Alpha, aspect);
        }

        /// <inheritdoc />
        public void Dispose()
        {
            foreach (var request in requests) request.Dispose();
            requests.Clear();
            Stage?.Dispose();
            Stage = null;
            framedFor = 0;
        }

        private string File(int index) => index < meshFiles.Length ? meshFiles[index] : materialFiles[index - meshFiles.Length];

        private static string NameOf(string file, string suffix) =>
            file.EndsWith(suffix, StringComparison.Ordinal) ? file.Substring(0, file.Length - suffix.Length) : file;

        private static string[] Copy(IReadOnlyList<string> files)
        {
            var copy = new string[files.Count];
            for (var i = 0; i < copy.Length; i++) copy[i] = files[i];
            return copy;
        }
    }
}
