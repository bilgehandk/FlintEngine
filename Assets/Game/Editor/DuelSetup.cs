using Game.Duel;
using UnityEditor;
using UnityEngine;

namespace Game.Editor
{
    /// <summary>Writes the scene of the card duel, the card and board sample, and opens it in play mode with one menu click.</summary>
    public static class DuelSetup
    {
        /// <summary>The scene of the game.</summary>
        public const string ScenePath = "Assets/Game/Scenes/Duel.unity";
        /// <summary>The app asset of the game.</summary>
        public const string AssetPath = "Assets/Game/Duel.asset";
        /// <summary>The sprite material of the game.</summary>
        public const string MaterialPath = "Assets/Game/Materials/Duel.mat";
        /// <summary>The generated atlas texture.</summary>
        public const string TexturePath = "Assets/Game/Generated/pisti.png";

        /// <summary>The colour behind the game.</summary>
        public static readonly Color Background = new Color32(18, 84, 52, 255);

        /// <summary>Creates the scene, the material and the asset from the sources in Assets/Game/Source.</summary>
        [MenuItem("Flint/Set Up Card Duel")]
        public static void Apply() => SampleSetup.Apply<DuelAsset>(ScenePath, AssetPath, MaterialPath, TexturePath, Background, 64);

        /// <summary>Opens the scene and enters play mode.</summary>
        [MenuItem("Flint/Play Card Duel")]
        public static void Play() => SampleSetup.Play(ScenePath, Apply);
    }
}
