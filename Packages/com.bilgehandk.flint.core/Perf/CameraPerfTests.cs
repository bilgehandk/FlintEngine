using System;
using Flint.TestSupport;
using NUnit.Framework;
using Unity.Mathematics;
using Unity.PerformanceTesting;

namespace Flint.Core.Perf
{
    public sealed class CameraPerfTests
    {
        // A game has one or two cameras; a thousand make the cost of one visible.
        [Test, Performance, Category("Performance")]
        public void CameraRigs_StepAndRead1k()
        {
            const int count = 1000;
            var rigs = new CameraRig[count];
            for (var i = 0; i < count; i++)
            {
                rigs[i] = new CameraRig((uint)i + 1) { DeadZone = 1, SmoothTime = 0.2f };
                rigs[i].SetBounds(new Rect2D(-100, 100));
            }

            var tick = 0;
            var sum = 0f;
            Action frame = () =>
            {
                tick++;
                for (var i = 0; i < count; i++)
                {
                    var rig = rigs[i];
                    if ((tick + i) % 30 == 0) rig.Shake.Add(0.8f);
                    rig.Step(new float2((tick + i) % 150, -((tick + i) % 70)), 5, 1.7f, 1f / 60);
                    sum += rig.At(0.5f).Center.x;
                }
            };
            PerfGate.Measure("camera.rig.1k", 0.5, frame, samples: 100);
            Assert.IsTrue(math.isfinite(sum));
        }
    }
}
