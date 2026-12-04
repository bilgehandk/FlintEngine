using Game.Jewels3D;
using UnityEditor;

namespace Game.Editor
{
    /// <summary>The Jewels sample with its board in 3D: its scene, one click play and builds for the Mac and the Web.</summary>
    public static class Jewels3DSetup
    {
        /// <summary>The scene.</summary>
        public const string ScenePath = "Assets/Game/Scenes/Jewels3D.unity";
        /// <summary>The asset that starts the game.</summary>
        public const string AssetPath = "Assets/Game/Jewels3D.asset";

        /// <summary>Compiles the content and creates the scene and the asset of the game.</summary>
        [MenuItem("Flint/Set Up Jewels 3D")]
        public static void Apply() => JewelsSetup.Apply<Jewels3DAsset>(ScenePath, AssetPath, 512);

        /// <summary>Opens the scene and starts play mode.</summary>
        [MenuItem("Flint/Play Jewels 3D")]
        public static void Play() => JewelsSetup.Play(ScenePath, Apply);

        /// <summary>Builds Builds/Jewels3D/Jewels3D.app.</summary>
        [MenuItem("Flint/Build Jewels 3D App (macOS)")]
        public static void BuildMacOS() =>
            JewelsSetup.Build(Apply, ScenePath, "Builds/Jewels3D/Jewels3D.app", "Jewels 3D", BuildTarget.StandaloneOSX);

        /// <summary>Builds the game for the Web into Builds/Jewels3DWeb.</summary>
        [MenuItem("Flint/Build Jewels 3D (Web)")]
        public static void BuildWeb() =>
            JewelsSetup.Build(Apply, ScenePath, "Builds/Jewels3DWeb", "Jewels 3D", BuildTarget.WebGL);
    }
}
