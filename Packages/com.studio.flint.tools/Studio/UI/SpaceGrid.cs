using System;
using System.Collections.Generic;
using Unity.Mathematics;
using UnityEngine;
using UnityEngine.Rendering;

namespace Flint.Studio
{
    // Where the lines of the ground grid lie: this many on each side of the middle, a step apart.
    internal readonly struct GridPlan : IEquatable<GridPlan>
    {
        private const int MostLines = 40;

        public readonly float2 Middle;
        public readonly float Step;
        public readonly int Count;

        // Covers what the view looks at, coarser the farther away it is.
        public GridPlan(float3 target, float distance, float snap)
        {
            var step = snap > 0 ? math.max(snap, 0.25f) : 1;
            var reach = math.clamp(distance, 5, 5000);
            while (2 * reach / step > MostLines) step *= 2;
            Step = step;
            Middle = math.round(target.xz / step) * step;
            Count = (int)math.ceil(reach / step);
        }

        public bool Equals(GridPlan other) => Middle.Equals(other.Middle) && Step == other.Step && Count == other.Count;
    }

    // Lines on the level ground, drawn into the picture of space after its meshes: whatever stands in front hides them.
    internal sealed class SpaceGrid : IDisposable
    {
        private readonly List<Vector3> points = new List<Vector3>();
        private readonly List<Color> colors = new List<Color>();
        private readonly List<int> indices = new List<int>();
        private Material material;
        private Mesh mesh;
        private GridPlan built;

        public void Record(CommandBuffer commands, in GridPlan plan)
        {
            if (material == null) material = CreateMaterial();
            if (mesh == null) mesh = new Mesh { name = "Flint Studio grid", hideFlags = HideFlags.HideAndDontSave };
            else if (built.Equals(plan))
            {
                commands.DrawMesh(mesh, Matrix4x4.identity, material);
                return;
            }

            Build(plan);
            commands.DrawMesh(mesh, Matrix4x4.identity, material);
        }

        public void Dispose()
        {
            Destroy(mesh);
            Destroy(material);
        }

        private void Build(in GridPlan plan)
        {
            points.Clear();
            colors.Clear();
            indices.Clear();
            var reach = plan.Count * plan.Step;
            for (var i = -plan.Count; i <= plan.Count; i++)
            {
                var x = plan.Middle.x + i * plan.Step;
                var z = plan.Middle.y + i * plan.Step;
                Line(new Vector3(x, 0, plan.Middle.y - reach), new Vector3(x, 0, plan.Middle.y + reach), math.abs(x) < plan.Step / 2);
                Line(new Vector3(plan.Middle.x - reach, 0, z), new Vector3(plan.Middle.x + reach, 0, z), math.abs(z) < plan.Step / 2);
            }

            mesh.Clear();
            mesh.SetVertices(points);
            mesh.SetColors(colors);
            mesh.SetIndices(indices, MeshTopology.Lines, 0);
            built = plan;
        }

        // The two lines through the origin stand out. A line here is one pixel wide, hence stronger than those of the
        // flat view, which are one point wide.
        private void Line(Vector3 from, Vector3 to, bool axis)
        {
            var color = new Color(1, 1, 1, axis ? 0.5f : 0.13f);
            indices.Add(points.Count);
            indices.Add(points.Count + 1);
            points.Add(from);
            points.Add(to);
            colors.Add(color);
            colors.Add(color);
        }

        private static Material CreateMaterial() =>
            new Material(Resources.Load<Shader>("FlintStudio/Grid")) { hideFlags = HideFlags.HideAndDontSave };

        private static void Destroy(UnityEngine.Object created)
        {
            if (created == null) return;
            if (Application.isPlaying) UnityEngine.Object.Destroy(created);
            else UnityEngine.Object.DestroyImmediate(created);
        }
    }
}
