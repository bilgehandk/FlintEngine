using System;
using System.Collections.Generic;
using Flint.Core;
using Unity.Mathematics;

namespace Flint.Core3D
{
    /// <summary>What lets scenes contain 3D entities.</summary>
    public static class Content3D
    {
        /// <summary>The kind of asset a <see cref="MeshId"/> refers to.</summary>
        public const string MeshKind = "mesh";
        /// <summary>The kind of asset a <see cref="MaterialId"/> refers to.</summary>
        public const string MaterialKind = "material";

        /// <summary>
        /// Adds the 3D components under the keys flint3d.position, flint3d.rotation, flint3d.scale, flint3d.previous,
        /// flint3d.mesh and flint3d.blob-shadow, with meshes and materials written as names. Meshes default to white,
        /// scales to one and shadows to a radius and strength of one half.
        /// </summary>
        public static ComponentSchema Add3D(this ComponentSchema schema)
        {
            if (schema == null) throw new ArgumentNullException(nameof(schema));
            return schema
                .Reference<MeshId>(MeshKind)
                .Reference<MaterialId>(MaterialKind)
                .Add<Position3D>("flint3d.position")
                .Add("flint3d.rotation", defaults: new Rotation3D { Value = quaternion.identity })
                .Add("flint3d.scale", defaults: new Scale3D { Value = 1 })
                .Add("flint3d.previous", defaults: new Previous3D { Rotation = quaternion.identity, Scale = 1 })
                .Add("flint3d.mesh", defaults: new Mesh3D { Color = uint.MaxValue })
                .Add("flint3d.blob-shadow", defaults: new BlobShadow3D { Radius = 0.5f, Strength = 0.5f });
        }
    }

    /// <summary>The names of the meshes and materials a game has loaded, so that scenes can refer to them.</summary>
    public sealed class AssetNames3D : IAssetNames
    {
        private readonly Dictionary<string, int> meshes = new Dictionary<string, int>(StringComparer.Ordinal);
        private readonly Dictionary<string, int> materials = new Dictionary<string, int>(StringComparer.Ordinal);

        /// <summary>Names a mesh. Names of meshes are unique.</summary>
        public void Add(string name, MeshId mesh) => Add(meshes, name, mesh.Value);

        /// <summary>Names a material other than the default one, which scenes write as null.</summary>
        public void Add(string name, MaterialId material) => Add(materials, name, material.Value);

        /// <summary>The mesh of a name; no mesh when there is none.</summary>
        public bool TryFindMesh(string name, out MeshId mesh)
        {
            var found = TryFind(Content3D.MeshKind, name, out var handle);
            mesh = new MeshId(handle);
            return found;
        }

        /// <summary>The material of a name; the default one when there is none.</summary>
        public bool TryFindMaterial(string name, out MaterialId material)
        {
            var found = TryFind(Content3D.MaterialKind, name, out var handle);
            material = new MaterialId(handle);
            return found;
        }

        /// <inheritdoc />
        public bool TryFind(string kind, string name, out int handle)
        {
            handle = 0;
            var known = Of(kind);
            return known != null && name != null && known.TryGetValue(name, out handle);
        }

        /// <inheritdoc />
        public string NameOf(string kind, int handle)
        {
            var known = Of(kind);
            if (known == null) return null;
            foreach (var pair in known)
                if (pair.Value == handle) return pair.Key;
            return null;
        }

        private Dictionary<string, int> Of(string kind) =>
            kind == Content3D.MeshKind ? meshes : kind == Content3D.MaterialKind ? materials : null;

        private static void Add(Dictionary<string, int> known, string name, int handle)
        {
            if (string.IsNullOrEmpty(name)) throw new ArgumentException("An asset needs a name.", nameof(name));
            if (handle == 0) throw new ArgumentException($"'{name}' has no handle; zero stands for none.", nameof(handle));
            if (known.ContainsKey(name)) throw new ArgumentException($"'{name}' is already named.", nameof(name));
            known.Add(name, handle);
        }
    }
}
