using System;
using NUnit.Framework;

namespace Flint.Core.Tests
{
    public sealed class EdgeTests
    {
        [Test]
        public void AContactPairIsTheSame_WhicheverWayRoundItWasMade()
        {
            using var world = new World(4);
            var a = world.CreateEntity();
            var b = world.CreateEntity();
            var one = new ContactPair(a, b);

            Assert.IsTrue(one.Equals(new ContactPair(b, a)));
            Assert.IsTrue(one.Equals((object)new ContactPair(b, a)));
            Assert.IsFalse(one.Equals("pair"));
            Assert.AreEqual(one.GetHashCode(), new ContactPair(b, a).GetHashCode());
            Assert.IsFalse(one.Equals(new ContactPair(a, a)));
        }

        [Test]
        public void ASaveThatNamesAValueTwice_IsDamaged()
        {
            var bytes = ContentFormat.Pack(ContentFormat.SaveKind, writer =>
            {
                writer.Int32(0);
                writer.Int32(2);
                for (var i = 0; i < 2; i++)
                {
                    writer.String("a");
                    writer.Int32(1);
                    writer.Int32(i);
                }
            });

            StringAssert.Contains("no key of its own", Assert.Throws<FlintAssetException>(() => SaveData.Load(bytes)).Message);
        }

        // A file whose checksum is right but whose values the type itself refuses.
        [Test]
        public void AFontWithoutCharacters_IsRefusedWhenLoaded()
        {
            var bytes = ContentFormat.Pack(ContentFormat.FontKind, writer =>
            {
                writer.String("sheet");
                writer.Single(1);
                writer.Single(1);
                writer.Int32(0);
            });

            Assert.Throws<FlintAssetException>(() => FontAsset.Load(bytes));
        }

        [Test]
        public void ATileMapThatIsTooLarge_IsRefused() =>
            Assert.Throws<FlintAssetException>(() => TileMapJson.Compile(
                @"{ ""format"": ""flint.tilemap"", ""version"": 1, ""tileSize"": -1, ""tiles"": [], ""rows"": [ ""."" ] }"));
    }
}
