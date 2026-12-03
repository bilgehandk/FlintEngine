using System;
using Flint.Core;
using Flint.TestSupport;
using NUnit.Framework;
using Unity.PerformanceTesting;

namespace Flint.Host.EditorTests
{
    public sealed class RewindPerfTests
    {
        private sealed class Walker : FlintBehaviour
        {
            protected override void Update() => Position.x += Time.deltaTime;
        }

        private sealed class Crowd : IFlintApp, IDisposable
        {
            private BehaviourScene scene;

            public void Initialize(World world)
            {
                scene = new BehaviourScene(world, 256);
                for (var i = 0; i < 200; i++) scene.Add<Walker>(scene.Create(i));
            }

            public void FixedStep(World world, in InputState input, float deltaTime) => scene.FixedStep(input, deltaTime);
            public void Render(World world, RenderFrame frame) { }
            public void Dispose() => scene.Dispose();
        }

        private static FlintRewind New(int frames) => new FlintRewind(_ => new Crowd(), new MemorySaveStore(),
            new RewindSettings { Capacity = frames, EntityCapacity = 256 });

        // What playing in the editor pays for being able to go back: a frame of a small game, remembered.
        [Test, Performance]
        public void RecordingFrames()
        {
            using var rewind = New(100000);
            PerfGate.Measure("rewind.frame.200behaviours.x100", 6.0, () =>
            {
                for (var i = 0; i < 100; i++) rewind.Frame(1.0 / 60);
            }, samples: 100);
        }

        // Going back ten seconds: a new game and 600 steps of it.
        [Test, Performance]
        public void GoingBack()
        {
            using var rewind = New(600);
            for (var i = 0; i < 600; i++) rewind.Frame(1.0 / 60);
            PerfGate.Measure("rewind.seek.600frames", 100.0, () => rewind.Seek(600), warmup: 3, samples: 30);
        }
    }
}
