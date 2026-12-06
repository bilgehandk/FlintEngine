using System;
using NUnit.Framework;
using Unity.Mathematics;

namespace Flint.Core.Tests
{
    public sealed class ContentClipFontTests
    {
        private const string Clips = @"{ ""format"": ""flint.animations"", ""version"": 1, ""clips"": [
            { ""name"": ""flame"", ""loop"": true, ""fps"": 10, ""frames"": [""a"", ""b"", { ""sprite"": ""a"", ""duration"": 0.5 }] },
            { ""name"": ""pop"", ""frames"": [{ ""sprite"": ""b"", ""duration"": 0.25 }] }
        ] }";

        private const string Font = @"{ ""format"": ""flint.font"", ""version"": 1, ""sheet"": ""digits"",
            ""characters"": [""01234"", ""56789""], ""advance"": 0.75 }";

        private static SpriteLibrary Library()
        {
            var library = new SpriteLibrary();
            library.Add("a", new SpriteInfo { Size = 1 });
            library.Add("b", new SpriteInfo { Size = 1 });
            return library;
        }

        [Test]
        public void Animations_CompileAndLoad()
        {
            var asset = AnimationAsset.Load(AnimationJson.Compile(Clips));
            Assert.AreEqual(2, asset.Clips.Count);
            Assert.AreEqual("flame", asset.Clips[0].Name);
            Assert.IsTrue(asset.Clips[0].Loop);
            Assert.IsFalse(asset.Clips[1].Loop, "clips play once unless they say otherwise");
            Assert.AreEqual("b", asset.Clips[0].Frames[1].Sprite);
            Assert.AreEqual(0.1f, asset.Clips[0].Frames[1].Duration, 1e-6f);
            Assert.AreEqual(0.5f, asset.Clips[0].Frames[2].Duration);
            CollectionAssert.AreEqual(asset.ToBytes(), AnimationJson.Compile(Clips), "the format is canonical");
        }

        [Test]
        public void Animations_AddToALibrary_ResolvingSpriteNames()
        {
            using var sprites = Library();
            using var animations = new AnimationLibrary();
            animations.Add(AnimationAsset.Load(AnimationJson.Compile(Clips)), sprites);
            var flame = animations.Find("flame");
            Assert.AreEqual(0.7f, animations.Table.Length(flame), 1e-6f);
            Assert.IsTrue(animations.Table.View().TrySample(flame, 0.15f, out var sprite));
            Assert.AreEqual(sprites.Find("b"), sprite);
            Assert.IsTrue(animations.TryFind("pop", out _));
            Assert.IsFalse(animations.TryFind("nothing", out _));
            Assert.IsFalse(animations.TryFind(null, out _));
            Assert.Throws<FlintAssetException>(() => animations.Find("nothing"));
        }

        [Test]
        public void Animations_AddingFails_BeforeAnythingIsAdded()
        {
            using var sprites = Library();
            using var animations = new AnimationLibrary();
            var missing = new AnimationAsset(new[]
            {
                new AnimationClipData("good", false, new[] { new AnimationFrameData("a", 1) }),
                new AnimationClipData("bad", false, new[] { new AnimationFrameData("zzz", 1) }),
            });
            Assert.Throws<FlintAssetException>(() => animations.Add(missing, sprites));
            Assert.AreEqual(0, animations.Table.Count);
            var one = new AnimationAsset(new[] { missing.Clips[0] });
            animations.Add(one, sprites);
            Assert.Throws<FlintAssetException>(() => animations.Add(one, sprites), "the name is taken");
            Assert.AreEqual(1, animations.Table.Count);
            Assert.Throws<ArgumentNullException>(() => animations.Add(null, sprites));
            Assert.Throws<ArgumentNullException>(() => animations.Add(one, null));
        }

        [TestCase(@"""clips"": [ { ""frames"": [""a""] } ]", "name")]
        [TestCase(@"""clips"": [ { ""name"": ""x"", ""frames"": [] } ]", "frame")]
        [TestCase(@"""clips"": [ { ""name"": ""x"", ""frames"": [""a""] } ]", "duration")]
        [TestCase(@"""clips"": [ { ""name"": ""x"", ""fps"": 0, ""frames"": [""a""] } ]", "fps")]
        [TestCase(@"""clips"": [ { ""name"": ""x"", ""fps"": 5, ""speed"": 1, ""frames"": [""a""] } ]", "speed")]
        [TestCase(@"""clips"": [ { ""name"": ""x"", ""fps"": 5, ""frames"": [""a""] }, { ""name"": ""x"", ""fps"": 5, ""frames"": [""a""] } ]", "twice")]
        [TestCase(@"""clips"": [ { ""name"": ""x"", ""frames"": [{ ""sprite"": ""a"", ""duration"": -1 }] } ]", "duration")]
        [TestCase(@"""clips"": [ { ""name"": ""x"", ""loop"": 1, ""fps"": 5, ""frames"": [""a""] } ]", "loop")]
        [TestCase(@"""clips"": 3", "clips")]
        public void Animations_CompileErrors_NameTheProblem(string body, string mentions)
        {
            var error = Assert.Throws<FlintAssetException>(() =>
                AnimationJson.Compile(@"{ ""format"": ""flint.animations"", ""version"": 1, " + body + " }"));
            StringAssert.Contains(mentions, error.Message);
        }

        [Test]
        public void Font_CompilesAndLoads()
        {
            var asset = FontAsset.Load(FontJson.Compile(Font));
            Assert.AreEqual("digits", asset.Sheet);
            CollectionAssert.AreEqual(new[] { "01234", "56789" }, asset.Rows);
            Assert.AreEqual(0.75f, asset.Advance);
            Assert.AreEqual(1, asset.LineHeight);
            CollectionAssert.AreEqual(asset.ToBytes(), FontJson.Compile(Font));
        }

        [TestCase(@"""characters"": [""0""]", "sheet")]
        [TestCase(@"""sheet"": ""s""", "characters")]
        [TestCase(@"""sheet"": ""s"", ""characters"": [""00""]", "twice")]
        [TestCase(@"""sheet"": ""s"", ""characters"": [""0""], ""advance"": ""x""", "advance")]
        [TestCase(@"""sheet"": ""s"", ""characters"": [""0""], ""size"": 3", "size")]
        public void Font_CompileErrors_NameTheProblem(string body, string mentions)
        {
            var error = Assert.Throws<FlintAssetException>(() =>
                FontJson.Compile(@"{ ""format"": ""flint.font"", ""version"": 1, " + body + " }"));
            StringAssert.Contains(mentions, error.Message);
        }

        [Test]
        public void Compilers_CheckFormatAndVersion()
        {
            Assert.Throws<FlintAssetException>(() => AnimationJson.Compile(Font));
            Assert.Throws<FlintAssetException>(() => FontJson.Compile(Clips));
            Assert.Throws<FlintAssetException>(() => FontJson.Compile(Font.Replace(@"""version"": 1", @"""version"": 2")));
            Assert.Throws<ArgumentNullException>(() => AnimationJson.Compile(null));
            Assert.Throws<ArgumentNullException>(() => FontJson.Compile(null));
            Assert.Throws<ArgumentNullException>(() => AnimationAsset.Load(null));
            Assert.Throws<ArgumentNullException>(() => FontAsset.Load(null));
        }

        // Every damaged file is rejected with the content exception, never with another one.
        [Test]
        public void DamagedFiles_AreRejected()
        {
            var random = new FlintRandom(77);
            var animation = AnimationJson.Compile(Clips);
            var font = FontJson.Compile(Font);
            Assert.Throws<FlintAssetException>(() => FontAsset.Load(animation), "the wrong kind");
            for (var n = 0; n < 4000; n++)
            {
                var isFont = n % 2 == 0;
                var file = (byte[])(isFont ? font : animation).Clone();
                for (var k = 0; k <= n % 3; k++)
                    file[random.NextInt(ContentFormat.HeaderSize, file.Length)] = (byte)random.NextInt(0, 256);
                ContentFormat.Seal(file);
                try
                {
                    if (isFont) FontAsset.Load(file);
                    else AnimationAsset.Load(file);
                }
                catch (FlintAssetException)
                {
                }
            }
        }
    }
}
