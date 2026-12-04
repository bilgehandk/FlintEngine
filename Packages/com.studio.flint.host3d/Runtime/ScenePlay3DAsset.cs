using System.Collections.Generic;
using Flint.Host;
using UnityEngine;

namespace Flint.Host3D
{
    /// <summary>The meshes of a scene that is played without game code, kept next to its <see cref="ScenePlayAsset"/>.</summary>
    public sealed class ScenePlay3DAsset : ScenePlayExtensionAsset
    {
        [SerializeField] private string[] meshFiles = new string[0];
        [SerializeField] private string[] materialFiles = new string[0];

        /// <summary>The compiled meshes.</summary>
        public IReadOnlyList<string> MeshFiles => meshFiles;
        /// <summary>The compiled materials.</summary>
        public IReadOnlyList<string> MaterialFiles => materialFiles;

        /// <summary>Sets the compiled files.</summary>
        public void Set(string[] meshes, string[] materials)
        {
            meshFiles = meshes;
            materialFiles = materials;
        }

        /// <inheritdoc />
        public override IScenePlayExtension Create() => new ScenePlay3D(meshFiles, materialFiles);
    }
}
