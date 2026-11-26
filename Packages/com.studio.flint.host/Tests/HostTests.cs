using System;
using System.Collections;
using Flint.Core;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.TestTools;

namespace Flint.Host.Tests
{
    public sealed class HostTests
    {
        private sealed class CountingApp : IFlintApp
        {
            public int Initialized, Steps, Renders;
            public float LastDelta, LastAlpha;
            public void Initialize(World world) => Initialized++;
            public void FixedStep(World world, float deltaTime) { Steps++; LastDelta = deltaTime; }
            public void Render(World world, float alpha) { Renders++; LastAlpha = alpha; }
        }

        [UnityTest]
        public IEnumerator FlintHost_Run_DrivesAppOnRealFrames()
        {
            var go = new GameObject("Host");
            var host = go.AddComponent<FlintHost>();
            var app = new CountingApp();
            host.Run(app);
            Assert.Throws<InvalidOperationException>(() => host.Run(app));

            for (var i = 0; i < 30; i++) yield return null;

            Assert.GreaterOrEqual(app.Renders, 29);
            Assert.AreEqual(app.Steps, host.Loop.Tick);
            UnityEngine.Object.Destroy(go);
            yield return null;
            Assert.IsNull(host.Loop, "Destroying the host must dispose the loop.");
        }
    }
}
