using System.Reflection;
using Flint.Core;
using NUnit.Framework;
using Unity.Mathematics;
using UnityEngine;
using UnityEngine.UI;

namespace Flint.Tools.Tests
{
    // Unity's own components are the reference: Flint has to put a rectangle where uGUI puts it.
    public sealed class UguiOracleTests
    {
        private GameObject root;
        private GameObject eye;
        private RenderTexture screen;

        [TearDown]
        public void TearDown()
        {
            if (root != null) Object.DestroyImmediate(root);
            if (eye != null) Object.DestroyImmediate(eye);
            if (screen != null) Object.DestroyImmediate(screen);
        }

        private static float2 Next(ref FlintRandom random, float low, float high) =>
            new float2(random.NextFloat(low, high), random.NextFloat(low, high));

        [Test]
        public void UiRect_PutsRectanglesWhereRectTransformPutsThem()
        {
            var random = new FlintRandom(11);
            root = new GameObject("canvas", typeof(RectTransform), typeof(Canvas));
            root.GetComponent<Canvas>().renderMode = RenderMode.WorldSpace;
            var top = (RectTransform)root.transform;
            top.sizeDelta = new Vector2(800, 600);
            top.position = Vector3.zero;
            var corners = new Vector3[4];
            for (var round = 0; round < 200; round++)
            {
                var parent = top;
                top.GetWorldCorners(corners);
                var expected = new Rect2D((Vector2)corners[0], (Vector2)corners[2]);
                for (var depth = 0; depth < 3; depth++)
                {
                    var child = new GameObject("child", typeof(RectTransform)).GetComponent<RectTransform>();
                    child.SetParent(parent, false);
                    var a = Next(ref random, 0, 1);
                    var b = Next(ref random, 0, 1);
                    var rect = new UiRect
                    {
                        AnchorMin = math.min(a, b),
                        AnchorMax = depth == 1 ? math.min(a, b) : math.max(a, b),
                        Pivot = Next(ref random, 0, 1),
                        Position = Next(ref random, -50, 50),
                        Size = Next(ref random, depth == 1 ? 10 : -20, 200),
                    };
                    child.anchorMin = rect.AnchorMin;
                    child.anchorMax = rect.AnchorMax;
                    child.pivot = rect.Pivot;
                    child.anchoredPosition = rect.Position;
                    child.sizeDelta = rect.Size;
                    child.GetWorldCorners(corners);
                    expected = rect.Resolve(expected, 1);
                    Assert.AreEqual(corners[0].x, expected.Min.x, 1e-2f, $"round {round}, depth {depth}: left");
                    Assert.AreEqual(corners[0].y, expected.Min.y, 1e-2f, $"round {round}, depth {depth}: bottom");
                    Assert.AreEqual(corners[2].x, expected.Max.x, 1e-2f, $"round {round}, depth {depth}: right");
                    Assert.AreEqual(corners[2].y, expected.Max.y, 1e-2f, $"round {round}, depth {depth}: top");
                    parent = child;
                }

                Object.DestroyImmediate(top.GetChild(0).gameObject);
            }
        }

        [TestCase(CanvasScaler.ScreenMatchMode.MatchWidthOrHeight, 0f, UiScaleMode.MatchWidthOrHeight)]
        [TestCase(CanvasScaler.ScreenMatchMode.MatchWidthOrHeight, 0.3f, UiScaleMode.MatchWidthOrHeight)]
        [TestCase(CanvasScaler.ScreenMatchMode.MatchWidthOrHeight, 1f, UiScaleMode.MatchWidthOrHeight)]
        [TestCase(CanvasScaler.ScreenMatchMode.Expand, 0f, UiScaleMode.Expand)]
        [TestCase(CanvasScaler.ScreenMatchMode.Shrink, 0f, UiScaleMode.Shrink)]
        public void UiScaler_ScalesLikeCanvasScaler(CanvasScaler.ScreenMatchMode unity, float match, UiScaleMode mode)
        {
            screen = new RenderTexture(1170, 2532, 0);
            eye = new GameObject("eye", typeof(Camera));
            var camera = eye.GetComponent<Camera>();
            camera.targetTexture = screen;
            root = new GameObject("canvas", typeof(RectTransform), typeof(Canvas), typeof(CanvasScaler));
            var canvas = root.GetComponent<Canvas>();
            canvas.renderMode = RenderMode.ScreenSpaceCamera;
            canvas.worldCamera = camera;
            var scaler = root.GetComponent<CanvasScaler>();
            scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
            scaler.referenceResolution = new Vector2(1080, 1920);
            scaler.screenMatchMode = unity;
            scaler.matchWidthOrHeight = match;
            Canvas.ForceUpdateCanvases();
            typeof(CanvasScaler).GetMethod("Handle", BindingFlags.Instance | BindingFlags.NonPublic).Invoke(scaler, null);
            Assert.AreEqual(1170, canvas.renderingDisplaySize.x, 0.01f, "the oracle sees the screen meant");
            Assert.AreEqual(2532, canvas.renderingDisplaySize.y, 0.01f, "the oracle sees the screen meant");

            var flint = new UiScaler { Mode = mode, Reference = new float2(1080, 1920), Match = match };
            Assert.AreEqual(canvas.scaleFactor, flint.Factor(new float2(1170, 2532)), 1e-4f);
        }
    }
}
