using System.Collections.Generic;
using UnityEngine;

namespace Flint.Host
{
    /// <summary>
    /// Starts a <see cref="ScenePlayApp"/> on a compiled scene of the standard components: the game of a project that
    /// has only content and no code of its own, as Flint Studio builds it.
    /// </summary>
    public sealed class ScenePlayAsset : FlintAppAsset
    {
        [SerializeField] private string sceneFile;
        [SerializeField] private string tilemapFile;
        [SerializeField] private string[] atlasFiles;

        /// <summary>The compiled scene, such as <c>arena.scene.bytes</c>.</summary>
        public string SceneFile => sceneFile;
        /// <summary>Its tilemap, or empty.</summary>
        public string TilemapFile => tilemapFile;
        /// <summary>The atlases, in the order of the host's materials.</summary>
        public IReadOnlyList<string> AtlasFiles => atlasFiles;

        /// <summary>Sets what is played.</summary>
        public void Set(string scene, string[] atlases, string tilemap = null)
        {
            sceneFile = scene;
            atlasFiles = atlases;
            tilemapFile = tilemap;
        }

        /// <inheritdoc />
        public override IFlintApp CreateApp() => CreateApp(new StreamingAssetProvider(), null);

        /// <inheritdoc />
        public override IFlintApp CreateApp(IAssetProvider assets, ISaveStore save) => new ScenePlayApp(assets,
            Core.ComponentSchema.CreateStandard(), sceneFile, atlasFiles, tilemapFile: string.IsNullOrEmpty(tilemapFile) ? null : tilemapFile);
    }
}
