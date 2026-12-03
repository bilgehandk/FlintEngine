using System.Collections.Generic;
using Flint.Core;
using Unity.Mathematics;
using UnityEngine;

namespace Flint.Host
{
    /// <summary>
    /// Marks a Unity scene as a Flint scene: names the compiled content and keeps what was baked from the scene's
    /// <see cref="FlintEntity"/> objects.
    /// </summary>
    [DisallowMultipleComponent]
    [AddComponentMenu("Flint/Flint Scene")]
    public sealed class FlintSceneRoot : MonoBehaviour
    {
        /// <summary>Compiled sprite atlas in StreamingAssets/Flint.</summary>
        public string atlas = "game.atlas.bytes";
        /// <summary>Compiled animation clips, or empty.</summary>
        public string animations;
        /// <summary>Compiled font, or empty.</summary>
        public string font;
        /// <summary>Name of the font's glyph sprites.</summary>
        public string fontName;
        /// <summary>Compiled tile map that becomes the level, or empty.</summary>
        public string tilemap;
        /// <summary>Compiled particle effects, or empty.</summary>
        public string effects;
        /// <summary>How many things of each kind the game expects at once.</summary>
        [Min(1)] public int capacity = 1024;
        /// <summary>The camera whose position and size the game starts with.</summary>
        public Camera viewCamera;

        /// <summary>The prefabs the scripts refer to, filled in when the scene is saved so that builds notice changes.</summary>
        [HideInInspector] public List<GameObject> prefabAssets;

        /// <summary>Filled by baking.</summary>
        [HideInInspector] public Vector2 cameraCenter;
        /// <summary>Filled by baking.</summary>
        [HideInInspector] public float cameraHalfHeight = 5;
        /// <summary>Filled by baking.</summary>
        [HideInInspector] public FlintLevelData level = new FlintLevelData();

        /// <summary>
        /// The game that plays what was baked, reading content from StreamingAssets and saving into PlayerPrefs unless
        /// told otherwise.
        /// </summary>
        public FlintSceneApp CreateApp(IAssetProvider assets = null, ISaveStore save = null) => new FlintSceneApp(
            assets ?? new StreamingAssetProvider(), save ?? new PlayerPrefsSaveStore(),
            new GameFiles
            {
                Atlas = atlas, Animations = animations, Font = font, FontName = fontName, Tilemap = tilemap, Effects = effects,
                Capacity = capacity,
            }, level, new Camera2D(new float2(cameraCenter.x, cameraCenter.y), cameraHalfHeight));
    }
}
