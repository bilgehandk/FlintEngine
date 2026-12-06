using System;
using Flint.Core;
using Unity.Burst;
using Unity.Jobs;
using Unity.Mathematics;

namespace Flint.Core3D
{
    /// <summary>Where a 3D entity is; x to the right, y up, z away from a camera that is not turned.</summary>
    public struct Position3D
    {
        /// <summary>World units.</summary>
        public float3 Value;
    }

    /// <summary>How a 3D entity is turned; without the component, or with an all zero value, it is not.</summary>
    public struct Rotation3D
    {
        /// <summary>The turn.</summary>
        public quaternion Value;
    }

    /// <summary>How large a 3D entity is; without the component it is as large as its mesh.</summary>
    public struct Scale3D
    {
        /// <summary>A factor per axis.</summary>
        public float3 Value;
    }

    /// <summary>
    /// The transform before the last step, kept by <see cref="SnapshotTransformsJob"/> for entities that are drawn
    /// between two steps.
    /// </summary>
    public struct Previous3D
    {
        /// <summary>Position before the step.</summary>
        public float3 Position;
        /// <summary>Rotation before the step.</summary>
        public quaternion Rotation;
        /// <summary>Scale before the step.</summary>
        public float3 Scale;
    }

    /// <summary>A mesh drawn at the entity's transform.</summary>
    public struct Mesh3D
    {
        /// <summary>Which mesh; the default value draws nothing.</summary>
        public MeshId Mesh;
        /// <summary>Which of the host's materials.</summary>
        public MaterialId Material;
        /// <summary>A colour the material is multiplied with, red in the lowest byte.</summary>
        public uint Color;
    }

    /// <summary>
    /// A soft round shadow on level ground under the entity, whatever it is turned or looks like. It needs no light and
    /// costs one instance.
    /// </summary>
    public struct BlobShadow3D
    {
        /// <summary>Distance from the middle to where the shadow ends; 0 draws none.</summary>
        public float Radius;
        /// <summary>How dark the middle is, from 0 to 1.</summary>
        public float Strength;
        /// <summary>The y of the ground it lies on.</summary>
        public float Ground;
    }

    /// <summary>What a <see cref="MeshRenderQueue"/> needs to draw blob shadows as instances.</summary>
    public struct BlobShadows
    {
        /// <summary>The shadows; null draws none.</summary>
        public ComponentStore<BlobShadow3D> Store;
        /// <summary>A level square of size 1 around its origin.</summary>
        public MeshId Quad;
        /// <summary>A material that fades the square out; it gets the strength as alpha.</summary>
        public MaterialId Material;
    }

    /// <summary>Copies the transforms into <see cref="Previous3D"/>; run it before a step moves anything.</summary>
    [BurstCompile]
    public struct SnapshotTransformsJob : IJob
    {
        /// <summary>The positions.</summary>
        public ComponentView<Position3D> Positions;
        /// <summary>The rotations; may be left out.</summary>
        public ComponentView<Rotation3D> Rotations;
        /// <summary>The scales; may be left out.</summary>
        public ComponentView<Scale3D> Scales;
        /// <summary>What is written.</summary>
        public ComponentView<Previous3D> Previous;

        /// <inheritdoc />
        public unsafe void Execute()
        {
            for (var i = 0; i < Previous.Count; i++)
            {
                var entity = Previous.Entities[i];
                var at = Positions.IndexOf(entity);
                if (at < 0) continue;
                Transforms.Read(entity, Rotations, Scales, out var rotation, out var scale);
                Previous.Data[i] = new Previous3D { Position = Positions.Data[at].Value, Rotation = rotation, Scale = scale };
            }
        }
    }

    internal static unsafe class Transforms
    {
        // The turn and size of an entity, with what a missing or zeroed component stands for.
        public static void Read(Entity entity, in ComponentView<Rotation3D> rotations, in ComponentView<Scale3D> scales,
            out quaternion rotation, out float3 scale)
        {
            var turn = rotations.IndexOf(entity);
            rotation = turn < 0 || math.lengthsq(rotations.Data[turn].Value.value) < 1e-8f ? quaternion.identity : rotations.Data[turn].Value;
            var size = scales.IndexOf(entity);
            scale = size < 0 ? new float3(1) : scales.Data[size].Value;
        }
    }
}
