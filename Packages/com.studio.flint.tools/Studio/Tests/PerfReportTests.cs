using System;
using System.Linq;
using Flint.Core;
using NUnit.Framework;
using Unity.Mathematics;

namespace Flint.Studio.Tests
{
    public sealed class PerfReportTests
    {
        private static PerfLine Line(SceneLoad load, PerfProfile profile, string label) =>
            PerfReport.Judge(load, profile).Single(l => l.Label == label);

        [Test]
        public void Profiles_CarryTheBudgetsOfTheBrief()
        {
            Assert.AreEqual(10000, PerfProfile.Phone.Sprites);
            Assert.AreEqual(50000, PerfProfile.Desktop.Sprites);
            Assert.AreEqual(10, PerfProfile.Phone.DrawCalls);
            Assert.AreEqual(10, PerfProfile.Desktop.DrawCalls);
            Assert.AreSame(PerfProfile.Phone, PerfProfile.For(ScreenKind.Phone));
            Assert.AreSame(PerfProfile.Phone, PerfProfile.For(ScreenKind.Tablet));
            Assert.AreSame(PerfProfile.Desktop, PerfProfile.For(ScreenKind.Desktop));
        }

        [Test]
        public void AnEmptyScene_IsFineEverywhere()
        {
            var lines = PerfReport.Judge(default, PerfProfile.Phone);
            CollectionAssert.AreEqual(new[] { "Sprites in view", "Draw calls", "Overdraw", "Texture memory", "Colliders" },
                lines.Select(l => l.Label).ToArray());
            Assert.IsTrue(lines.All(l => l.State == PerfState.Fine && l.Advice.Length == 0));
        }

        [TestCase(8000, PerfState.Fine)]
        [TestCase(8001, PerfState.Close)]
        [TestCase(10000, PerfState.Close)]
        [TestCase(10001, PerfState.Over)]
        public void AValue_IsCloseAboveEightTenths_AndOverAboveTheBudget(int sprites, PerfState expected)
        {
            var line = Line(new SceneLoad { Sprites = sprites }, PerfProfile.Phone, "Sprites in view");
            Assert.AreEqual(expected, line.State);
            Assert.AreEqual(expected == PerfState.Fine, line.Advice.Length == 0);
        }

        [Test]
        public void Lines_ShowValueAndBudgetInReadableUnits()
        {
            var load = new SceneLoad { Sprites = 1500, DrawCalls = 3, Overdraw = 1.25f, TextureBytes = 3 * 1048576, Colliders = 7 };
            var lines = PerfReport.Judge(load, PerfProfile.Phone);
            CollectionAssert.AreEqual(new[] { "1500", "3", "1.25×", "3.0 MB", "7" }, lines.Select(l => l.Value).ToArray());
            CollectionAssert.AreEqual(new[] { "10000", "10", "2.50×", "64.0 MB", "2000" }, lines.Select(l => l.Budget).ToArray());
        }

        [Test]
        public void ThePhone_IsStricterThanTheDesktop()
        {
            var load = new SceneLoad { Sprites = 20000, Overdraw = 3, TextureBytes = 100L * 1048576, Colliders = 3000 };
            Assert.AreEqual(4, PerfReport.Judge(load, PerfProfile.Phone).Count(l => l.State == PerfState.Over));
            Assert.AreEqual(0, PerfReport.Judge(load, PerfProfile.Desktop).Count(l => l.State == PerfState.Over));
        }

        [Test]
        public void Overdraw_IsTheAreaOfTheQuadsInsideTheView_OverTheViewArea()
        {
            var view = new Rect2D(0, 10);
            Assert.AreEqual(0, PerfReport.Overdraw(Array.Empty<Rect2D>(), view));
            var quads = new[]
            {
                new Rect2D(0, 10), // the whole view
                new Rect2D(new float2(5, 0), new float2(25, 10)), // half of it inside
                new Rect2D(20, 30), // outside
            };
            Assert.AreEqual(1.5f, PerfReport.Overdraw(quads, view), 1e-6);
        }

        [Test]
        public void Overdraw_OfAnEmptyView_IsZero() => Assert.AreEqual(0, PerfReport.Overdraw(new[] { new Rect2D(0, 1) }, new Rect2D(2, 2)));
    }
}
