using System;
using System.Linq;
using Flint.Core;
using NUnit.Framework;
using Unity.Mathematics;

namespace Flint.Studio.Tests
{
    public sealed class DeviceScreenTests
    {
        [Test]
        public void Screens_CoverPhonesTabletsAndDesktop_WithUniqueNames()
        {
            var all = DeviceScreen.All;
            CollectionAssert.AllItemsAreUnique(all.Select(s => s.Id).ToArray());
            CollectionAssert.AllItemsAreUnique(all.Select(s => s.Title).ToArray());
            foreach (var kind in new[] { ScreenKind.Phone, ScreenKind.Tablet, ScreenKind.Desktop })
                Assert.IsTrue(all.Any(s => s.Kind == kind), kind.ToString());
            foreach (var screen in all)
            foreach (var landscape in new[] { false, true })
            {
                var safe = screen.SafeArea(landscape);
                Assert.IsTrue(math.all(safe.Min >= 0 & safe.Max <= 1 & safe.Min < safe.Max), screen.Id);
                Assert.IsTrue(math.all(screen.Pixels(landscape) > 0), screen.Id);
            }
        }

        [Test]
        public void Pixels_TurnWithTheDevice_ButDesktopScreensStayWide()
        {
            var phone = DeviceScreen.Find("iphone-16e");
            Assert.AreEqual(new int2(1170, 2532), phone.Pixels(false));
            Assert.AreEqual(new int2(2532, 1170), phone.Pixels(true));
            var desktop = DeviceScreen.Find("desktop-1080p");
            Assert.AreEqual(new int2(1920, 1080), desktop.Pixels(false));
            Assert.AreEqual(new int2(1920, 1080), desktop.Pixels(true));
            Assert.IsFalse(desktop.CanTurn);
            Assert.IsTrue(phone.CanTurn);
        }

        [Test]
        public void Find_AnUnknownScreen_IsNull() => Assert.IsNull(DeviceScreen.Find("nokia-3310"));

        [Test]
        public void View_HasTheCameraHeight_AndTheShapeOfTheScreen()
        {
            var view = DeviceScreen.Find("desktop-1080p").View(new float2(2, 3), 9, false);
            Assert.AreEqual(18, view.Max.y - view.Min.y, 1e-4);
            Assert.AreEqual(32, view.Max.x - view.Min.x, 1e-4);
            Assert.AreEqual(new float2(2, 3), (view.Min + view.Max) * 0.5f);
        }

        [Test]
        public void SafeView_OfAnUprightPhone_LosesTheNotchAndTheHomeBar()
        {
            // 47 and 34 points at three pixels each, of 2532.
            var phone = DeviceScreen.Find("iphone-16e");
            var view = phone.View(float2.zero, 10, false);
            var safe = phone.SafeView(float2.zero, 10, false);
            Assert.AreEqual(view.Max.y - 20 * 141f / 2532, safe.Max.y, 1e-4);
            Assert.AreEqual(view.Min.y + 20 * 102f / 2532, safe.Min.y, 1e-4);
            Assert.AreEqual(view.Min.x, safe.Min.x, 1e-4);
        }

        [Test]
        public void SafeView_OfATurnedPhone_LosesTheSides()
        {
            var phone = DeviceScreen.Find("iphone-16e");
            var view = phone.View(float2.zero, 10, true);
            var safe = phone.SafeView(float2.zero, 10, true);
            Assert.Greater(safe.Min.x, view.Min.x);
            Assert.Less(safe.Max.x, view.Max.x);
            Assert.AreEqual(view.Max.y, safe.Max.y, 1e-4);
            Assert.Greater(safe.Min.y, view.Min.y);
        }

        [TestCase(0)]
        [TestCase(-1)]
        [TestCase(float.NaN)]
        public void View_WithoutAPositiveHeight_IsRefused(float half) =>
            Assert.Throws<ArgumentOutOfRangeException>(() => DeviceScreen.All[0].View(float2.zero, half, false));
    }
}
