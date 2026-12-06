using System.IO;
using System.Linq;
using NUnit.Framework;
using UnityEditor;
using UnityEditor.Build;
using UnityEngine;

namespace Flint.Tools.Tests
{
    public sealed class AppIconsTests
    {
        private static Texture2D Load(string file) =>
            AssetDatabase.LoadAssetAtPath<Texture2D>($"{AppIcons.DefaultFolder}/{file}");

        [Test]
        public void AppIcons_ProjectSettings_UseTheTransparentIconByDefault()
        {
            var icons = PlayerSettings.GetIcons(NamedBuildTarget.Unknown, IconKind.Any);
            Assert.IsNotEmpty(icons);
            Assert.IsNotNull(Load("AppIconTransparent.png"));
            Assert.AreEqual(Load("AppIconTransparent.png"), icons[0]);
        }

        [TestCase("Android")]
        [TestCase("iPhone")]
        public void AppIcons_ProjectSettings_FillEveryMobileIconSlot(string platform)
        {
            var target = platform == "Android" ? NamedBuildTarget.Android : NamedBuildTarget.iOS;
            var kinds = PlayerSettings.GetSupportedIconKinds(target);
            if (kinds.Length == 0) Assert.Inconclusive($"The {platform} module is not installed.");

            var opaque = Load("AppIcon.png");
            var background = Load("AdaptiveBackground.png");
            var foreground = Load("AdaptiveForeground.png");
            foreach (var kind in kinds)
            {
                var slots = PlayerSettings.GetPlatformIcons(target, kind);
                Assert.IsNotEmpty(slots, kind.ToString());
                foreach (var slot in slots)
                {
                    var textures = slot.GetTextures();
                    Assert.IsNotEmpty(textures, $"{kind} {slot.width}px");
                    if (slot.minLayerCount >= 2)
                        CollectionAssert.AreEqual(new[] { background, foreground }, textures.Take(2).ToArray(), $"{kind} {slot.width}px");
                    else
                        Assert.AreEqual(opaque, textures[0], $"{kind} {slot.width}px");
                }
            }
        }

        [TestCase("AppIcon.png", false)]
        [TestCase("AppIconTransparent.png", true)]
        [TestCase("AdaptiveForeground.png", true)]
        [TestCase("AdaptiveBackground.png", false)]
        public void AppIcons_Files_AreSquareAndImportedWithoutCompression(string file, bool transparent)
        {
            var path = $"{AppIcons.DefaultFolder}/{file}";
            var importer = (TextureImporter)AssetImporter.GetAtPath(path);
            Assert.AreEqual(TextureImporterCompression.Uncompressed, importer.textureCompression);
            Assert.IsFalse(importer.mipmapEnabled);
            Assert.AreEqual(transparent, importer.DoesSourceTextureHaveAlpha());
            var texture = Load(file);
            Assert.AreEqual(texture.width, texture.height);
            Assert.GreaterOrEqual(texture.width, 432);
        }

        [Test]
        public void AppIcons_Apply_RejectsAFolderWithoutIcons()
        {
            Assert.Throws<FileNotFoundException>(() => AppIcons.Apply("Assets/DoesNotExist"));
        }

        [Test]
        public void AppIcons_ApplyDefault_IsRepeatable()
        {
            AppIcons.ApplyDefault();
            var first = PlayerSettings.GetIcons(NamedBuildTarget.Unknown, IconKind.Any);
            AppIcons.ApplyDefault();
            CollectionAssert.AreEqual(first, PlayerSettings.GetIcons(NamedBuildTarget.Unknown, IconKind.Any));
        }
    }
}
