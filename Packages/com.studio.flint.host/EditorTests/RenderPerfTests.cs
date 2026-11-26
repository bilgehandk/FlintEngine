using System;
using Flint.Core;
using Flint.TestSupport;
using NUnit.Framework;
using Unity.Mathematics;
using Unity.PerformanceTesting;
using UnityEngine;

namespace Flint.Host.EditorTests
{
    public sealed class RenderPerfTests
    {
        // Whole main thread cost of drawing: prepare, mesh upload and submission, all sprites visible.
        [Test, Performance, Category("Performance")]
        public void Render_PrepareUploadAndSubmit50k()
        {
            const int count = 50000;
            using var world = new World(count);
            var sprites = world.Register<Sprite2D>(count);
            var positions = world.Register<Position2D>(count);
            using var table = new SpriteTable(1);
            using var queue = new SpriteRenderQueue(count);
            var material = new Material(Shader.Find(SpriteMeshRenderer.ShaderName));
            using var renderer = new SpriteMeshRenderer(material);
            var sprite = table.Add(new SpriteInfo { Uv = new float4(0, 0, 1, 1), Size = 1, Pivot = 0.5f });
            var random = new FlintRandom(1);
            for (var i = 0; i < count; i++)
            {
                var e = world.CreateEntity();
                positions.Add(e, new Position2D { Value = new float2(random.NextFloat(-50, 50), random.NextFloat(-50, 50)) });
                sprites.Add(e, new Sprite2D { Sprite = sprite, Color = uint.MaxValue, Scale = 1, Layer = (short)(i % 4) });
            }

            var view = new Rect2D(-100, 100);
            Action draw = () =>
            {
                queue.Prepare(sprites, positions, table, view);
                renderer.Draw(queue);
            };
            try
            {
                PerfGate.Measure("render.draw.50k", 4.0, draw, samples: 100);
                Assert.AreEqual(4, renderer.ChunkCount);
            }
            finally
            {
                UnityEngine.Object.DestroyImmediate(material);
            }
        }
    }
}
