using Flint.TestSupport;
using NUnit.Framework;
using Unity.Mathematics;

namespace Flint.Core.Tests
{
    public sealed class UiRectTests
    {
        // A parent of 200 x 100 design pixels drawn two world units to the pixel, away from the origin.
        private static readonly Rect2D Parent = new Rect2D(new float2(10, 20), new float2(410, 220));

        private static void AssertRect(float2 min, float2 max, Rect2D actual)
        {
            Assert.AreEqual(min.x, actual.Min.x, 1e-4f, "left");
            Assert.AreEqual(min.y, actual.Min.y, 1e-4f, "bottom");
            Assert.AreEqual(max.x, actual.Max.x, 1e-4f, "right");
            Assert.AreEqual(max.y, actual.Max.y, 1e-4f, "top");
        }

        [Test]
        public void AFixedRect_HangsOnItsAnchorByItsPivot()
        {
            // Upper right corner, 5 pixels in, 40 x 10.
            var rect = new UiRect { AnchorMin = 1, AnchorMax = 1, Pivot = 1, Position = -5, Size = new float2(40, 10) };
            AssertRect(new float2(320, 190), new float2(400, 210), rect.Resolve(Parent, 2));
        }

        [Test]
        public void AStretchedRect_FollowsItsParent_LessItsMargins()
        {
            var rect = UiRect.Stretch;
            AssertRect(Parent.Min, Parent.Max, rect.Resolve(Parent, 2));
            rect.Size = -20;
            AssertRect(Parent.Min + 20, Parent.Max - 20, rect.Resolve(Parent, 2));
        }

        [Test]
        public void Scalers_FollowTheThreeScreenMatchModes()
        {
            var screen = new float2(2000, 500);
            var scaler = new UiScaler { Reference = new float2(1000, 1000), Mode = UiScaleMode.Expand };
            Assert.AreEqual(0.5f, scaler.Factor(screen), 1e-5f);
            scaler.Mode = UiScaleMode.Shrink;
            Assert.AreEqual(2, scaler.Factor(screen), 1e-5f);
            scaler.Mode = UiScaleMode.MatchWidthOrHeight;
            scaler.Match = 0.5f;
            Assert.AreEqual(1, scaler.Factor(screen), 1e-5f, "twice as wide and half as high even out");
            scaler.Match = 0;
            Assert.AreEqual(2, scaler.Factor(screen), 1e-5f);
            scaler = new UiScaler { Mode = UiScaleMode.ConstantPixelSize, ConstantFactor = 3 };
            Assert.AreEqual(3, scaler.Factor(screen), 1e-5f);
        }

        [Test]
        public void TheUnit_IsTheWorldLengthOfOneDesignPixel()
        {
            var scaler = new UiScaler { Mode = UiScaleMode.MatchWidthOrHeight, Reference = new float2(800, 600), Match = 1 };
            // A screen of 1600 x 1200 shows 12 world units: a design pixel covers two screen pixels, 0.02 units.
            Assert.AreEqual(0.02f, scaler.Unit(new float2(1600, 1200), 12), 1e-6f);
            // A screen of no size, as a minimized window has, draws nothing rather than something infinite.
            Assert.AreEqual(0, scaler.Unit(0, 12));
        }

        [Test]
        public void ResolvingAndScaling_AllocateNothing()
        {
            var scaler = new UiScaler { Mode = UiScaleMode.MatchWidthOrHeight, Reference = 800, Match = 0.5f };
            var rect = UiRect.Stretch;
            var sum = 0f;
            AllocAssert.Zero(() => sum += rect.Resolve(Parent, scaler.Unit(new float2(1200, 900), 10)).Max.x, 100);
        }
    }
}
