using System.IO;
using System.Linq;
using Flint.Core;
using NUnit.Framework;
using Unity.Mathematics;

namespace Flint.Studio.Tests
{
    public sealed class AtlasModelTests
    {
        private static NamedSprite Sprite(string name, int x, int y, int w, int h, int atlasWidth, int atlasHeight)
        {
            var size = new float2(atlasWidth, atlasHeight);
            return new NamedSprite(name, new SpriteInfo
            {
                Uv = new float4(new float2(x, y) / size, new float2(x + w, y + h) / size),
                Size = new float2(w, h) / 16, Pivot = 0.5f,
            });
        }

        private static AtlasReport Report(int width, int height, params (string name, int x, int y, int w, int h)[] sprites) =>
            AtlasReport.From(new SpriteAtlas(width, height,
                sprites.Select(s => Sprite(s.name, s.x, s.y, s.w, s.h, width, height)).ToArray()));

        [Test]
        public void Report_GivesTheRegionsInPixels_AndHowFullThePageIs()
        {
            var report = Report(64, 32, ("a", 2, 2, 16, 16), ("b", 22, 2, 32, 8));
            Assert.AreEqual(new int2(64, 32), report.Size);
            Assert.AreEqual(new int2(22, 2), report.Regions[1].Min);
            Assert.AreEqual(new int2(32, 8), report.Regions[1].Size);
            Assert.AreEqual((256 + 256) / 2048f, report.Occupancy, 1e-6);
        }

        [Test]
        public void Report_FindsTheSpriteUnderAPoint()
        {
            var report = Report(64, 32, ("a", 2, 2, 16, 16), ("b", 22, 2, 32, 8));
            Assert.AreEqual("a", report.SpriteAt(new float2(10, 10)));
            Assert.AreEqual("b", report.SpriteAt(new float2(53.5f, 9.5f)));
            Assert.IsNull(report.SpriteAt(new float2(20, 2)));
            Assert.IsNull(report.SpriteAt(new float2(-1, -1)));
        }

        [TestCase("none", 1024, 1024, 4194304)]
        [TestCase("astc4x4", 1024, 1024, 1048576)]
        [TestCase("astc6x6", 1024, 1024, 467856)]
        [TestCase("astc8x8", 1024, 1024, 262144)]
        [TestCase("astc8x8", 9, 8, 32)]
        public void Bytes_AreThoseOfTheFormat(string format, int width, int height, long expected) =>
            Assert.AreEqual(expected, AtlasReport.Bytes(new int2(width, height), format));

        [Test]
        public void Bytes_OfAnUnknownFormat_AreRefused() =>
            Assert.Throws<FlintAssetException>(() => AtlasReport.Bytes(new int2(4, 4), "dxt9"));

        [Test]
        public void Advice_NamesEmptySpace_LargePages_AndCompressedPixelArt()
        {
            var fine = Report(32, 32, ("a", 0, 0, 32, 24));
            Assert.IsEmpty(fine.Advice("none"));
            StringAssert.Contains("empty", Report(256, 256, ("a", 0, 0, 16, 16)).Advice("none").Single());
            StringAssert.Contains("2048", Report(4096, 16, ("a", 0, 0, 4096, 16)).Advice("none").Single());
            StringAssert.Contains("pixel art", fine.Advice("astc6x6").Single());
        }

        [Test]
        public void Settings_WithoutAFile_AreTheCompilersDefaults()
        {
            var settings = AtlasSettings.Parse(null);
            Assert.AreEqual(16, settings.PixelsPerUnit);
            Assert.AreEqual(2, settings.Padding);
            Assert.AreEqual(4096, settings.MaxSize);
            Assert.AreEqual("none", settings.MobileCompression);
        }

        [Test]
        public void Settings_KeepWhatStudioDoesNotEdit()
        {
            var settings = AtlasSettings.Parse("{ \"padding\": 4, \"sprites\": [{ \"name\": \"a\", \"pivot\": [0.5, 0] }] }");
            Assert.AreEqual(4, settings.Padding);
            settings.MaxSize = 1024;
            settings.MobileCompression = "astc6x6";
            var again = AtlasSettings.Parse(settings.ToJson());
            Assert.AreEqual(4, again.Padding);
            Assert.AreEqual(1024, again.MaxSize);
            Assert.AreEqual("astc6x6", again.MobileCompression);
            StringAssert.Contains("\"pivot\": [0.5, 0]", settings.ToJson());
        }

        [TestCase("{ \"padding\": -1 }")]
        [TestCase("{ \"maxSize\": 0 }")]
        [TestCase("{ \"pixelsPerUnit\": 0 }")]
        [TestCase("{ \"mobileCompression\": \"dxt9\" }")]
        [TestCase("{ \"padding\": \"two\" }")]
        [TestCase("[1]")]
        [TestCase("{ broken")]
        public void Settings_ThatTheCompilerWouldRefuse_AreRefused(string json) =>
            Assert.Throws<FlintAssetException>(() => AtlasSettings.Parse(json));

        [Test]
        public void Apply_WritesTheFile_AndPutsTheOldOneBackWhenTheBuildRefusesIt()
        {
            var folder = Path.Combine("Temp", "FlintAtlasApply.atlas");
            var file = Path.Combine(folder, "atlas.json");
            Directory.CreateDirectory(folder);
            File.Delete(file);
            try
            {
                var settings = AtlasSettings.Parse(null);
                settings.MaxSize = 8;
                FlintAssetException Refuse() => throw new FlintAssetException("do not fit");
                Assert.Throws<FlintAssetException>(() => settings.Apply(folder, () => Refuse()));
                Assert.IsFalse(File.Exists(file), "there was no file before");

                var built = 0;
                settings.MaxSize = 256;
                settings.Apply(folder, () => built++);
                Assert.AreEqual(1, built);
                var accepted = File.ReadAllText(file);
                Assert.AreEqual(256, AtlasSettings.Load(folder).MaxSize);

                settings.MaxSize = 8;
                var attempts = 0;
                Assert.Throws<FlintAssetException>(() => settings.Apply(folder, () =>
                {
                    if (attempts++ == 0) Refuse();
                }));
                Assert.AreEqual(accepted, File.ReadAllText(file));
                Assert.AreEqual(2, attempts, "built again from the restored file");
            }
            finally
            {
                Directory.Delete(folder, true);
            }
        }

        [Test]
        public void Settings_RefuseBadValuesWhenSet()
        {
            var settings = AtlasSettings.Parse(null);
            Assert.Throws<FlintAssetException>(() => settings.PixelsPerUnit = float.NaN);
            Assert.Throws<FlintAssetException>(() => settings.Padding = -1);
            Assert.Throws<FlintAssetException>(() => settings.MaxSize = 0);
            Assert.Throws<FlintAssetException>(() => settings.MobileCompression = null);
            Assert.AreEqual(2, settings.Padding);
        }
    }
}
