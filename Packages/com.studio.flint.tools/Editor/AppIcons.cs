#if UNITY_EDITOR
using System.IO;
using UnityEditor;
using UnityEditor.Build;
using UnityEngine;

namespace Flint.Tools
{
    /// <summary>Applies the application icons found in a folder to the player settings.</summary>
    public static class AppIcons
    {
        /// <summary>Default icon folder.</summary>
        public const string DefaultFolder = "Assets/Game/Icons";

        /// <summary>Applies the icons of <see cref="DefaultFolder"/>.</summary>
        [MenuItem("Flint/Apply App Icons")]
        public static void ApplyDefault() => Apply(DefaultFolder);

        /// <summary>
        /// Uses <c>AppIconTransparent.png</c> as the default icon, <c>AppIcon.png</c> (opaque) for Android and iOS and
        /// <c>AdaptiveBackground.png</c> plus <c>AdaptiveForeground.png</c> for Android adaptive icons.
        /// Throws when one of the files is missing.
        /// </summary>
        public static void Apply(string folder)
        {
            var transparent = Import($"{folder}/AppIconTransparent.png");
            var opaque = Import($"{folder}/AppIcon.png");
            var background = Import($"{folder}/AdaptiveBackground.png");
            var foreground = Import($"{folder}/AdaptiveForeground.png");

            PlayerSettings.SetIcons(NamedBuildTarget.Unknown, new[] { transparent }, IconKind.Any);
            ApplyPlatform(NamedBuildTarget.Android, opaque, background, foreground);
            ApplyPlatform(NamedBuildTarget.iOS, opaque, background, foreground);
            AssetDatabase.SaveAssets();
        }

        // Modules that are not installed report no icon kinds and are skipped.
        private static void ApplyPlatform(NamedBuildTarget target, Texture2D opaque, Texture2D background, Texture2D foreground)
        {
            foreach (var kind in PlayerSettings.GetSupportedIconKinds(target))
            {
                var slots = PlayerSettings.GetPlatformIcons(target, kind);
                foreach (var slot in slots)
                {
                    if (slot.minLayerCount >= 2) slot.SetTextures(background, foreground);
                    else slot.SetTextures(opaque);
                }

                PlayerSettings.SetPlatformIcons(target, kind, slots);
            }
        }

        private static Texture2D Import(string path)
        {
            if (!File.Exists(path)) throw new FileNotFoundException($"Icon {path} is missing.", path);
            var importer = (TextureImporter)AssetImporter.GetAtPath(path);
            var alpha = importer.DoesSourceTextureHaveAlpha();
            if (importer.textureCompression != TextureImporterCompression.Uncompressed || importer.mipmapEnabled
                || importer.alphaIsTransparency != alpha || importer.npotScale != TextureImporterNPOTScale.None)
            {
                importer.textureCompression = TextureImporterCompression.Uncompressed;
                importer.mipmapEnabled = false;
                importer.alphaIsTransparency = alpha;
                importer.npotScale = TextureImporterNPOTScale.None;
                importer.SaveAndReimport();
            }

            return AssetDatabase.LoadAssetAtPath<Texture2D>(path);
        }
    }
}
#endif
