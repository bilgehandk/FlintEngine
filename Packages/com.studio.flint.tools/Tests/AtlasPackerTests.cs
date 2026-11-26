using System.Linq;
using Flint.Core;
using NUnit.Framework;
using Unity.Mathematics;

namespace Flint.Tools.Tests
{
    public sealed class AtlasPackerTests
    {
        private static void AssertValid(int2[] sizes, int padding, int2 atlas, int2[] positions, string message = "")
        {
            Assert.AreEqual(sizes.Length, positions.Length, message);
            Assert.IsTrue(math.ispow2(atlas.x) && math.ispow2(atlas.y), message + atlas);
            for (var i = 0; i < sizes.Length; i++)
            {
                var min = positions[i] - padding;
                var max = positions[i] + sizes[i] + padding;
                Assert.IsTrue(math.all(min >= 0) && math.all(max <= atlas), $"{message} rect {i} leaves the atlas");
                for (var j = 0; j < i; j++)
                {
                    var otherMin = positions[j] - padding;
                    var otherMax = positions[j] + sizes[j] + padding;
                    Assert.IsFalse(math.all(min < otherMax & otherMin < max), $"{message} rects {i} and {j} overlap");
                }
            }
        }

        [Test]
        public void Packer_FourEqualSquares_FillTheSmallestAtlas()
        {
            var sizes = Enumerable.Repeat(new int2(32, 32), 4).ToArray();
            Assert.IsTrue(AtlasPacker.TryPack(sizes, 0, 4096, out var atlas, out var positions));
            Assert.AreEqual(new int2(64, 64), atlas);
            AssertValid(sizes, 0, atlas, positions);
        }

        [Test]
        public void Packer_Padding_IsKeptAroundEveryRectangle()
        {
            var sizes = Enumerable.Repeat(new int2(32, 32), 4).ToArray();
            Assert.IsTrue(AtlasPacker.TryPack(sizes, 2, 4096, out var atlas, out var positions));
            // Padded squares are 36 px: one row of four needs 144 px and 128 x 64 holds only three, so 128 x 128.
            Assert.AreEqual(new int2(128, 128), atlas);
            AssertValid(sizes, 2, atlas, positions);
        }

        [Test]
        public void Packer_RandomSets_NeverOverlap([Values(1, 2, 3, 4, 5, 6, 7, 8)] int seed)
        {
            var random = new FlintRandom((ulong)seed);
            var sizes = Enumerable.Range(0, random.NextInt(1, 80))
                .Select(_ => new int2(random.NextInt(1, 70), random.NextInt(1, 70))).ToArray();
            var padding = random.NextInt(0, 4);
            Assert.IsTrue(AtlasPacker.TryPack(sizes, padding, 2048, out var atlas, out var positions), $"seed {seed}");
            AssertValid(sizes, padding, atlas, positions, $"seed {seed}: ");

            // Not wasteful: at least half of the smallest power of two that could hold the area.
            var area = sizes.Sum(s => (long)(s.x + 2 * padding) * (s.y + 2 * padding));
            Assert.LessOrEqual((long)atlas.x * atlas.y, 4 * math.max(area, 256), $"seed {seed}: {atlas} for {area} pixels");

            Assert.IsTrue(AtlasPacker.TryPack(sizes, padding, 2048, out var again, out var samePositions));
            Assert.AreEqual(atlas, again);
            CollectionAssert.AreEqual(positions, samePositions, "deterministic");
        }

        [Test]
        public void Packer_TooLarge_ReturnsFalse()
        {
            Assert.IsFalse(AtlasPacker.TryPack(new[] { new int2(65, 1) }, 0, 64, out _, out _));
            Assert.IsFalse(AtlasPacker.TryPack(new[] { new int2(63, 63) }, 1, 64, out _, out _));
            Assert.IsFalse(AtlasPacker.TryPack(Enumerable.Repeat(new int2(40, 40), 2).ToArray(), 0, 64, out _, out _));
            Assert.IsTrue(AtlasPacker.TryPack(new[] { new int2(62, 62) }, 1, 64, out _, out _));
        }

        [Test]
        public void Packer_Nothing_NeedsTheMinimumAtlas()
        {
            Assert.IsTrue(AtlasPacker.TryPack(new int2[0], 2, 4096, out var atlas, out var positions));
            Assert.AreEqual(new int2(16, 16), atlas);
            Assert.IsEmpty(positions);
        }

        [Test]
        public void Packer_RejectsInvalidArguments()
        {
            Assert.Throws<System.ArgumentException>(() => AtlasPacker.TryPack(new[] { new int2(0, 1) }, 0, 64, out _, out _));
            Assert.Throws<System.ArgumentException>(() => AtlasPacker.TryPack(new[] { new int2(1, 1) }, -1, 64, out _, out _));
            Assert.Throws<System.ArgumentException>(() => AtlasPacker.TryPack(new[] { new int2(1, 1) }, 0, 0, out _, out _));
        }
    }
}
