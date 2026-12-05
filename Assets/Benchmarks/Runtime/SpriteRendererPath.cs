using Flint.Core;
using Unity.Burst;
using UnityEngine;
using UnityEngine.Jobs;

namespace Flint.Benchmarks
{
    /// <summary>
    /// The Unity baselines: one GameObject with a SpriteRenderer per sprite, moved by one Burst transform job and no
    /// script per object. Only the sprites that move are in that job; one loop gives an animated sprite its new frame
    /// when it changes. C0 keeps the objects under one parent, as a scene is usually built; the job then runs on one
    /// thread. C1 spreads them over <see cref="Groups"/> roots, so Unity moves them in parallel.
    /// </summary>
    public sealed class SpriteRendererPath : IRenderPath
    {
        /// <summary>Roots of path C1: enough for every worker thread, few enough to cost nothing themselves.</summary>
        public const int Groups = 64;

        private readonly BenchWorld world;
        private readonly GameObject[] roots;
        private readonly UnityEngine.Sprite[] frames;
        private readonly UnityEngine.SpriteRenderer[] animated;
        private readonly int[] shown;
        private TransformAccessArray transforms;

        private readonly bool underOneRoot;
        /// <summary>Creates one sprite object per entity of <paramref name="world"/>.</summary>
        public unsafe SpriteRendererPath(BenchWorld world, Texture2D texture, bool underOneRoot = true)
        {
            this.underOneRoot = underOneRoot;
            this.world = world;
            // One Unity sprite for each frame of the scene's table, a unit wide each.
            var table = world.Table.AsArray();
            frames = new UnityEngine.Sprite[table.Length];
            for (var i = 0; i < table.Length; i++)
            {
                var uv = table[i].Uv;
                var width = (uv.z - uv.x) * texture.width;
                frames[i] = UnityEngine.Sprite.Create(texture, new Rect(uv.x * texture.width, uv.y * texture.height, width, (uv.w - uv.y) * texture.height),
                    new Vector2(0.5f, 0.5f), width, 0, SpriteMeshType.FullRect);
            }

            animated = new UnityEngine.SpriteRenderer[world.Animations.Count];
            shown = new int[world.Animations.Count];
            roots = new GameObject[underOneRoot ? 1 : Mathf.Min(Groups, world.Count)];
            for (var i = 0; i < roots.Length; i++) roots[i] = new GameObject("SpriteRenderer baseline");
            var moving = new Transform[world.Movers];
            var sprites = world.Sprites.View();
            for (var i = 0; i < world.Count; i++)
            {
                var go = new GameObject("s");
                // Neighbours stay together, as sprites made together would; the movers are spread over every root.
                var group = i < world.Movers ? (long)i * roots.Length / world.Movers
                    : (long)(i - world.Movers) * roots.Length / (world.Count - world.Movers);
                go.transform.SetParent(roots[(int)group].transform, false);
                var renderer = go.AddComponent<SpriteRenderer>();
                var frame = sprites.Data[i].Sprite.Value - 1;
                renderer.sprite = frames[frame];
                var c = sprites.Data[i].Color;
                renderer.color = new Color32((byte)c, (byte)(c >> 8), (byte)(c >> 16), (byte)(c >> 24));
                renderer.sortingOrder = sprites.Data[i].Layer;
                var position = world.Positions.View().Data[i].Value;
                go.transform.position = new Vector3(position.x, position.y, 0);
                if (i < world.Movers) moving[i] = go.transform;
                else if (i - world.Movers < animated.Length)
                {
                    animated[i - world.Movers] = renderer;
                    shown[i - world.Movers] = frame;
                }
            }

            transforms = new TransformAccessArray(moving);
        }

        /// <inheritdoc />
        public string Name => underOneRoot ? "c0" : "c1";

        /// <inheritdoc />
        public double PrepareMs => 0;

        /// <inheritdoc />
        public unsafe void Render()
        {
            var sprites = world.Sprites.View();
            for (var i = 0; i < animated.Length; i++)
            {
                var frame = sprites.Data[world.Movers + i].Sprite.Value - 1;
                if (frame == shown[i]) continue;
                shown[i] = frame;
                animated[i].sprite = frames[frame];
            }

            new CopyPositionsJob { Positions = world.Positions.View() }.Schedule(transforms).Complete();
        }

        /// <inheritdoc />
        public void Dispose()
        {
            transforms.Dispose();
            foreach (var root in roots) Destroy(root);
            foreach (var frame in frames) Destroy(frame);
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
