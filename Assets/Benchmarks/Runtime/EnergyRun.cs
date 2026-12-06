using System;
using System.Collections;
using Flint.Core;
using Unity.Mathematics;
using UnityEngine;
using UnityEngine.Rendering;

namespace Flint.Benchmarks
{
    /// <summary>
    /// A long run that shows what a way of drawing costs a battery and a chip: a mixed scene of 20,000 sprites that
    /// moves for one second in six, as a card game does between two moves. Modes: <c>every</c> draws every frame at the
    /// display's rate, <c>capped30</c> draws every frame at 30, <c>changed</c> draws every frame while something moves and
    /// twice a second while nothing does (<c>OnDemandRendering</c>: Unity renders no frame in between). Every thirty seconds one line goes to the log: the battery, its state, the
    /// heat and what the frames cost. The phone has to be off its charger for the battery to mean anything.
    /// </summary>
    public static class EnergyRun
    {
        private const int Sprites = 20000;
        private const float BusySeconds = 1, CycleSeconds = 6;
        private const float WindowSeconds = 30;

        /// <summary>Runs <paramref name="mode"/> for <paramref name="seconds"/>.</summary>
        public static IEnumerator Run(string mode, float seconds, Func<BenchWorld, IRenderPath> create, Camera camera)
        {
            if (mode != "every" && mode != "capped30" && mode != "changed") throw new ArgumentException(mode, nameof(mode));
            var refresh = Mathf.CeilToInt((float)Screen.currentResolution.refreshRateRatio.value);
            Application.targetFrameRate = mode == "capped30" ? 30 : refresh;
            var view = Rect2D.FromCamera(float2.zero, camera.orthographicSize, camera.aspect);
            var world = new BenchWorld(Sprites, view, mixed: true);
            var path = create(world);
            var started = Time.realtimeSinceStartup;
            var windowStart = started;
            double cpu = 0, gpu = 0;
            var frames = 0;
            var drawn = 0;
            var first = SystemInfo.batteryLevel;
            Debug.Log($"FLINT_ENERGY start mode={mode} battery={first:0.00} status={SystemInfo.batteryStatus} thermal={DeviceState.Thermal} lowpower={DeviceState.LowPower} refresh={refresh}");
            var timing = new FrameTiming[1];
            while (Time.realtimeSinceStartup - started < seconds)
            {
                var now = Time.realtimeSinceStartup - started;
                var busy = now % CycleSeconds < BusySeconds;
                if (busy) world.Step(1f / 60);
                // Between two moves a game that draws on change lets the picture stand: Unity renders no frame at all,
                // and what is submitted in a frame that is not rendered would be lost.
                if (mode == "changed") OnDemandRendering.renderFrameInterval = busy ? 1 : refresh / 2;
                var draw = mode != "changed" || OnDemandRendering.willCurrentFrameRender;
                if (draw)
                {
                    path.Render();
                    drawn++;
                }

                FrameTimingManager.CaptureFrameTimings();
                if (FrameTimingManager.GetLatestTimings(1, timing) == 1)
                {
                    cpu += timing[0].cpuMainThreadFrameTime;
                    gpu += timing[0].gpuFrameTime;
                    frames++;
                }

                if (Time.realtimeSinceStartup - windowStart >= WindowSeconds)
                {
                    Debug.Log($"FLINT_ENERGY t={now:0} battery={SystemInfo.batteryLevel:0.00} status={SystemInfo.batteryStatus} thermal={DeviceState.Thermal} " +
                              $"drawn={drawn / WindowSeconds:0.0}/s cpu={cpu / Math.Max(1, frames):0.00}ms gpu={gpu / Math.Max(1, frames):0.00}ms");
                    windowStart = Time.realtimeSinceStartup;
                    cpu = gpu = 0;
                    frames = drawn = 0;
                }

                yield return null;
            }

            Debug.Log($"FLINT_ENERGY done mode={mode} seconds={seconds:0} battery={SystemInfo.batteryLevel:0.00} from={first:0.00} thermal={DeviceState.Thermal}");
            path.Dispose();
            world.Dispose();
        }
    }
}
