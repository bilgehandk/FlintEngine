using NUnit.Framework;

namespace Flint.Studio.Tests
{
    public sealed class PanelLayoutTests
    {
        [Test]
        public void TheLayoutAsItComes_HasEveryPanelInItsPlace()
        {
            var layout = new PanelLayout();

            CollectionAssert.AreEqual(new[] { "Hierarchy" }, layout.In(PanelArea.Left));
            CollectionAssert.AreEqual(new[] { "Inspector", "Atlas", "Performance" }, layout.In(PanelArea.Right));
            CollectionAssert.AreEqual(new[] { "Assets", "Animation", "Console" }, layout.In(PanelArea.Bottom));
            Assert.AreEqual(PanelArea.Bottom, layout.AreaOf("Console"));
        }

        [Test]
        public void APanel_MovesToAnotherPlace_AtAPositionOrTheEnd()
        {
            var layout = new PanelLayout();

            Assert.IsTrue(layout.Move("Console", PanelArea.Left, 0));
            Assert.IsTrue(layout.Move("Atlas", PanelArea.Left));

            CollectionAssert.AreEqual(new[] { "Console", "Hierarchy", "Atlas" }, layout.In(PanelArea.Left));
            CollectionAssert.AreEqual(new[] { "Inspector", "Performance" }, layout.In(PanelArea.Right));
            Assert.AreEqual(PanelArea.Left, layout.AreaOf("Console"));
        }

        [Test]
        public void APanel_MovesInItsOwnRow()
        {
            var layout = new PanelLayout();

            Assert.IsTrue(layout.Move("Assets", PanelArea.Bottom, 3));
            CollectionAssert.AreEqual(new[] { "Animation", "Console", "Assets" }, layout.In(PanelArea.Bottom));
            Assert.IsTrue(layout.Move("Assets", PanelArea.Bottom, 0));
            CollectionAssert.AreEqual(new[] { "Assets", "Animation", "Console" }, layout.In(PanelArea.Bottom));
            Assert.IsFalse(layout.Move("Assets", PanelArea.Bottom, 0), "nothing changes");
            Assert.IsFalse(layout.Move("Assets", PanelArea.Bottom, 1), "before the one that follows it is where it is");
        }

        [Test]
        public void ALayout_IsWrittenAndRead()
        {
            var layout = new PanelLayout();
            layout.Move("Hierarchy", PanelArea.Right);

            var read = PanelLayout.Read(layout.Write());

            CollectionAssert.IsEmpty(read.In(PanelArea.Left));
            CollectionAssert.AreEqual(new[] { "Inspector", "Atlas", "Performance", "Hierarchy" }, read.In(PanelArea.Right));
        }

        [TestCase(null)]
        [TestCase("")]
        [TestCase("nonsense")]
        public void WhatCannotBeRead_GivesTheLayoutAsItComes(string text)
        {
            Assert.AreEqual(new PanelLayout().Write(), PanelLayout.Read(text).Write());
        }

        // A layout kept by an older or a newer version of the Studio.
        [Test]
        public void UnknownAndDoubledPanels_AreDropped_AndMissingOnesPutBack()
        {
            var read = PanelLayout.Read("Left:Console,Plotter,Console;Right:;Bottom:Assets;Top:Atlas");

            CollectionAssert.AreEqual(new[] { "Console", "Hierarchy" }, read.In(PanelArea.Left));
            CollectionAssert.AreEqual(new[] { "Inspector", "Atlas", "Performance" }, read.In(PanelArea.Right));
            CollectionAssert.AreEqual(new[] { "Assets", "Animation" }, read.In(PanelArea.Bottom));
        }
    }
}
