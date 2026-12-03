using System;
using Flint.TestSupport;
using NUnit.Framework;
using Unity.Mathematics;

namespace Flint.Core.Tests
{
    public sealed unsafe class UiTransitionTests
    {
        // A screen of 200 x 100 pixels showing 200 x 100 world units: one design pixel is one unit.
        private static readonly Rect2D View = new Rect2D(new float2(0, 0), new float2(200, 100));
        private static readonly float2 Pixels = new float2(200, 100);
        private static readonly float2 OnPlay = new float2(60, 20);
        private SpriteLibrary library;
        private BitmapFont font;
        private Ui ui;
        private UiScreen screen;
        private UiElementRef panel, play;

        [SetUp]
        public void SetUp()
        {
            library = new SpriteLibrary();
            library.Add("white", new SpriteInfo { Uv = new float4(0, 0, 1, 1), Size = 1, Pivot = 0.5f });
            library.Add("sheet", new SpriteInfo { Uv = new float4(0, 0, 1, 1), Size = new float2(10, 1), Pivot = 0 });
            font = BitmapFont.Create(new FontAsset("sheet", new[] { "ABCDEFGHI0" }), library, "ui");
            ui = new Ui(font, library, "white", 64);
            // A panel from (20, 0) to (100, 40) with one button, from (40, 10) to (80, 30), inside.
            var back = Node("Panel", UiNodeKind.Image, new float2(20, 0), new float2(80, 40), -1);
            back.Sprite = "white";
            var button = Node("Play", UiNodeKind.Button, new float2(20, 10), new float2(40, 20), 0);
            button.Sprite = "white";
            screen = new UiScreen(new[] { back, button },
                new UiScaler { Mode = UiScaleMode.MatchWidthOrHeight, Reference = Pixels, Match = 1 });
            panel = screen.Element("Panel");
            play = screen.Element("Play");
        }

        [TearDown]
        public void TearDown()
        {
            ui.Dispose();
            font.Dispose();
            library.Dispose();
        }

        private static UiNode Node(string name, UiNodeKind kind, float2 at, float2 size, int parent)
        {
            var node = UiNode.Create(name, kind);
            node.Rect = new UiRect { Position = at, Size = size };
            node.Parent = parent;
            return node;
        }

        private void Frame(float step = 0.1f, InputState input = default)
        {
            ui.Begin(View, View, input);
            screen.Draw(ui, Pixels, step);
            ui.End();
        }

        private static InputState Tap(float2 at) => new InputState
        {
            Pointer = at / Pixels, Pressed = RawInput.Bit(InputButton.Pointer), Released = RawInput.Bit(InputButton.Pointer),
        };

        private int Drawn => ui.Stream.Count;
        private float2 At(int sprite) => ui.Stream.Items->Ptr[sprite].Position;
        private float2 Size(int sprite) => ui.Stream.Items->Ptr[sprite].Sprite.Scale;
        private uint Alpha(int sprite) => ui.Stream.Items->Ptr[sprite].Sprite.Color >> 24;

        [Test]
        public void Hide_FadesOut_ThenIsNotActive()
        {
            panel.Hide(UiTransition.Fade, 0.4f);
            Assert.IsTrue(panel.Active);
            Assert.IsTrue(panel.IsTransitioning);
            Frame();
            Assert.AreEqual(2, Drawn);
            var early = Alpha(0);
            Assert.Less(early, 255u);
            Assert.AreEqual(early, Alpha(1), "the children fade with it");
            Frame();
            Assert.Less(Alpha(0), early);
            Frame();
            Frame(0.11f);
            Assert.AreEqual(0, Drawn);
            Assert.IsFalse(panel.Active);
            Assert.IsFalse(panel.IsTransitioning);
            Assert.IsTrue(play.Active, "only what was hidden changes");
        }

        [Test]
        public void Show_StartsUnseen_AndEndsAsDesigned()
        {
            panel.Active = false;
            panel.Show(UiTransition.Fade, 0.2f);
            Assert.IsTrue(panel.Active);
            Frame(0);
            Assert.AreEqual(0u, Alpha(0));
            Frame();
            Assert.Greater(Alpha(0), 0u);
            Assert.Less(Alpha(0), 255u);
            Frame();
            Assert.AreEqual(255u, Alpha(0));
            Assert.IsFalse(panel.IsTransitioning);
        }

        [TestCase(UiTransition.SlideFromLeft, -1, 0)]
        [TestCase(UiTransition.SlideFromRight, 1, 0)]
        [TestCase(UiTransition.SlideFromTop, 0, 1)]
        [TestCase(UiTransition.SlideFromBottom, 0, -1)]
        public void Slide_ComesFromBeyondThatEdge_AtFullStrength(UiTransition how, int x, int y)
        {
            Frame();
            var home = At(0);
            panel.Active = false;
            panel.Show(how, 1);
            Frame(0);
            var rect = new Rect2D(At(0) - Size(0) * 0.5f, At(0) + Size(0) * 0.5f);
            if (x < 0) Assert.AreEqual(View.Min.x, rect.Max.x, 1e-3f);
            if (x > 0) Assert.AreEqual(View.Max.x, rect.Min.x, 1e-3f);
            if (y < 0) Assert.AreEqual(View.Min.y, rect.Max.y, 1e-3f);
            if (y > 0) Assert.AreEqual(View.Max.y, rect.Min.y, 1e-3f);
            Assert.AreEqual(255u, Alpha(0));
            Assert.AreEqual(home, (panel.Rect.Min + panel.Rect.Max) * 0.5f, "the layout does not move");
            Frame(2);
            Assert.AreEqual(home, At(0));
        }

        [Test]
        public void Pop_GrowsAroundItsMiddle()
        {
            Frame();
            float2 middle = At(0), size = Size(0), child = At(1);
            panel.Active = false;
            panel.Show(UiTransition.Pop, 1);
            Frame(0);
            Assert.AreEqual(middle, At(0));
            Assert.AreEqual(size.x * 0.6f, Size(0).x, 1e-3f);
            Assert.AreEqual(middle.x + (child.x - middle.x) * 0.6f, At(1).x, 1e-3f);
            Frame(2);
            Assert.AreEqual(size, Size(0));
        }

        [Test]
        public void WhatMoves_BlocksThePointer_ButCannotBeClicked()
        {
            panel.Active = false;
            panel.Show(UiTransition.Fade, 1);
            Frame(0.1f, Tap(OnPlay));
            Assert.IsFalse(play.Clicked);
            Frame(2);
            Frame(0.1f, Tap(OnPlay));
            Assert.IsTrue(play.Clicked);
            play.Hide(UiTransition.Pop, 1);
            Frame(0.1f, Tap(OnPlay));
            Assert.IsFalse(play.Clicked);
            Assert.IsTrue(ui.PointerOverUi || panel.Active);
        }

        [Test]
        public void ATransition_ReversedHalfway_GoesBackFromThere()
        {
            panel.Hide(UiTransition.Fade, 1);
            Frame(0.5f);
            var half = Alpha(0);
            panel.Show(UiTransition.Fade, 1);
            Frame(0);
            Assert.AreEqual(half, Alpha(0));
            Frame(0.25f);
            Assert.Greater(Alpha(0), half);
        }

        [Test]
        public void ParentAndChild_CanMoveAtOnce()
        {
            panel.Hide(UiTransition.Fade, 1);
            play.Hide(UiTransition.Fade, 1);
            Frame(0.5f);
            Assert.Less(Alpha(1), Alpha(0));
        }

        [Test]
        public void SettingActive_OrReset_EndsATransition()
        {
            panel.Hide(UiTransition.Fade, 1);
            panel.Active = true;
            Assert.IsFalse(panel.IsTransitioning);
            Frame();
            Assert.AreEqual(255u, Alpha(0));
            panel.Hide(UiTransition.Fade, 1);
            screen.Reset();
            Assert.IsFalse(panel.IsTransitioning);
        }

        [Test]
        public void WithoutTime_OrWithNothingToDo_ItIsAtOnce()
        {
            panel.Show();
            Assert.IsFalse(panel.IsTransitioning, "it is shown already");
            panel.Hide(UiTransition.Fade, 0);
            Assert.IsFalse(panel.Active);
            panel.Hide();
            Assert.IsFalse(panel.IsTransitioning, "it is hidden already");
            panel.Show(UiTransition.Pop, 0);
            Assert.IsTrue(panel.Active);
            Assert.IsFalse(panel.IsTransitioning);
            Assert.Throws<ArgumentOutOfRangeException>(() => panel.Hide(UiTransition.Fade, -1));
            Assert.Throws<ArgumentOutOfRangeException>(() => panel.Show(UiTransition.Fade, float.NaN));
            Assert.Throws<ArgumentOutOfRangeException>(() => panel.Show((UiTransition)99, 1));
        }

        [Test]
        public void Transitions_AllocateNothing()
        {
            AllocAssert.Zero(() =>
            {
                panel.Hide(UiTransition.SlideFromLeft, 0.2f);
                play.Hide(UiTransition.Pop, 0.2f);
                Frame();
                panel.Show(UiTransition.Fade, 0.2f);
                play.Show(UiTransition.Fade, 0.2f);
                Frame();
                Frame();
            }, 100);
        }
    }
}
