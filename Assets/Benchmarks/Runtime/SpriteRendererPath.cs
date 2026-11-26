using Flint.Core;
using Unity.Burst;
using UnityEngine;
using UnityEngine.Jobs;

namespace Flint.Benchmarks
{
    /// <summary>
    /// Path C, the Unity baseline: one GameObject with a SpriteRenderer per sprite.
    /// Positions are copied with a Burst transform job, the fastest way Unity offers, so this is the baseline's best case.
    /// </summary>
    public sealed class SpriteRendererPath : IRenderPath
    {
        private readonly BenchWorld world;
        private readonly GameObject root;
        private readonly UnityEngine.Sprite sprite;
        private TransformAccessArray transforms;

        /// <summary>Creates one sprite object per entity of <paramref name="world"/>.</summary>
        public unsafe SpriteRendererPath(BenchWorld world, Texture2D texture)
        {
            this.world = world;
            sprite = UnityEngine.Sprite.Create(texture, new Rect(0, 0, texture.width, texture.height), new Vector2(0.5f, 0.5f),
                texture.width, 0, SpriteMeshType.FullRect);
            root = new GameObject("SpriteRenderer baseline");
            var all = new Transform[world.Count];
            var sprites = world.Sprites.View();
            for (var i = 0; i < world.Count; i++)
            {
                var go = new GameObject("s");
                go.transform.SetParent(root.transform, false);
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
        public string Name => "spriterenderer";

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
            Destroy(root);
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
