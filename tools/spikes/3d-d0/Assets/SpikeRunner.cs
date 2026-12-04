// Throwaway measurement for the 3D plan (Docs/handoff/D-3d-plan.md, phase D0). Not part of the engine.
using System;
using System.Collections;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Text;
using Unity.Burst;
using Unity.Collections;
using Unity.Jobs;
using Unity.Mathematics;
using Unity.Profiling;
using UnityEngine;
using UnityEngine.Networking;
using UnityEngine.Rendering;

public sealed class SpikeRunner : MonoBehaviour
{
    private const int MeshCount = 8;
    private const int Warmup = 120;
    private const int Frames = 600;

    public Material MeshMaterial;
    public Material SpriteMaterial;

    private readonly Mesh[] meshes = new Mesh[MeshCount];
    private readonly StringBuilder report = new StringBuilder();
    private Camera view;
    private ProfilerRecorder gc, draws, triangleCounter;

    [BurstCompile(CompileSynchronously = true)]
    private struct PrepareJob : IJob
    {
        [ReadOnly] public NativeArray<float3> Positions;
        [ReadOnly] public NativeArray<float4> Colors;
        [ReadOnly] public NativeArray<float4> Planes;
        public NativeArray<float4x4> Matrices;
        public NativeArray<Vector4> Sorted;
        public NativeArray<int> Starts;
        public NativeArray<int> Counts;
        public NativeArray<byte> Visible;
        public float Time;
        public float Scale;

        public void Execute()
        {
            for (var m = 0; m < MeshCount; m++) Counts[m] = 0;
            var radius = Scale * 0.5f;
            for (var i = 0; i < Positions.Length; i++)
            {
                var inside = true;
                for (var p = 0; p < Planes.Length; p++)
                    inside &= math.dot(Planes[p].xyz, Positions[i]) + Planes[p].w >= -radius;
                Visible[i] = (byte)(inside ? 1 : 0);
                if (inside) Counts[i % MeshCount]++;
            }

            var total = 0;
            for (var m = 0; m < MeshCount; m++)
            {
                Starts[m] = total;
                total += Counts[m];
                Counts[m] = 0;
            }

            for (var i = 0; i < Positions.Length; i++)
            {
                if (Visible[i] == 0) continue;
                var m = i % MeshCount;
                var at = Starts[m] + Counts[m]++;
                var rotation = quaternion.Euler(Time + i * 0.01f, Time * 0.7f + i * 0.02f, 0);
                Matrices[at] = float4x4.TRS(Positions[i], rotation, new float3(Scale));
                Sorted[at] = Colors[i];
            }
        }
    }

    private sealed class Scene : IDisposable
    {
        public NativeArray<float3> Positions;
        public NativeArray<float4> Colors;
        public NativeArray<float4> Planes;
        public NativeArray<float4x4> Matrices;
        public NativeArray<Vector4> Sorted;
        public NativeArray<int> Starts;
        public NativeArray<int> Counts;
        public NativeArray<byte> Visible;
        public readonly int Batch;
        public readonly bool Colored;
        public readonly float Scale;
        public Vector4[] Page;
        public MaterialPropertyBlock[] Blocks;
        public int Calls;
        public long JobTicks, ColorTicks, SubmitTicks;

        public Scene(int count, int batch, bool colored, float scale)
        {
            Batch = batch;
            Colored = colored;
            Scale = scale;
            Positions = new NativeArray<float3>(count, Allocator.Persistent);
            Colors = new NativeArray<float4>(count, Allocator.Persistent);
            Planes = new NativeArray<float4>(6, Allocator.Persistent);
            Matrices = new NativeArray<float4x4>(count, Allocator.Persistent);
            Sorted = new NativeArray<Vector4>(count, Allocator.Persistent);
            Starts = new NativeArray<int>(MeshCount, Allocator.Persistent);
            Counts = new NativeArray<int>(MeshCount, Allocator.Persistent);
            Visible = new NativeArray<byte>(count, Allocator.Persistent);
            Page = new Vector4[batch];
            // One block per possible call, made up front.
            Blocks = new MaterialPropertyBlock[count / batch + MeshCount];
            for (var i = 0; i < Blocks.Length; i++)
            {
                Blocks[i] = new MaterialPropertyBlock();
                Blocks[i].SetVectorArray(ColorId, Page);
            }
        }

        public void Dispose()
        {
            Positions.Dispose();
            Colors.Dispose();
            Planes.Dispose();
            Matrices.Dispose();
            Sorted.Dispose();
            Starts.Dispose();
            Counts.Dispose();
            Visible.Dispose();
        }
    }

    private static readonly int ColorId = Shader.PropertyToID("_Color");
    private static readonly Plane[] FrustumPlanes = new Plane[6];

    private void Draw(Scene scene, float time)
    {
        GeometryUtility.CalculateFrustumPlanes(view, FrustumPlanes);
        for (var i = 0; i < 6; i++)
            scene.Planes[i] = new float4(FrustumPlanes[i].normal.x, FrustumPlanes[i].normal.y, FrustumPlanes[i].normal.z, FrustumPlanes[i].distance);

        var started = Stopwatch.GetTimestamp();
        new PrepareJob
        {
            Positions = scene.Positions, Colors = scene.Colors, Planes = scene.Planes, Matrices = scene.Matrices,
            Sorted = scene.Sorted, Starts = scene.Starts, Counts = scene.Counts, Visible = scene.Visible, Time = time, Scale = scene.Scale,
        }.Run();
        scene.JobTicks += Stopwatch.GetTimestamp() - started;

        var parameters = new RenderParams(MeshMaterial)
        {
            worldBounds = new Bounds(Vector3.zero, Vector3.one * 1000),
            shadowCastingMode = ShadowCastingMode.Off,
            receiveShadows = false,
        };
        var matrices = scene.Matrices.Reinterpret<Matrix4x4>();
        var call = 0;
        for (var m = 0; m < MeshCount; m++)
        {
            for (var done = 0; done < scene.Counts[m]; done += scene.Batch, call++)
            {
                var start = scene.Starts[m] + done;
                var count = Math.Min(scene.Batch, scene.Counts[m] - done);
                started = Stopwatch.GetTimestamp();
                if (scene.Colored)
                {
                    NativeArray<Vector4>.Copy(scene.Sorted, start, scene.Page, 0, count);
                    scene.Blocks[call].SetVectorArray(ColorId, scene.Page);
                    parameters.matProps = scene.Blocks[call];
                }

                var copied = Stopwatch.GetTimestamp();
                scene.ColorTicks += copied - started;
                Graphics.RenderMeshInstanced(parameters, meshes[m], 0, matrices, count, start);
                scene.SubmitTicks += Stopwatch.GetTimestamp() - copied;
            }
        }

        scene.Calls = call;
    }

    private IEnumerator Start()
    {
        view = GetComponent<Camera>();
        Application.targetFrameRate = -1;
        QualitySettings.vSyncCount = 0;
        for (var m = 0; m < MeshCount; m++) meshes[m] = Sphere(16 - m % 4, 16 - m / 4);
        gc = ProfilerRecorder.StartNew(ProfilerCategory.Memory, "GC Allocated In Frame");
        draws = ProfilerRecorder.StartNew(ProfilerCategory.Render, "Draw Calls Count");
        triangleCounter = ProfilerRecorder.StartNew(ProfilerCategory.Render, "Triangles Count");

        report.Append("{\"results\":[{\"path\":\"d0\"");
        Add("platform", Application.platform.ToString());
        Add("device", SystemInfo.graphicsDeviceType.ToString());
        Add("instancing", SystemInfo.supportsInstancing.ToString());
        Add("compute", SystemInfo.supportsComputeShaders.ToString());
        Add("development", UnityEngine.Debug.isDebugBuild.ToString());
        Add("burst", BurstCompiler.IsEnabled.ToString());
        Add("stopwatchHz", Stopwatch.Frequency.ToString(CultureInfo.InvariantCulture));
        var triangles = new StringBuilder();
        foreach (var mesh in meshes) triangles.Append(mesh.triangles.Length / 3).Append(' ');
        Add("triangles", triangles.ToString().Trim());

        yield return CheckGrid(511, "grid511");
        yield return CheckGrid(1023, "grid1023");
        yield return CheckDepthAndOverlay();

        yield return Measure(1000, 511, false, "n1000");
        yield return Measure(5000, 511, false, "n5000");
        yield return Measure(5000, 511, true, "n5000color");
        yield return Measure(5000, 1023, true, "n5000color1023");

        report.Append("}]}");
        yield return Send(report.ToString());
        Application.Quit();
    }

    // 100 by 50 cells of ten pixels, one instance each: every cell must show its own colour.
    private IEnumerator CheckGrid(int batch, string name)
    {
        var target = new RenderTexture(1000, 500, 24);
        view.targetTexture = target;
        view.orthographic = true;
        view.orthographicSize = 25;
        view.aspect = 2;
        view.transform.SetPositionAndRotation(new Vector3(50, 25, -50), Quaternion.identity);
        var picture = new Texture2D(1000, 500, TextureFormat.RGBA32, false);
        string failure = null;
        using (var scene = new Scene(5000, batch, true, 0.9f))
        {
            for (var i = 0; i < 5000; i++)
            {
                int x = i % 100, y = i / 100;
                scene.Positions[i] = new float3(x + 0.5f, y + 0.5f, 0);
                scene.Colors[i] = new float4(x * 37 % 256 / 255f, y * 91 % 256 / 255f, (i % MeshCount * 32 + 16) / 255f, 1);
            }

            for (var frame = 0; frame < 3; frame++)
            {
                try
                {
                    Draw(scene, 0);
                }
                catch (Exception exception)
                {
                    failure = exception.GetType().Name;
                }

                yield return new WaitForEndOfFrame();
                if (frame == 2) Read(target, picture);
                yield return null;
            }

            var wrong = 0;
            for (var i = 0; i < 5000; i++)
            {
                var seen = (Color32)picture.GetPixel(i % 100 * 10 + 5, i / 100 * 10 + 5);
                var want = scene.Colors[i];
                if (math.abs(seen.r - want.x * 255) > 3 || math.abs(seen.g - want.y * 255) > 3 || math.abs(seen.b - want.z * 255) > 3) wrong++;
            }

            Add(name, failure ?? $"wrong {wrong} of 5000, calls {scene.Calls}");
        }

        view.targetTexture = null;
        Destroy(target);
        Destroy(picture);
    }

    // A near mesh drawn first stays in front of a far one drawn later, and a Flint sprite lies over both.
    private IEnumerator CheckDepthAndOverlay()
    {
        var target = new RenderTexture(200, 100, 24);
        view.targetTexture = target;
        view.orthographic = true;
        view.orthographicSize = 5;
        view.aspect = 2;
        view.transform.SetPositionAndRotation(new Vector3(0, 0, -20), Quaternion.identity);
        var picture = new Texture2D(200, 100, TextureFormat.RGBA32, false);
        var quad = Quad();
        var near = new MaterialPropertyBlock();
        var far = new MaterialPropertyBlock();
        near.SetVectorArray(ColorId, new[] { new Vector4(0, 1, 0, 1) });
        far.SetVectorArray(ColorId, new[] { new Vector4(0, 0, 1, 1) });
        var one = new NativeArray<Matrix4x4>(1, Allocator.Persistent);
        for (var frame = 0; frame < 3; frame++)
        {
            var parameters = new RenderParams(MeshMaterial) { worldBounds = new Bounds(Vector3.zero, Vector3.one * 100), matProps = near };
            one[0] = Matrix4x4.TRS(new Vector3(0, 0, 0), Quaternion.identity, Vector3.one * 6);
            Graphics.RenderMeshInstanced(parameters, meshes[0], 0, one);
            parameters.matProps = far;
            one[0] = Matrix4x4.TRS(new Vector3(0, 0, 8), Quaternion.identity, Vector3.one * 9);
            Graphics.RenderMeshInstanced(parameters, meshes[0], 0, one);
            // Behind both meshes in depth, to the left of the middle.
            var sprite = new RenderParams(SpriteMaterial) { worldBounds = new Bounds(Vector3.zero, Vector3.one * 100) };
            Graphics.RenderMesh(sprite, quad, 0, Matrix4x4.TRS(new Vector3(-1.5f, 0, 15), Quaternion.identity, Vector3.one));
            yield return new WaitForEndOfFrame();
            if (frame == 2) Read(target, picture);
            yield return null;
        }

        var middle = (Color32)picture.GetPixel(100, 50);
        var covered = (Color32)picture.GetPixel(85, 50);
        Add("depth", middle.g > 250 && middle.b < 5 ? "ok" : $"failed {middle}");
        Add("overlay", covered.r > 250 && covered.g < 5 ? "ok" : $"failed {covered}");
        one.Dispose();
        view.targetTexture = null;
        Destroy(target);
        Destroy(picture);
    }

    private IEnumerator Measure(int count, int batch, bool colored, string name)
    {
        view.orthographic = false;
        view.ResetAspect();
        view.fieldOfView = 60;
        view.farClipPlane = 500;
        view.transform.SetPositionAndRotation(new Vector3(0, 0, -60), Quaternion.identity);
        var scene = new Scene(count, batch, colored, 0.8f);
        var random = new Unity.Mathematics.Random(7);
        for (var i = 0; i < count; i++)
        {
            scene.Positions[i] = random.NextFloat3(new float3(-30, -17, -5), new float3(30, 17, 25));
            scene.Colors[i] = new float4(random.NextFloat3(0.2f, 1), 1);
        }

        var total = new double[Frames];
        var job = new double[Frames];
        var color = new double[Frames];
        var submit = new double[Frames];
        var frames = new double[Frames];
        var timings = new FrameTiming[1];
        double renderThread = 0, gpu = 0;
        int timed = 0, allocatingFrames = 0;
        long allocated = gc.Valid ? 0 : -1, canary = -1, drawn = -1, submitted = -1;
        double covered = 0;
        byte[] kept = null;
        var milliseconds = 1000.0 / Stopwatch.Frequency;
        var time = 0f;
        for (var frame = -Warmup; frame < Frames + 3; frame++)
        {
            scene.JobTicks = scene.ColorTicks = scene.SubmitTicks = 0;
            time += 0.016f;
            Draw(scene, time);
            if (frame >= 0 && frame < Frames)
            {
                job[frame] = scene.JobTicks * milliseconds;
                color[frame] = scene.ColorTicks * milliseconds;
                submit[frame] = scene.SubmitTicks * milliseconds;
                total[frame] = job[frame] + color[frame] + submit[frame];
                frames[frame] = Time.unscaledDeltaTime * 1000.0;
                if (frame > 0 && gc.Valid)
                {
                    allocated = Math.Max(allocated, gc.LastValue);
                    if (gc.LastValue > 0) allocatingFrames++;
                }
                if (draws.Valid) drawn = draws.LastValue;
                if (triangleCounter.Valid) submitted = triangleCounter.LastValue;
                FrameTimingManager.CaptureFrameTimings();
                if (FrameTimingManager.GetLatestTimings(1, timings) == 1)
                {
                    renderThread += timings[0].cpuRenderThreadFrameTime;
                    gpu += timings[0].gpuFrameTime;
                    timed++;
                }
            }

            if (frame == Frames + 2)
            {
                yield return new WaitForEndOfFrame();
                covered = Covered(name);
            }

            // Proves that the allocation counter sees an allocation at all.
            if (frame == Frames) kept = new byte[65536];
            if (frame == Frames + 1 && gc.Valid) canary = gc.LastValue;
            yield return null;
        }

        GC.KeepAlive(kept);
        Add(name, string.Format(CultureInfo.InvariantCulture,
            "instances {0}, calls {1}, drawCounter {2}, cpuMs median {3:F3} p95 {4:F3}, jobMs {5:F3}, colorMs {6:F3}, submitMs {7:F3}, " +
            "frameMs {8:F3}, renderThreadMs {9:F3}, gpuMs {10:F3}, gcMaxBytes {11}, gcCanary {12}, triangleCounter {13}, screen {14}x{15} covered {16:F3}, allocatingFrames {17}",
            count, scene.Calls, drawn, Percentile(total, 0.5), Percentile(total, 0.95), Percentile(job, 0.5), Percentile(color, 0.5),
            Percentile(submit, 0.5), Percentile(frames, 0.5), timed > 0 ? renderThread / timed : -1, timed > 0 ? gpu / timed : -1,
            allocated, canary, submitted, Screen.width, Screen.height, covered, allocatingFrames));
        // Coarse browser clocks make single frames jump; the mean does not.
        Add(name + "Mean", Mean(total).ToString("F3", CultureInfo.InvariantCulture));
        scene.Dispose();
    }

    // The share of the screen the measured scene painted: proof that it was really drawn.
    private static double Covered(string name)
    {
        var shot = new Texture2D(Screen.width, Screen.height, TextureFormat.RGBA32, false);
        shot.ReadPixels(new Rect(0, 0, Screen.width, Screen.height), 0, 0);
        var lit = 0;
        var pixels = shot.GetPixels32();
        foreach (var pixel in pixels)
            if (pixel.r + pixel.g + pixel.b > 30) lit++;
        var arguments = Environment.GetCommandLineArgs();
        var at = Array.IndexOf(arguments, "-spikeOut");
        if (at >= 0) File.WriteAllBytes(Path.Combine(Path.GetDirectoryName(arguments[at + 1]), name + ".png"), shot.EncodeToPNG());
        Destroy(shot);
        return (double)lit / pixels.Length;
    }

    private static double Percentile(double[] values, double at)
    {
        var sorted = (double[])values.Clone();
        Array.Sort(sorted);
        return sorted[(int)((sorted.Length - 1) * at)];
    }

    private static double Mean(double[] values)
    {
        double sum = 0;
        foreach (var value in values) sum += value;
        return sum / values.Length;
    }

    private static void Read(RenderTexture from, Texture2D into)
    {
        var before = RenderTexture.active;
        RenderTexture.active = from;
        into.ReadPixels(new Rect(0, 0, from.width, from.height), 0, 0);
        into.Apply();
        RenderTexture.active = before;
    }

    private void Add(string key, string value)
    {
        report.Append(",\"").Append(key).Append("\":\"").Append(value.Replace("\"", "'")).Append('"');
        UnityEngine.Debug.Log($"FLINT_SPIKE {key}: {value}");
    }

    private IEnumerator Send(string json)
    {
        if (Application.platform == RuntimePlatform.WebGLPlayer)
        {
            var address = new Uri(Application.absoluteURL);
            using var request = UnityWebRequest.Put(new Uri(address, "result?run=1"), json);
            yield return request.SendWebRequest();
            yield break;
        }

        var arguments = Environment.GetCommandLineArgs();
        var at = Array.IndexOf(arguments, "-spikeOut");
        if (at >= 0) File.WriteAllText(arguments[at + 1], json);
    }

    private static Mesh Sphere(int slices, int stacks)
    {
        var vertices = new Vector3[(slices + 1) * (stacks + 1)];
        var colors = new Color32[vertices.Length];
        var indices = new int[slices * (stacks - 1) * 6];
        for (var s = 0; s <= stacks; s++)
        for (var i = 0; i <= slices; i++)
        {
            float v = math.PI * s / stacks, u = 2 * math.PI * i / slices;
            vertices[s * (slices + 1) + i] = 0.5f * new Vector3(math.sin(v) * math.cos(u), math.cos(v), math.sin(v) * math.sin(u));
            colors[s * (slices + 1) + i] = new Color32(255, 255, 255, 255);
        }

        var next = 0;
        for (var s = 0; s < stacks; s++)
        for (var i = 0; i < slices; i++)
        {
            int a = s * (slices + 1) + i, b = a + slices + 1;
            if (s != 0)
            {
                indices[next++] = a;
                indices[next++] = a + 1;
                indices[next++] = b;
            }

            if (s != stacks - 1)
            {
                indices[next++] = a + 1;
                indices[next++] = b + 1;
                indices[next++] = b;
            }
        }

        return new Mesh { vertices = vertices, colors32 = colors, triangles = indices };
    }

    private static Mesh Quad() => new Mesh
    {
        vertices = new[] { new Vector3(-0.5f, -0.5f), new Vector3(-0.5f, 0.5f), new Vector3(0.5f, 0.5f), new Vector3(0.5f, -0.5f) },
        colors32 = new[] { new Color32(255, 0, 0, 255), new Color32(255, 0, 0, 255), new Color32(255, 0, 0, 255), new Color32(255, 0, 0, 255) },
        uv = new[] { Vector2.zero, Vector2.up, Vector2.one, Vector2.right },
        triangles = new[] { 0, 1, 2, 0, 2, 3 },
    };
}
