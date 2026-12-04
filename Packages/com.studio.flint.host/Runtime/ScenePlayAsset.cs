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
        [SerializeField] private string timelineFile;
        [SerializeField] private string[] atlasFiles;
        [SerializeField] private string inputFile;
        [SerializeField] private ScenePlayExtensionAsset extension;

        /// <summary>The compiled scene, such as <c>arena.scene.bytes</c>.</summary>
        public string SceneFile => sceneFile;
        /// <summary>Its tilemap, or empty.</summary>
        public string TilemapFile => tilemapFile;
        /// <summary>Its keyframe timelines, or empty.</summary>
        public string TimelineFile => timelineFile;
        /// <summary>The atlases, in the order of the host's materials.</summary>
        public IReadOnlyList<string> AtlasFiles => atlasFiles;

        /// <summary>The project's input map, or empty.</summary>
        public string InputFile => inputFile;

        /// <summary>What plays the parts of the scene the host does not know, or null.</summary>
        public ScenePlayExtensionAsset Extension => extension;

        /// <summary>Sets what is played.</summary>
        public void Set(string scene, string[] atlases, string tilemap = null, string timeline = null, string input = null,
            ScenePlayExtensionAsset extension = null)
        {
            this.extension = extension;
            inputFile = input;
            timelineFile = timeline;
            sceneFile = scene;
            atlasFiles = atlases;
            tilemapFile = tilemap;
        }

        /// <inheritdoc />
        public override IFlintApp CreateApp() => CreateApp(new StreamingAssetProvider(), null);

        /// <inheritdoc />
        public override IFlintApp CreateApp(IAssetProvider assets, ISaveStore save) => new ScenePlayApp(assets,
            Core.ComponentSchema.CreateStandard(), sceneFile, atlasFiles, tilemapFile: Optional(tilemapFile), timelineFile: Optional(timelineFile),
            inputFile: Optional(inputFile), extension: extension == null ? null : extension.Create());

        // Unity keeps a string that was never set as empty.
        private static string Optional(string file) => string.IsNullOrEmpty(file) ? null : file;
    }
}
