using System.IO;
using Game.Editor;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.Rendering;

namespace Game.Tests
{
    public sealed class DocsCaptureTests
    {
        [Test]
        public void Capture_WritesEveryPictureWithSomethingOnIt()
        {
            if (SystemInfo.graphicsDeviceType == GraphicsDeviceType.Null) Assert.Ignore("Needs a graphics device.");
            var folder = Path.Combine(Path.GetTempPath(), "flint-capture-test-" + System.Guid.NewGuid().ToString("N"));
            var texture = new Texture2D(2, 2);
            try
            {
                DocsCapture.Capture(folder, 2);
                foreach (var name in DocsCapture.Stills) AssertPicture(texture, Path.Combine(folder, name + ".png"));
                foreach (var clip in new[] { "run", "phone" })
                    for (var i = 0; i < 2; i++) AssertPicture(texture, Path.Combine(folder, clip, i.ToString("000") + ".png"));
            }
            finally
            {
                Object.DestroyImmediate(texture);
                if (Directory.Exists(folder)) Directory.Delete(folder, true);
            }
        }

        // More than a handful of colours: not a blank screen.
        private static void AssertPicture(Texture2D texture, string path)
        {
            Assert.IsTrue(texture.LoadImage(File.ReadAllBytes(path)), path);
            var colors = new System.Collections.Generic.HashSet<Color32>(texture.GetPixels32());
            Assert.Greater(colors.Count, 3, path);
        }
    }
}
