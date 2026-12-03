using Game.Dash;
using UnityEditor;
using UnityEngine;

namespace Game.Editor
{
    /// <summary>Writes the scene of Lane Dash, the hyper casual sample, and opens it in play mode with one menu click.</summary>
    public static class DashSetup
    {
        /// <summary>The scene of the game.</summary>
        public const string ScenePath = "Assets/Game/Scenes/Dash.unity";
        /// <summary>The app asset of the game.</summary>
        public const string AssetPath = "Assets/Game/Dash.asset";
        /// <summary>The sprite material of the game.</summary>
        public const string MaterialPath = "Assets/Game/Materials/Dash.mat";
        /// <summary>The generated atlas texture.</summary>
        public const string TexturePath = "Assets/Game/Generated/dash.png";

        /// <summary>The colour behind the game.</summary>
        public static readonly Color Background = new Color32(24, 40, 34, 255);

        /// <summary>Creates the scene, the material and the asset from the sources in Assets/Game/Source.</summary>
        [MenuItem("Flint/Set Up Lane Dash")]
        public static void Apply() => SampleSetup.Apply<DashAsset>(ScenePath, AssetPath, MaterialPath, TexturePath, Background, 128);

        /// <summary>Opens the scene and enters play mode.</summary>
        [MenuItem("Flint/Play Lane Dash")]
        public static void Play() => SampleSetup.Play(ScenePath, Apply);
    }
}
