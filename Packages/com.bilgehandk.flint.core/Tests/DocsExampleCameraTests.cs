using NUnit.Framework;
using Unity.Mathematics;

namespace Flint.Core.Tests
{
    // The documentation site quotes the marked regions, so they are compiled and run with every test pass.
    public sealed class DocsExampleCameraTests
    {
        [Test]
        public void CameraRig_Example()
        {
            var hero = new float2(500, 3);
            const float aspect = 16f / 9;
            const float step = 1f / 60;

            // snippet:camera-rig
            // Once, when the level starts.
            var rig = new CameraRig(seed: 4) { DeadZone = new float2(1.5f, 1), SmoothTime = 0.15f };
            rig.SetBounds(new Rect2D(new float2(0, 0), new float2(120, 40)));
            rig.Snap(hero, 6, aspect);

            // In FixedStep, after the hero has moved. A hit also calls Add.
            rig.Shake.Add(0.8f);
            rig.Step(hero, 6, aspect, step);

            // In Render: between the last two steps, like the sprites.
            var camera = rig.At(0.5f);
            // endsnippet

            Assert.LessOrEqual(camera.View(aspect).Max.x, 120 + 1e-3f);
        }
    }
}
