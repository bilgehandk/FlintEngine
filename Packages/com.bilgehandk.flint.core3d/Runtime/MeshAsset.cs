using System;
using Flint.Core;
using Unity.Mathematics;

namespace Flint.Core3D
{
    /// <summary>
    /// The geometry of a mesh as content: for every vertex a position, normal, texture coordinate and colour (red in the
    /// lowest byte), and triangles as indices that run clockwise seen from the front.
    /// </summary>
    public sealed class MeshAsset
    {
        /// <summary>The largest number of vertices.</summary>
        public const int MaxVertices = 1 << 20;
        private const int VertexBytes = 3 * 4 + 3 * 4 + 2 * 4 + 4;

        private readonly float3[] positions;
        private readonly float3[] normals;
        private readonly float2[] uvs;
        private readonly uint[] colors;
        private readonly int[] indices;

        /// <summary>Creates a mesh from arrays that it keeps. The four vertex arrays have one length.</summary>
        public MeshAsset(float3[] positions, float3[] normals, float2[] uvs, uint[] colors, int[] indices)
        {
            this.positions = positions ?? throw new ArgumentNullException(nameof(positions));
            this.normals = normals ?? throw new ArgumentNullException(nameof(normals));
            this.uvs = uvs ?? throw new ArgumentNullException(nameof(uvs));
            this.colors = colors ?? throw new ArgumentNullException(nameof(colors));
            this.indices = indices ?? throw new ArgumentNullException(nameof(indices));
            var problem = Problem();
            if (problem != null) throw new ArgumentException(problem);

            float3 low = positions[0], high = positions[0];
            foreach (var position in positions)
            {
                low = math.min(low, position);
                high = math.max(high, position);
            }

            Bounds = new MeshBounds { Center = (low + high) / 2, Extents = (high - low) / 2 };
        }

        /// <summary>The positions of the vertices.</summary>
        public ReadOnlySpan<float3> Positions => positions;
        /// <summary>Their normals.</summary>
        public ReadOnlySpan<float3> Normals => normals;
        /// <summary>Their texture coordinates, from the lower left corner.</summary>
        public ReadOnlySpan<float2> Uvs => uvs;
        /// <summary>Their colours.</summary>
        public ReadOnlySpan<uint> Colors => colors;
        /// <summary>Three vertex numbers per triangle.</summary>
        public ReadOnlySpan<int> Indices => indices;
        /// <summary>The box around the vertices.</summary>
        public MeshBounds Bounds { get; }

        /// <summary>Serializes to the binary mesh format.</summary>
        public byte[] ToBytes() => ContentFormat.Pack(ContentFormat.MeshKind, writer =>
        {
            writer.Int32(positions.Length);
            writer.Int32(indices.Length);
            foreach (var value in positions) Write(writer, value);
            foreach (var value in normals) Write(writer, value);
            foreach (var value in uvs) writer.Float2(value);
            foreach (var value in colors) writer.Int32(unchecked((int)value));
            foreach (var value in indices) writer.Int32(value);
        });

        /// <summary>Parses the binary mesh format. Throws <see cref="FlintAssetException"/> for anything malformed.</summary>
        public static MeshAsset Load(byte[] bytes)
        {
            if (bytes == null) throw new ArgumentNullException(nameof(bytes));
            var reader = ContentFormat.Open(bytes, ContentFormat.MeshKind);
            var vertices = reader.Count("vertex", VertexBytes);
            var indices = new int[reader.Count("index", sizeof(int))];
            var positions = new float3[vertices];
            var normals = new float3[vertices];
            var uvs = new float2[vertices];
            var colors = new uint[vertices];
            for (var i = 0; i < vertices; i++) positions[i] = new float3(reader.Single(), reader.Single(), reader.Single());
            for (var i = 0; i < vertices; i++) normals[i] = new float3(reader.Single(), reader.Single(), reader.Single());
            for (var i = 0; i < vertices; i++) uvs[i] = reader.Float2();
            for (var i = 0; i < vertices; i++) colors[i] = reader.UInt32();
            for (var i = 0; i < indices.Length; i++) indices[i] = reader.Int32();
            reader.End();
            try
            {
                return new MeshAsset(positions, normals, uvs, colors, indices);
            }
            catch (ArgumentException exception)
            {
                throw new FlintAssetException(exception.Message, exception);
            }
        }

        private static void Write(ContentWriter writer, float3 value)
        {
            writer.Single(value.x);
            writer.Single(value.y);
            writer.Single(value.z);
        }

        private string Problem()
        {
            var count = positions.Length;
            if (count < 1 || count > MaxVertices) return $"A mesh has 1 to {MaxVertices} vertices, not {count}.";
            if (normals.Length != count || uvs.Length != count || colors.Length != count)
                return "Every vertex needs a position, normal, texture coordinate and colour.";
            if (indices.Length < 3 || indices.Length % 3 != 0) return $"{indices.Length} indices are not whole triangles.";
            foreach (var index in indices)
                if ((uint)index >= (uint)count) return $"There is no vertex {index}; an index is out of range.";
            for (var i = 0; i < count; i++)
                if (!math.all(math.isfinite(positions[i]) & math.isfinite(normals[i])) || !math.all(math.isfinite(uvs[i])))
                    return $"Vertex {i} is not finite.";
            return null;
        }
    }
}
