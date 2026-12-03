using System;
using System.Reflection;
using System.Collections.Generic;
using Flint.Core;
using NUnit.Framework;
using Unity.Mathematics;
using UnityEditor;
using UnityEngine;
using UnityEngine.UI;

namespace Flint.Tools.Tests
{
    public sealed class UiBakerTests
    {
        private const float Step = 1f / 60;
        private GameObject root;
        private SpriteLibrary library;
        private BitmapFont font;
        private Ui ui;

        [SetUp]
        public void SetUp()
        {
            library = new SpriteLibrary();
            library.Add("white", new SpriteInfo { Uv = new float4(0, 0, 1, 1), Size = 2, Pivot = 0.5f });
            library.Add("sheet", new SpriteInfo { Uv = new float4(0, 0, 1, 1), Size = new float2(10, 1), Pivot = 0 });
            library.Add("card", new SpriteInfo { Uv = new float4(0, 0, 1, 1), Size = 2, Pivot = 0.5f });
            font = BitmapFont.Create(new FontAsset("sheet", new[] { "ABCDEFGHI0" }), library, "ui");
            ui = new Ui(font, library, "white", 4096);
        }

        [TearDown]
        public void TearDown()
        {
            if (root != null) UnityEngine.Object.DestroyImmediate(root);
            ui.Dispose();
            font.Dispose();
            library.Dispose();
        }

        // A canvas of 400 x 300 design pixels lying in the world around the origin, so that uGUI's own corners can be
        // compared with what Flint draws.
        private RectTransform Canvas()
        {
            root = new GameObject("Menu", typeof(RectTransform), typeof(Canvas));
            root.GetComponent<Canvas>().renderMode = RenderMode.WorldSpace;
            var rect = (RectTransform)root.transform;
            rect.sizeDelta = new Vector2(400, 300);
            rect.position = Vector3.zero;
            return rect;
        }

        private static RectTransform Child(Transform parent, string name, float width = 100, float height = 100, params Type[] components)
        {
            var item = new GameObject(name, typeof(RectTransform));
            foreach (var component in components) item.AddComponent(component);
            var rect = (RectTransform)item.transform;
            rect.SetParent(parent, false);
            rect.sizeDelta = new Vector2(width, height);
            return rect;
        }

        private static RectTransform Under(Transform parent, GameObject made)
        {
            var rect = (RectTransform)made.transform;
            rect.SetParent(parent, false);
            return rect;
        }

        private void Frame(UiScreen screen, float2 pointer = default, bool pressed = false, bool released = false)
        {
            var view = new Rect2D(new float2(-200, -150), new float2(200, 150));
            var input = new InputState { Pointer = (pointer - view.Min) / (view.Max - view.Min) };
            var bit = RawInput.Bit(InputButton.Pointer);
            if (pressed) input.Pressed = input.Held = bit;
            if (released) input.Released = bit;
            ui.Begin(view, view, input);
            screen.Draw(ui, new float2(400, 300), Step);
            ui.End();
        }

        // Every shown element lies where uGUI itself puts it.
        private void AssertLikeUgui(UiScreen screen, string what)
        {
            var canvas = (RectTransform)root.transform;
            for (var pass = 0; pass < 2; pass++)
            {
                foreach (var rect in canvas.GetComponentsInChildren<RectTransform>())
                    LayoutRebuilder.ForceRebuildLayoutImmediate(rect);
                Frame(screen);
            }

            var corners = new Vector3[4];
            var all = canvas.GetComponentsInChildren<RectTransform>();
            Assert.AreEqual(all.Length - 1, screen.Count, what);
            for (var i = 0; i < screen.Count; i++)
            {
                var original = all[i + 1];
                original.GetWorldCorners(corners);
                var element = screen.Element(i);
                Assert.AreEqual(original.name, element.Name, what);
                var at = element.Rect;
                var where = $"{what}: {original.name} (uGUI {corners[0]} {corners[2]}, Flint {at.Min} {at.Max})";
                Assert.AreEqual(corners[0].x, at.Min.x, 0.02f, where);
                Assert.AreEqual(corners[0].y, at.Min.y, 0.02f, where);
                Assert.AreEqual(corners[2].x, at.Max.x, 0.02f, where);
                Assert.AreEqual(corners[2].y, at.Max.y, 0.02f, where);
            }
        }

        private static void Randomize(ref FlintRandom random, HorizontalOrVerticalLayoutGroup group)
        {
            group.padding = new RectOffset(random.NextInt(0, 12), random.NextInt(0, 12), random.NextInt(0, 12), random.NextInt(0, 12));
            group.spacing = random.NextInt(0, 9);
            group.childAlignment = (TextAnchor)random.NextInt(0, 9);
            group.childControlWidth = random.NextInt(0, 2) == 0;
            group.childControlHeight = random.NextInt(0, 2) == 0;
            group.childForceExpandWidth = random.NextInt(0, 2) == 0;
            group.childForceExpandHeight = random.NextInt(0, 2) == 0;
        }

        private static void Randomize(ref FlintRandom random, LayoutElement element)
        {
            element.minWidth = random.NextInt(0, 2) == 0 ? -1 : random.NextInt(0, 60);
            element.minHeight = random.NextInt(0, 2) == 0 ? -1 : random.NextInt(0, 60);
            element.preferredWidth = random.NextInt(0, 2) == 0 ? -1 : random.NextInt(0, 150);
            element.preferredHeight = random.NextInt(0, 2) == 0 ? -1 : random.NextInt(0, 150);
            element.flexibleWidth = random.NextInt(0, 3) == 0 ? random.NextInt(0, 3) : -1;
            element.flexibleHeight = random.NextInt(0, 3) == 0 ? random.NextInt(0, 3) : -1;
        }

        [Test]
        public void HorizontalAndVerticalGroups_ArrangeAsUnityDoes([Values(1, 2, 3, 4)] int seed)
        {
            var random = new FlintRandom((ulong)seed);
            for (var round = 0; round < 30; round++)
            {
                var canvas = Canvas();
                var outer = Child(canvas, "Outer", random.NextInt(80, 380), random.NextInt(80, 280));
                Randomize(ref random, (HorizontalOrVerticalLayoutGroup)outer.gameObject.AddComponent(
                    random.NextInt(0, 2) == 0 ? typeof(HorizontalLayoutGroup) : typeof(VerticalLayoutGroup)));
                var count = random.NextInt(1, 5);
                for (var i = 0; i < count; i++)
                {
                    var child = Child(outer, "Child" + i, random.NextInt(10, 90), random.NextInt(10, 90));
                    if (random.NextInt(0, 2) == 0) Randomize(ref random, child.gameObject.AddComponent<LayoutElement>());
                    if (i != 0) continue;
                    // One of them is a group itself, so that its needs reach the outer one.
                    Randomize(ref random, (HorizontalOrVerticalLayoutGroup)child.gameObject.AddComponent(
                        random.NextInt(0, 2) == 0 ? typeof(HorizontalLayoutGroup) : typeof(VerticalLayoutGroup)));
                    for (var j = 0; j < 2; j++)
                        Randomize(ref random, Child(child, "Inner" + j, 20, 15).gameObject.AddComponent<LayoutElement>());
                }

                AssertLikeUgui(UiBaker.Bake(root.GetComponent<Canvas>()), $"seed {seed}, round {round}");
                UnityEngine.Object.DestroyImmediate(root);
            }
        }

        [Test]
        public void Grids_ArrangeAsUnityDoes()
        {
            var random = new FlintRandom(9);
            for (var round = 0; round < 60; round++)
            {
                var canvas = Canvas();
                var area = Child(canvas, "Grid", random.NextInt(60, 380), random.NextInt(60, 280));
                var grid = area.gameObject.AddComponent<GridLayoutGroup>();
                grid.cellSize = new Vector2(random.NextInt(20, 70), random.NextInt(20, 70));
                grid.spacing = new Vector2(random.NextInt(0, 9), random.NextInt(0, 9));
                grid.padding = new RectOffset(random.NextInt(0, 12), random.NextInt(0, 12), random.NextInt(0, 12), random.NextInt(0, 12));
                grid.childAlignment = (TextAnchor)random.NextInt(0, 9);
                grid.constraint = (GridLayoutGroup.Constraint)random.NextInt(0, 3);
                grid.constraintCount = random.NextInt(1, 5);
                var count = random.NextInt(1, 12);
                for (var i = 0; i < count; i++) Child(area, "Cell" + i);
                AssertLikeUgui(UiBaker.Bake(root.GetComponent<Canvas>()), $"round {round}");
                UnityEngine.Object.DestroyImmediate(root);
            }
        }

        [Test]
        public void ContentThatFitsItsGroup_GrowsAsUnityDoes()
        {
            var canvas = Canvas();
            var column = Child(canvas, "Column", 200, 20, typeof(VerticalLayoutGroup), typeof(ContentSizeFitter));
            column.pivot = new Vector2(0.5f, 1);
            var group = column.GetComponent<VerticalLayoutGroup>();
            group.spacing = 4;
            group.childControlHeight = true;
            group.childForceExpandHeight = false;
            column.GetComponent<ContentSizeFitter>().verticalFit = ContentSizeFitter.FitMode.PreferredSize;
            for (var i = 0; i < 5; i++) Child(column, "Row" + i, 100, 10).gameObject.AddComponent<LayoutElement>().preferredHeight = 20 + i;
            var tiles = Child(canvas, "Tiles", 150, 20, typeof(GridLayoutGroup), typeof(ContentSizeFitter));
            tiles.GetComponent<GridLayoutGroup>().cellSize = new Vector2(40, 30);
            tiles.GetComponent<ContentSizeFitter>().verticalFit = ContentSizeFitter.FitMode.PreferredSize;
            for (var i = 0; i < 8; i++) Child(tiles, "Tile" + i);
            AssertLikeUgui(UiBaker.Bake(root.GetComponent<Canvas>()), "fit");
        }

        private static DefaultControls.Resources Builtin => new DefaultControls.Resources
        {
            standard = AssetDatabase.GetBuiltinExtraResource<Sprite>("UI/Skin/UISprite.psd"),
            background = AssetDatabase.GetBuiltinExtraResource<Sprite>("UI/Skin/Background.psd"),
            knob = AssetDatabase.GetBuiltinExtraResource<Sprite>("UI/Skin/Knob.psd"),
            checkmark = AssetDatabase.GetBuiltinExtraResource<Sprite>("UI/Skin/Checkmark.psd"),
            mask = AssetDatabase.GetBuiltinExtraResource<Sprite>("UI/Skin/UIMask.psd"),
        };

        // The controls of Unity's own GameObject > UI menu work as they are.
        [Test]
        public void TheDefaultControls_BakeAndWork()
        {
            var canvas = Canvas();
            var button = Under(canvas, DefaultControls.CreateButton(Builtin));
            button.name = "Play";
            button.anchoredPosition = new Vector2(0, 100);
            var toggle = Under(canvas, DefaultControls.CreateToggle(Builtin));
            toggle.name = "Sound";
            toggle.anchoredPosition = new Vector2(0, 50);
            var slider = Under(canvas, DefaultControls.CreateSlider(Builtin));
            slider.name = "Volume";
            var list = Under(canvas, DefaultControls.CreateScrollView(Builtin));
            list.name = "Scores";
            list.anchoredPosition = new Vector2(100, -60);
            list.sizeDelta = new Vector2(150, 150);

            var screen = UiBaker.Bake(root.GetComponent<Canvas>());
            Frame(screen);
            var play = screen.Element("Play");
            Assert.AreEqual(new float2(-80, 85), play.Rect.Min);
            Assert.AreEqual("Button", screen.Element("Play/Text (Legacy)").Text);
            Frame(screen, new float2(0, 100), pressed: true);
            Frame(screen, new float2(0, 100), released: true);
            Assert.IsTrue(play.Clicked);

            var sound = screen.Element("Sound");
            Assert.AreEqual(1, sound.Value);
            var middle = (sound.Rect.Min + sound.Rect.Max) * 0.5f;
            Frame(screen, middle, pressed: true);
            Frame(screen, middle, released: true);
            Assert.AreEqual(0, sound.Value);
            Assert.IsFalse(screen.Element("Sound/Background/Checkmark").Active);

            var volume = screen.Element("Volume");
            var end = new float2(volume.Rect.Max.x - 1, (volume.Rect.Min.y + volume.Rect.Max.y) * 0.5f);
            Frame(screen, end, pressed: true);
            Assert.AreEqual(1, volume.Value, 1e-3f);

            Assert.IsFalse(screen.Element("Scores/Scrollbar Vertical").Active, "scrollbars are not drawn");
            var content = screen.Element("Scores/Viewport/Content");
            var top = content.Rect.Max.y;
            Frame(screen, new float2(100, -100), pressed: true);
            Frame(screen, new float2(100, -40), pressed: false);
            Assert.AreEqual(top, content.Rect.Max.y, 1e-3f, "a pointer that is not held scrolls nothing");
        }

        [Test]
        public void PicturesTextsAndTheScaler_AreTakenOver()
        {
            var canvas = Canvas();
            var scaler = root.AddComponent<CanvasScaler>();
            scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
            scaler.referenceResolution = new Vector2(1080, 1920);
            scaler.screenMatchMode = CanvasScaler.ScreenMatchMode.Expand;
            var back = Child(canvas, "Back", 0, 0, typeof(Image));
            back.anchorMin = Vector2.zero;
            back.anchorMax = Vector2.one;
            back.GetComponent<Image>().color = new Color32(10, 20, 30, 255);
            var sprite = Sprite.Create(new Texture2D(32, 32), new Rect(0, 0, 32, 32), Vector2.one * 0.5f, 16, 0,
                SpriteMeshType.FullRect, new Vector4(8, 8, 8, 8));
            sprite.name = "card";
            var panel = Child(canvas, "Panel", 200, 100, typeof(Image)).GetComponent<Image>();
            panel.sprite = sprite;
            panel.type = Image.Type.Sliced;
            panel.raycastTarget = false;
            var title = Child(panel.transform, "Title", 150, 40, typeof(Text)).GetComponent<Text>();
            title.text = "ABC";
            title.fontSize = 30;
            title.alignment = TextAnchor.UpperRight;
            var hidden = Child(canvas, "Hidden", 10, 10, typeof(Image));
            hidden.gameObject.SetActive(false);

            var screen = UiBaker.Bake(root.GetComponent<Canvas>());
            Assert.AreEqual(UiScaleMode.Expand, screen.Scaler.Mode);
            Assert.AreEqual(new float2(1080, 1920), screen.Scaler.Reference);
            var baked = screen.NodeAt(screen.IndexOf("Back"));
            Assert.IsTrue(baked.CoversScreen);
            Assert.IsTrue(baked.Blocks);
            Assert.AreEqual(0xFF1E140Au, baked.Color);
            Assert.AreEqual(string.Empty, baked.Sprite);
            baked = screen.NodeAt(screen.IndexOf("Panel"));
            Assert.AreEqual("card", baked.Sprite);
            Assert.AreEqual(new float4(0.5f), baked.Border);
            Assert.AreEqual(100, baked.SliceScale, 1e-4f);
            Assert.IsFalse(baked.Blocks);
            baked = screen.NodeAt(screen.IndexOf("Panel/Title"));
            Assert.AreEqual(UiNodeKind.Text, baked.Kind);
            Assert.AreEqual("ABC", baked.Text);
            Assert.AreEqual(36, baked.TextHeight, 1e-4f);
            Assert.AreEqual(UiAnchor.TopRight, baked.TextAnchor);
            Assert.IsFalse(screen.Element("Hidden").Active);
            UnityEngine.Object.DestroyImmediate(sprite);
        }

        // A project without TextMesh Pro's resources opens their importer window a second after the first text asks for
        // the settings, and without a graphics device that window fails whichever test runs then. A window that counts as
        // already there, and is never shown, keeps it shut.
        private static void KeepTheImporterShut()
        {
            var open = typeof(TMPro.TMP_PackageResourceImporterWindow)
                .GetField("m_ImporterWindow", BindingFlags.Static | BindingFlags.NonPublic);
            Assert.NotNull(open, "TextMesh Pro keeps its importer window elsewhere now.");
            if ((UnityEngine.Object)open.GetValue(null) != null) return;
            var unseen = ScriptableObject.CreateInstance<TMPro.TMP_PackageResourceImporterWindow>();
            unseen.hideFlags = HideFlags.HideAndDontSave;
            open.SetValue(null, unseen);
        }

        [Test]
        public void TextMeshProTexts_AreTakenOver()
        {
            KeepTheImporterShut();
            var canvas = Canvas();
            var title = Child(canvas, "Title", 150, 40).gameObject.AddComponent<TMPro.TextMeshProUGUI>();
            title.text = "ABC";
            title.fontSize = 20;
            title.horizontalAlignment = TMPro.HorizontalAlignmentOptions.Left;
            title.verticalAlignment = TMPro.VerticalAlignmentOptions.Bottom;
            var screen = UiBaker.Bake(root.GetComponent<Canvas>());
            var node = screen.NodeAt(0);
            Assert.AreEqual("ABC", node.Text);
            Assert.AreEqual(24, node.TextHeight, 1e-4f);
            Assert.AreEqual(UiAnchor.BottomLeft, node.TextAnchor);
        }

        [Test]
        public void BakeFiles_WritesTheScreenAndItsClass_AndLeavesEqualFilesAlone()
        {
            var canvas = Canvas();
            Under(canvas, DefaultControls.CreateButton(Builtin)).name = "Play";
            var folder = System.IO.Path.Combine(System.IO.Path.GetTempPath(), "flint-ui-" + Guid.NewGuid().ToString("N"));
            try
            {
                var bytes = System.IO.Path.Combine(folder, "menu.screen.bytes");
                var code = System.IO.Path.Combine(folder, "MenuUi.cs");
                UiBaker.BakeFiles(root.GetComponent<Canvas>(), bytes, code, "Game");
                Assert.AreEqual(0, UiScreen.Load(System.IO.File.ReadAllBytes(bytes)).IndexOf("Play"));
                StringAssert.Contains("class MenuUi", System.IO.File.ReadAllText(code));
                var written = new DateTime(2000, 1, 1);
                System.IO.File.SetLastWriteTime(code, written);
                UiBaker.BakeFiles(root.GetComponent<Canvas>(), bytes, code, "Game");
                Assert.AreEqual(written, System.IO.File.GetLastWriteTime(code));
            }
            finally
            {
                if (System.IO.Directory.Exists(folder)) System.IO.Directory.Delete(folder, true);
            }
        }

        [Test]
        public void WhatCannotBeBaked_StopsWithTheNameOfTheObject()
        {
            void Refused(string expected, Action<RectTransform> spoil)
            {
                var canvas = Canvas();
                spoil(Child(canvas, "Broken thing"));
                var error = Assert.Throws<FlintAssetException>(() => UiBaker.Bake(root.GetComponent<Canvas>()), expected);
                StringAssert.Contains("Broken thing", error.Message);
                StringAssert.Contains(expected, error.Message);
                UnityEngine.Object.DestroyImmediate(root);
            }

            Refused("rotated", rect => rect.localRotation = Quaternion.Euler(0, 0, 10));
            Refused("scaled", rect => rect.localScale = new Vector3(2, 1, 1));
            Refused("Filled", rect => rect.gameObject.AddComponent<Image>().type = Image.Type.Filled);
            Refused("RawImage", rect => rect.gameObject.AddComponent<RawImage>());
            Refused("Outline", rect =>
            {
                rect.gameObject.AddComponent<Image>();
                rect.gameObject.AddComponent<Outline>();
            });
            Refused("InputField", rect => rect.gameObject.AddComponent<InputField>());
            Refused("Mask", rect => rect.gameObject.AddComponent<RectMask2D>());
            Refused("reverse", rect => rect.gameObject.AddComponent<VerticalLayoutGroup>().reverseArrangement = true);
            Refused("ContentSizeFitter", rect => rect.gameObject.AddComponent<ContentSizeFitter>().verticalFit = ContentSizeFitter.FitMode.PreferredSize);
        }

        [Test]
        public void TheTypedClass_NamesTheWidgetsAndTexts()
        {
            var canvas = Canvas();
            Under(canvas, DefaultControls.CreateButton(Builtin)).name = "Play";
            Under(canvas, DefaultControls.CreateButton(Builtin)).name = "quit game";
            Under(canvas, DefaultControls.CreateText(Builtin)).name = "Title";
            Child(canvas, "Play", 10, 10, typeof(Slider));
            var screen = UiBaker.Bake(root.GetComponent<Canvas>());
            var code = UiBaker.GenerateClass(screen, "MainMenuUi", "Game.Menus");
            StringAssert.Contains("namespace Game.Menus", code);
            StringAssert.Contains("public sealed class MainMenuUi", code);
            StringAssert.Contains("public UiElementRef Play { get; }", code);
            StringAssert.Contains("public UiElementRef QuitGame { get; }", code);
            StringAssert.Contains("public UiElementRef Title { get; }", code);
            StringAssert.Contains("public UiElementRef Play2 { get; }", code);
            Assert.Throws<ArgumentException>(() => UiBaker.GenerateClass(screen, "not a name", "Game"));
        }
    }
}
