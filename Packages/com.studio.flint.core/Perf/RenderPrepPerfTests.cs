using System;
using Flint.TestSupport;
using NUnit.Framework;
using Unity.Mathematics;
using Unity.PerformanceTesting;

namespace Flint.Core.Perf
{
    public sealed class RenderPrepPerfTests
    {
        // All sprites visible is the worst case: nothing is culled.
        private static void Run(string name, int count, SpriteFlags flags, double budgetMs, bool interpolate = false, bool tilt = false,
            bool compact = false)
        {
            using var world = new World(count);
            var sprites = world.Register<Sprite2D>(count);
            var positions = world.Register<Position2D>(count);
            var previous = interpolate ? world.Register<PreviousPosition2D>(count) : null;
            var tilts = tilt ? world.Register<Tilt2D>(count) : null;
            using var table = new SpriteTable(1);
            using var queue = new SpriteRenderQueue(count) { WantsInstances = compact };
            var sprite = table.Add(new SpriteInfo { Uv = new float4(0, 0, 1, 1), Size = 1, Pivot = 0.5f });
            var random = new FlintRandom(1);
            for (var i = 0; i < count; i++)
            {
                var e = world.CreateEntity();
                positions.Add(e, new Position2D { Value = new float2(random.NextFloat(-50, 50), random.NextFloat(-50, 50)) });
                sprites.Add(e, new Sprite2D { Sprite = sprite, Color = uint.MaxValue, Scale = 1, Layer = (short)(i % 4), Flags = flags });
                previous?.Add(e, default);
                tilts?.Add(e, new Tilt2D { Angles = 0.5f });
            }

            queue.Tilts = tilts;
            // Half of the tilted sprites are turned away and show their back.
            if (tilt)
            {
                var backs = world.Register<Back2D>(count);
                for (var i = 0; i < count; i += 2)
                {
                    tilts.Get(tilts.EntityAt(i)).Angles = 2.5f;
                    backs.Add(tilts.EntityAt(i), new Back2D { Sprite = sprite });
                }

                queue.Backs = backs;
            }
            var view = new Rect2D(-100, 100);
            Action prepare = interpolate
                ? () => queue.Prepare(sprites, positions, table, view, previous, 0.5f)
                : (Action)(() => queue.Prepare(sprites, positions, table, view));
            PerfGate.Measure(name, budgetMs, prepare, samples: 100);
            Assert.AreEqual(count, queue.QuadCount);
        }

        [Test, Performance, Category("Performance")]
        public void Render_Prepare50k() => Run("render.prepare.50k", 50000, SpriteFlags.None, 4.0);

        [Test, Performance, Category("Performance")]
        public void Render_Prepare50kYSorted() => Run("render.prepare.50k.ysort", 50000, SpriteFlags.YSort, 4.0);

        // Records of 24 bytes instead of four vertices.
        [Test, Performance, Category("Performance")]
        public void Render_Prepare50kInstanced() => Run("render.prepare.50k.instanced", 50000, SpriteFlags.None, 4.0, compact: true);

        // Every sprite has a snapshot: the extra lookup and lerp must stay inside the same budget.
        [Test, Performance, Category("Performance")]
        public void Render_Prepare50kInterpolated() =>
            Run("render.prepare.50k.interpolated", 50000, SpriteFlags.YSort, 4.0, interpolate: true);

        // Every sprite is nine sliced or every sprite is masked, the worst case of each.
        private static void RunShaped(string name, int count, bool slice, int quadsPerSprite, double budgetMs)
        {
            using var world = new World(count + 1);
            var sprites = world.Register<Sprite2D>(count);
            var positions = world.Register<Position2D>(count + 1);
            var sliced = world.Register<Sliced2D>(count);
            var masks = world.Register<Mask2D>(1);
            var masked = world.Register<Masked2D>(count);
            using var table = new SpriteTable(1);
            using var queue = new SpriteRenderQueue(count * quadsPerSprite) { Slices = sliced, Masks = masks, Masked = masked };
            var sprite = table.Add(new SpriteInfo { Uv = new float4(0, 0, 1, 1), Size = 1, Pivot = 0.5f });
            var mask = world.CreateEntity();
            positions.Add(mask, default);
            masks.Add(mask, new Mask2D { Size = 200 });
            var random = new FlintRandom(1);
            for (var i = 0; i < count; i++)
            {
                var e = world.CreateEntity();
                positions.Add(e, new Position2D { Value = new float2(random.NextFloat(-50, 50), random.NextFloat(-50, 50)) });
                sprites.Add(e, new Sprite2D { Sprite = sprite, Color = uint.MaxValue, Scale = 1, Layer = (short)(i % 4) });
                if (slice) sliced.Add(e, new Sliced2D { Size = 2, Border = 0.25f });
                else masked.Add(e, new Masked2D { Mask = mask });
            }

            var view = new Rect2D(-100, 100);
            PerfGate.Measure(name, budgetMs, () => queue.Prepare(sprites, positions, table, view), samples: 100);
            Assert.AreEqual(count * quadsPerSprite, queue.QuadCount);
            Assert.AreEqual(0, queue.GrowthCount);
        }

        [Test, Performance, Category("Performance")]
        public void Render_Prepare5kSliced() => RunShaped("render.prepare.5k.sliced", 5000, true, 9, 4.0);

        [Test, Performance, Category("Performance")]
        public void Render_Prepare50kMasked() => RunShaped("render.prepare.50k.masked", 50000, false, 1, 4.0);

        // Every sprite is tilted: the extra lookup and two cosines must stay inside the same budget.
        [Test, Performance, Category("Performance")]
        public void Render_Prepare50kTilted() => Run("render.prepare.50k.tilted", 50000, SpriteFlags.None, 4.0, tilt: true);
    }
}
