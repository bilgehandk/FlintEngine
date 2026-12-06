using System.Collections;
using Flint.Core;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.TestTools;

namespace Flint.Host.Tests
{
    // An app may bring a layer of its own that lies under the sprites.
    public sealed class UnderlayTests
    {
        private sealed class Layer : IUnderlay
        {
            public Camera Over;
            public int Presented;

            public void Present(Camera over)
            {
                Over = over;
                Presented++;
            }
        }

        private sealed class LayeredApp : IFlintApp, IUnderlayApp
        {
            public Layer Layer = new Layer();
            public IUnderlay Underlay => Layer;
            public void Initialize(World world) { }
            public void FixedStep(World world, in InputState input, float deltaTime) { }
            public void Render(World world, RenderFrame frame) { }
        }

        [UnityTest]
        public IEnumerator AnUnderlay_IsPresentedEveryFrame_AndTheViewCameraKeepsIt()
        {
            var cameraObject = new GameObject("View");
            var camera = cameraObject.AddComponent<Camera>();
            camera.clearFlags = CameraClearFlags.SolidColor;
            var go = new GameObject("Host");
            var host = go.AddComponent<FlintHost>();
            host.ViewCamera = camera;
            var app = new LayeredApp();
            var layer = app.Layer;
            host.Run(app);

            for (var i = 0; i < 3; i++) yield return null;

            Assert.AreSame(camera, layer.Over);
            Assert.GreaterOrEqual(layer.Presented, 2);
            Assert.AreEqual(CameraClearFlags.Depth, camera.clearFlags);

            app.Layer = null;
            for (var i = 0; i < 2; i++) yield return null;
            Assert.AreEqual(CameraClearFlags.SolidColor, camera.clearFlags, "without a layer the camera clears again");

            app.Layer = layer;
            yield return null;
            UnityEngine.Object.Destroy(go);
            yield return null;
            Assert.AreEqual(CameraClearFlags.SolidColor, camera.clearFlags, "the host gives the camera back as it was");
            UnityEngine.Object.Destroy(cameraObject);
        }
    }
}
