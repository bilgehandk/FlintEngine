using System;
using Flint.TestSupport;
using NUnit.Framework;
using Unity.Mathematics;

namespace Flint.Core.Tests
{
    public sealed unsafe class TileMapAssetTests
    {
        // Two kinds on a 4 x 3 map whose lower left tile starts at (-2, 1); tiles are two units wide.
        private const string Json = @"{ ""format"": ""flint.tilemap"", ""version"": 1, ""tileSize"": 2, ""origin"": [-2, 1], ""layer"": -5,
            ""tiles"": [ { ""sprite"": ""wall"", ""solid"": true }, { ""sprite"": ""grass"" } ],
            ""rows"": [ ""0..0"", "".11."", ""0000"" ] }";

        private static TileMapAsset Asset() => TileMapAsset.Load(TileMapJson.Compile(Json));

        private static SpriteLibrary Library()
        {
            var library = new SpriteLibrary();
            library.Add("wall", new SpriteInfo { Uv = new float4(0, 0, 0.5f, 1), Size = 1, Pivot = 0.5f });
            library.Add("grass", new SpriteInfo { Uv = new float4(0.5f, 0, 1, 1), Size = new float2(4, 2), Pivot = 0 });
            return library;
        }

        [Test]
        public void Compile_ReadsRowsFromTheTop()
        {
            var asset = Asset();
            Assert.AreEqual(new int2(4, 3), asset.Size);
            Assert.AreEqual(2, asset.TileSize);
            Assert.AreEqual(new float2(-2, 1), asset.Origin);
            Assert.AreEqual((short)-5, asset.Layer);
            Assert.AreEqual("wall", asset.Kinds[0].Sprite);
            Assert.IsTrue(asset.Kinds[0].Solid);
            Assert.IsFalse(asset.Kinds[1].Solid);
            Assert.AreEqual(0, asset.KindAt(new int2(0, 0)), "the last row is the bottom");
            Assert.AreEqual(0, asset.KindAt(new int2(3, 2)));
            Assert.AreEqual(-1, asset.KindAt(new int2(1, 2)));
            Assert.AreEqual(1, asset.KindAt(new int2(1, 1)));
            Assert.AreEqual(-1, asset.KindAt(new int2(-1, 0)));
            Assert.AreEqual(-1, asset.KindAt(new int2(4, 0)));
            CollectionAssert.AreEqual(TileMapJson.Compile(Json), asset.ToBytes(), "the format is canonical");
        }

        [Test]
        public void Compile_DefaultsAndAnEmptyMap()
        {
            var asset = TileMapAsset.Load(TileMapJson.Compile(@"{ ""format"": ""flint.tilemap"", ""version"": 1, ""tiles"": [], ""rows"": [] }"));
            Assert.AreEqual(int2.zero, asset.Size);
            Assert.AreEqual(1, asset.TileSize);
            Assert.AreEqual(float2.zero, asset.Origin);
            Assert.AreEqual((short)-100, asset.Layer);
        }

        [TestCase(@"""rows"": [""0""]", "tiles")]
        [TestCase(@"""tiles"": []", "rows")]
        [TestCase(@"""tiles"": [], ""rows"": [""0""]", "kind")]
        [TestCase(@"""tiles"": [{ ""sprite"": ""a"" }], ""rows"": [""00"", ""0""]", "length")]
        [TestCase(@"""tiles"": [{ ""sprite"": ""a"" }], ""rows"": [""#""]", "kind")]
        [TestCase(@"""tiles"": [{ ""sprite"": """" }], ""rows"": []", "sprite")]
        [TestCase(@"""tiles"": [{ ""sprite"": ""a"", ""hard"": 1 }], ""rows"": []", "hard")]
        [TestCase(@"""tileSize"": 0, ""tiles"": [], ""rows"": []", "tileSize")]
        [TestCase(@"""origin"": [1], ""tiles"": [], ""rows"": []", "origin")]
        [TestCase(@"""layer"": 99999, ""tiles"": [], ""rows"": []", "layer")]
        [TestCase(@"""tiles"": [], ""rows"": [""""]", "empty")]
        public void Compile_Errors_NameTheProblem(string body, string mentions)
        {
            var error = Assert.Throws<FlintAssetException>(() =>
                TileMapJson.Compile(@"{ ""format"": ""flint.tilemap"", ""version"": 1, " + body + " }"));
            StringAssert.Contains(mentions, error.Message);
        }

        [Test]
        public void DamagedFiles_AreRejected()
        {
            var random = new FlintRandom(91);
            var good = TileMapJson.Compile(Json);
            for (var n = 0; n < 4000; n++)
            {
                var file = (byte[])good.Clone();
                for (var k = 0; k <= n % 3; k++)
                    file[random.NextInt(ContentFormat.HeaderSize, file.Length)] = (byte)random.NextInt(0, 256);
                ContentFormat.Seal(file);
                try
                {
                    TileMapAsset.Load(file);
                }
                catch (FlintAssetException)
                {
                }
            }

            Assert.Throws<ArgumentNullException>(() => TileMapAsset.Load(null));
            Assert.Throws<ArgumentNullException>(() => TileMapJson.Compile(null));
        }

        [Test]
        public void Level_BlocksWhereKindsAreSolid()
        {
            using var library = Library();
            using var level = TileLevel.Create(Asset(), library);
            var map = level.Collision;
            Assert.IsTrue(map.IsSolid(new int2(0, 0)));
            Assert.IsFalse(map.IsSolid(new int2(1, 1)), "grass");
            Assert.IsFalse(map.IsSolid(new int2(1, 2)), "empty");
            var center = new float2(1, 4);
            var hits = map.View().Move(ref center, 0.5f, new float2(0, -10));
            Assert.AreEqual(TileHits.Down, hits);
            Assert.AreEqual(3.5f, center.y, 1e-4f, "standing on the bottom row, whose top is at y 3");
        }

        [Test]
        public void Level_DrawsTheVisibleTiles_ScaledToTheirCell()
        {
            using var library = Library();
            using var level = TileLevel.Create(Asset(), library);
            using var stream = new SpriteStream(16);
            using var world = new World(1);
            var sprites = world.Register<Sprite2D>(1);
            var positions = world.Register<Position2D>(1);
            using var queue = new SpriteRenderQueue(16);
            var view = new Rect2D(new float2(-100), new float2(100));
            level.Draw(stream, view);
            Assert.AreEqual(8, stream.Count);
            queue.Prepare(sprites, positions, library.Table, view, stream);
            // The first quad is the lower left tile: it fills (-2,1)..(0,3) although its sprite is one unit with a centered pivot.
            Assert.AreEqual(new float2(-2, 1), queue.Vertices[0].Position.xy);
            Assert.AreEqual(new float2(0, 3), queue.Vertices[2].Position.xy);
            stream.Clear();
            // A view inside the second column of the middle row sees one grass tile, also filled exactly.
            level.Draw(stream, new Rect2D(new float2(0.5f, 3.5f), new float2(1.5f, 4.5f)));
            Assert.AreEqual(1, stream.Count);
            queue.Prepare(sprites, positions, library.Table, view, stream);
            Assert.AreEqual(new float2(0, 3), queue.Vertices[0].Position.xy);
            Assert.AreEqual(new float2(2, 5), queue.Vertices[2].Position.xy);
            stream.Clear();
            level.Draw(stream, new Rect2D(new float2(50), new float2(60)));
            level.Draw(stream, new Rect2D(new float2(-60), new float2(-50)));
            Assert.AreEqual(0, stream.Count);
            level.Draw(stream, new Rect2D(new float2(float.NaN), new float2(float.NaN)));
            Assert.AreEqual(0, stream.Count);
            level.Draw(stream, new Rect2D(new float2(-1e30f), new float2(1e30f)));
            Assert.AreEqual(8, stream.Count);
        }

        // Regression: tiles of two atlases drawn cell by cell switched the page again and again.
        [Test]
        public void Level_DrawsOneAtlasPageAfterAnother()
        {
            using var library = new SpriteLibrary();
            library.Add("a", new SpriteInfo { Size = 1, Page = 0 });
            library.Add("b", new SpriteInfo { Size = 1, Page = 1 });
            library.Add("c", new SpriteInfo { Size = 1, Page = 0 });
            var kinds = new[] { new TileKind("a", false), new TileKind("b", false), new TileKind("c", false) };
            var cells = new byte[] { 1, 2, 3, 2, 1, 2 };
            using var level = TileLevel.Create(new TileMapAsset(1, 0, 0, kinds, new int2(6, 1), cells), library);
            using var stream = new SpriteStream(8);
            using var world = new World(1);
            using var queue = new SpriteRenderQueue(8);
            level.Draw(stream, new Rect2D(-10, 10));
            queue.Prepare(world.Register<Sprite2D>(1), world.Register<Position2D>(1), library.Table, new Rect2D(-10, 10), stream);
            Assert.AreEqual(6, queue.QuadCount);
            Assert.AreEqual(2, queue.BatchCount);
        }

        [Test]
        public void Level_DrawingDoesNotAllocate()
        {
            using var library = Library();
            using var level = TileLevel.Create(Asset(), library);
            using var stream = new SpriteStream(64);
            Action frame = () =>
            {
                stream.Clear();
                level.Draw(stream, new Rect2D(new float2(-100), new float2(100)));
            };
            AllocAssert.Zero(frame);
            Assert.AreEqual(0, stream.GrowthCount);
        }

        [Test]
        public void Level_MissingSprite_AnEmptyMap_AndDisposal()
        {
            using var empty = new SpriteLibrary();
            Assert.Throws<FlintAssetException>(() => TileLevel.Create(Asset(), empty));
            Assert.Throws<ArgumentNullException>(() => TileLevel.Create(null, empty));
            Assert.Throws<ArgumentNullException>(() => TileLevel.Create(Asset(), null));
            var nothing = TileLevel.Create(TileMapAsset.Load(TileMapJson.Compile(
                @"{ ""format"": ""flint.tilemap"", ""version"": 1, ""tiles"": [], ""rows"": [] }")), empty);
            Assert.IsNull(nothing.Collision);
            using var stream = new SpriteStream(1);
            nothing.Draw(stream, new Rect2D(-1, 1));
            Assert.AreEqual(0, stream.Count);
            nothing.Dispose();
            nothing.Dispose();
            Assert.Throws<ObjectDisposedException>(() => nothing.Draw(stream, new Rect2D(-1, 1)));
        }
    }
}
