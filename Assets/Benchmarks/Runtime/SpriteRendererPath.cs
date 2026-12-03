using Flint.Core;
using Unity.Burst;
using UnityEngine;
using UnityEngine.Jobs;

namespace Flint.Benchmarks
{
    /// <summary>
    /// The Unity baselines: one GameObject with a SpriteRenderer per sprite, moved by one Burst transform job and no
    /// script per object. C0 keeps the objects under one parent, as a scene is usually built; the job then runs on one
    /// thread. C1 spreads them over <see cref="Groups"/> roots, so Unity moves them in parallel.
    /// </summary>
    public sealed class SpriteRendererPath : IRenderPath
    {
        /// <summary>Roots of path C1: enough for every worker thread, few enough to cost nothing themselves.</summary>
        public const int Groups = 64;

        private readonly BenchWorld world;
        private readonly GameObject[] roots;
        private readonly UnityEngine.Sprite sprite;
        private TransformAccessArray transforms;

        private readonly bool underOneRoot;
        /// <summary>Creates one sprite object per entity of <paramref name="world"/>.</summary>
        public unsafe SpriteRendererPath(BenchWorld world, Texture2D texture, bool underOneRoot = true)
        {
            this.underOneRoot = underOneRoot;
            this.world = world;
            sprite = UnityEngine.Sprite.Create(texture, new Rect(0, 0, texture.width, texture.height), new Vector2(0.5f, 0.5f),
                texture.width, 0, SpriteMeshType.FullRect);
            roots = new GameObject[underOneRoot ? 1 : Mathf.Min(Groups, world.Count)];
            for (var i = 0; i < roots.Length; i++) roots[i] = new GameObject("SpriteRenderer baseline");
            var all = new Transform[world.Count];
            var sprites = world.Sprites.View();
            for (var i = 0; i < world.Count; i++)
            {
                var go = new GameObject("s");
                // Neighbours stay together, as sprites made together would.
                go.transform.SetParent(roots[(int)((long)i * roots.Length / world.Count)].transform, false);
                var renderer = go.AddComponent<SpriteRenderer>();
                renderer.sprite = sprite;
                var c = sprites.Data[i].Color;
                renderer.color = new Color32((byte)c, (byte)(c >> 8), (byte)(c >> 16), (byte)(c >> 24));
                renderer.sortingOrder = sprites.Data[i].Layer;
                all[i] = go.transform;
            }

            transforms = new TransformAccessArray(all);
        }

        /// <inheritdoc />
        public string Name => underOneRoot ? "c0" : "c1";

        /// <inheritdoc />
        public double PrepareMs => 0;

        /// <inheritdoc />
        public void Render()
        {
            new CopyPositionsJob { Positions = world.Positions.View() }.Schedule(transforms).Complete();
        }

        /// <inheritdoc />
        public void Dispose()
        {
            transforms.Dispose();
            foreach (var root in roots) Destroy(root);
            Destroy(sprite);
        }

        private static void Destroy(Object target)
        {
            if (Application.isPlaying) Object.Destroy(target);
            else Object.DestroyImmediate(target);
        }

        // Sprites and positions were added in the same order, so dense slot i is transform i.
        [BurstCompile(CompileSynchronously = true)]
        private struct CopyPositionsJob : IJobParallelForTransform
        {
            public ComponentView<Position2D> Positions;

            public unsafe void Execute(int index, TransformAccess transform)
            {
                var p = Positions.Data[index].Value;
                transform.position = new Vector3(p.x, p.y, 0);
            }
        }
    }
}
