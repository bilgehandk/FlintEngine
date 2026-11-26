using System;
using Flint.Core;
using Flint.TestSupport;
using NUnit.Framework;
using Unity.Mathematics;
using UnityEngine;

namespace Flint.Host.EditorTests
{
    public sealed class CameraDriverTests
    {
        private Camera camera;

        [SetUp]
        public void SetUp() => camera = new GameObject("TestCamera").AddComponent<Camera>();

        [TearDown]
        public void TearDown() => UnityEngine.Object.DestroyImmediate(camera.gameObject);

        [Test]
        public void CameraDriver_Apply_MakesTheUnityCameraShowTheView()
        {
            camera.orthographic = false;
            camera.transform.SetPositionAndRotation(new Vector3(1, 1, -3), Quaternion.Euler(0, 0, 30));
            camera.aspect = 2;

            CameraDriver.Apply(camera, new Camera2D(new float2(4, -6), 7));

            Assert.IsTrue(camera.orthographic);
            Assert.AreEqual(7, camera.orthographicSize);
            Assert.AreEqual(new Vector3(4, -6, -3), camera.transform.position);
            Assert.AreEqual(Quaternion.identity, camera.transform.rotation);
            var corner = camera.ViewportToWorldPoint(new Vector3(0, 0, 3));
            Assert.AreEqual(-10, corner.x, 1e-3f);
            Assert.AreEqual(-13, corner.y, 1e-3f);
        }

        [TestCase(0f)]
        [TestCase(5f)]
        public void CameraDriver_Apply_MovesACameraThatIsNotInFrontOfThePlane(float depth)
        {
            camera.transform.position = new Vector3(0, 0, depth);
            CameraDriver.Apply(camera, new Camera2D(0, 5));
            Assert.AreEqual(-10, camera.transform.position.z);
        }

        [Test]
        public void CameraDriver_Apply_RejectsAMissingCamera()
        {
            Assert.Throws<ArgumentNullException>(() => CameraDriver.Apply(null, new Camera2D(0, 5)));
        }

        [Test]
        public void CameraDriver_Apply_DoesNotAllocate()
        {
            var view = new Camera2D(1, 5);
            Action apply = () => CameraDriver.Apply(camera, view);
            AllocAssert.Zero(apply);
        }

        [TestCase(1920, 1080, 1920, 1080)]
        [TestCase(0, 0, 1, 1)]
        [TestCase(-5, 300, 1, 300)]
        public void ScreenInfo_FromPixels_KeepsAUsableSize(int width, int height, int expectedWidth, int expectedHeight)
        {
            var screen = ScreenInfo.FromPixels(width, height);
            Assert.AreEqual(new int2(expectedWidth, expectedHeight), screen.Size);
            Assert.AreEqual(expectedWidth / (float)expectedHeight, screen.Aspect, 1e-6f);
            Assert.AreEqual(float2.zero, screen.SafeArea.Min);
            Assert.AreEqual(new float2(1, 1), screen.SafeArea.Max);
        }

        [Test]
        public void ScreenInfo_FromPixels_NormalizesAndClampsTheSafeArea()
        {
            var screen = ScreenInfo.FromPixels(200, 100, new Rect2D(new float2(20, -5), new float2(500, 90)));
            Assert.AreEqual(new float2(0.1f, 0), screen.SafeArea.Min);
            Assert.AreEqual(new float2(1, 0.9f), screen.SafeArea.Max);
        }

        [Test]
        public void ScreenInfo_FromPixels_TreatsAnEmptySafeAreaAsTheWholeScreen()
        {
            var screen = ScreenInfo.FromPixels(200, 100, default);
            Assert.AreEqual(float2.zero, screen.SafeArea.Min);
            Assert.AreEqual(new float2(1, 1), screen.SafeArea.Max);
        }
    }
}
