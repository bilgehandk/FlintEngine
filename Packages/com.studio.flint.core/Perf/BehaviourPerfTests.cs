using System;
using Flint.TestSupport;
using NUnit.Framework;
using Unity.Mathematics;
using Unity.PerformanceTesting;

namespace Flint.Core.Perf
{
    public sealed class BehaviourPerfTests
    {
        private sealed class Mover : FlintBehaviour
        {
            public float2 heading;

            protected override void Update()
            {
                Position += heading * Time.deltaTime;
                if (math.abs(Position.x) > 100) heading.x = -heading.x;
            }
        }

        [Test, Performance, Category("Performance")]
        public void Behaviours_Update10k()
        {
            const int count = 10000;
            using var world = new World(count);
            using var scene = new BehaviourScene(world, count);
            for (var i = 0; i < count; i++)
                scene.Add<Mover>(scene.Create(new float2(i % 200 - 100, i / 200))).heading = new float2(i % 7 - 3, 0);
            Action step = () => scene.FixedStep(default, 1f / 60);
            PerfGate.Measure("behaviour.update.10k", 2.0, step, samples: 100);
            Assert.AreEqual(0, world.GrowthCount);
        }
    }
}
