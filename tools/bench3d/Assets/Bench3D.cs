// Measures the engine's 3D stage in a player: turning, interpolated meshes, prepared and submitted every frame.
// Built into a project of its own by tools/bench3d.sh; not part of the engine.
using System;
using System.Collections;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Text;
using Flint.Core;
using Flint.Core3D;
using Flint.Host3D;
using Unity.Burst;
using Unity.Jobs;
using Unity.Mathematics;
using Unity.Profiling;
using UnityEngine;
using UnityEngine.Networking;

public sealed class Bench3D : MonoBehaviour
{
    private const int Warmup = 120;
    private const int Frames = 600;
    private static readonly int[] Counts = { 1000, 5000 };
    private static readonly string[] Models =
        { "jewel3d-amber", "jewel3d-emerald", "jewel3d-ruby", "jewel3d-sapphire", "jewel3d-tile", "jewel3d-topaz" };

    public Camera View;

    [BurstCompile]
    private struct SpinJob : IJob
    {
        public ComponentView<Rotation3D> Rotations;
        public float Radians;

        public unsafe void Execute()
        {
            var turn = quaternion.RotateY(Radians);
            for (var i = 0; i < Rotations.Count; i++)
                Rotations.Data[i].Value = math.normalize(math.mul(turn, Rotations.Data[i].Value));
        }
    }

    private IEnumerator Start()
    {
        QualitySettings.vSyncCount = 0;
        Application.targetFrameRate = -1;
        Application.runInBackground = true;
        var web = Application.platform == RuntimePlatform.WebGLPlayer;
        yield return new WaitForSecondsRealtime(5);

        var stage = new MeshStage(Models.Length, 8192);
        var meshes = new MeshId[Models.Length];
        var triangles = new int[Models.Length];
        for (var i = 0; i < Models.Length; i++)
        {
            var model = GlbReader.Read(Resources.Load<TextAsset>(Models[i]).bytes);
            meshes[i] = stage.AddMesh(Models[i], model.Mesh);
            triangles[i] = model.Mesh.Indices.Length / 3;
        }

        var gc = ProfilerRecorder.StartNew(ProfilerCategory.Memory, "GC Allocated In Frame");
        var draws = ProfilerRecorder.StartNew(ProfilerCategory.Render, "Draw Calls Count");
        // A counter that reads zero proves nothing until it has been seen to count.
        var canary = new byte[1 << 16];
        yield return null;
        var counts = gc.Valid && gc.LastValue >= canary.Length;

        var results = new StringBuilder();
        foreach (var count in Counts)
        {
            using var world = new World(count);
            var places = world.Register<Position3D>(count);
            var rotations = world.Register<Rotation3D>(count);
            var scales = world.Register<Scale3D>(count);
            var previous = world.Register<Previous3D>(count);
            var drawn = world.Register<Mesh3D>(count);
            var side = (int)math.ceil(math.sqrt(count));
            var most = 0;
            for (var i = 0; i < count; i++)
            {
                var entity = world.CreateEntity();
                var at = new float3((i % side - side * 0.5f) * 1.2f, 0, (i / side - side * 0.5f) * 1.2f);
                places.Add(entity, new Position3D { Value = at });
                rotations.Add(entity, new Rotation3D { Value = quaternion.RotateY(i * 0.1f) });
                scales.Add(entity, new Scale3D { Value = 0.9f });
                previous.Add(entity, new Previous3D { Position = at, Rotation = quaternion.identity, Scale = 0.9f });
                drawn.Add(entity, new Mesh3D { Mesh = meshes[i % meshes.Length], Color = uint.MaxValue });
                most = math.max(most, triangles[i % meshes.Length]);
            }

            var orbit = new OrbitView { Pitch = 0.9f };
            orbit.Frame(new float3(-side * 0.6f, -0.5f, -side * 0.6f), new float3(side * 0.6f, 0.5f, side * 0.6f), View.aspect);
            stage.View = orbit.Camera;

            var cpu = new List<double>(Frames);
            var intervals = new List<double>(Frames);
            var allocating = 0;
            long calls = -1;
            var watch = new System.Diagnostics.Stopwatch();
            var since = System.Diagnostics.Stopwatch.StartNew();
            for (var frame = 0; frame < Warmup + Frames; frame++)
            {
                var interval = since.Elapsed.TotalMilliseconds;
                since.Restart();
                watch.Restart();
                new SnapshotTransformsJob { Positions = places.View(), Rotations = rotations.View(), Scales = scales.View(), Previous = previous.View() }.Run();
                new SpinJob { Rotations = rotations.View(), Radians = 1f / 60 }.Run();
                stage.Prepare(world, 0.5f, View.aspect);
                stage.Present(View);
                var spent = watch.Elapsed.TotalMilliseconds;
                if (frame >= Warmup)
                {
                    cpu.Add(spent);
                    intervals.Add(interval);
                    if (counts && gc.LastValue > 0) allocating++;
                    if (draws.Valid) calls = draws.LastValue;
                }

                yield return null;
            }

            if (results.Length > 0) results.Append(',');
            results.Append("{\"path\":\"mesh\",\"count\":").Append(count)
                .Append(",\"visible\":").Append(stage.Queue.InstanceCount)
                .Append(",\"batches\":").Append(stage.Queue.BatchCount)
                .Append(",\"drawCalls\":").Append(calls)
                .Append(",\"largestMeshTriangles\":").Append(most)
                .Append(",\"cpuMedianMs\":").Append(Percentile(cpu, 0.5))
                .Append(",\"cpuP95Ms\":").Append(Percentile(cpu, 0.95))
                .Append(",\"frameMedianMs\":").Append(Percentile(intervals, 0.5))
                .Append(",\"allocatingFrames\":").Append(counts ? allocating : -1)
                .Append('}');
        }

        stage.Dispose();
        var json = "{\"unity\":\"" + Application.unityVersion + "\",\"platform\":\"" + Application.platform
            + "\",\"development\":" + (Debug.isDebugBuild ? "true" : "false") + ",\"frames\":" + Frames
            + ",\"screen\":\"" + Screen.width + "x" + Screen.height + "\",\"results\":[" + results + "]}";
        if (web)
        {
            using var send = UnityWebRequest.Put(new Uri(new Uri(Application.absoluteURL), "result?run=1"), json);
            yield return send.SendWebRequest();
        }
        else
        {
            var arguments = Environment.GetCommandLineArgs();
            File.WriteAllText(arguments[Array.IndexOf(arguments, "-benchOut") + 1], json);
        }

        gc.Dispose();
        draws.Dispose();
        Application.Quit(0);
    }

    private static string Percentile(List<double> values, double share)
    {
        var sorted = new List<double>(values);
        sorted.Sort();
        return sorted[(int)Math.Min(sorted.Count - 1, share * sorted.Count)].ToString("0.####", CultureInfo.InvariantCulture);
    }
}
