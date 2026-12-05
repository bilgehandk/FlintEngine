using System;
using Flint.Core;
using Unity.Burst;
using Unity.Jobs;
using Unity.Mathematics;

namespace Flint.Benchmarks
{
    /// <summary>
    /// The shared benchmark scene: <see cref="Count"/> moving sprites that bounce inside the camera view,
    /// so every path draws exactly the same, fully visible content.
    /// </summary>
    public sealed class BenchWorld : IDisposable
    {
        /// <summary>Number of sorting layers the sprites are spread over.</summary>
        public const int Layers = 4;
        private const int SpreadFrom = 16384;

        /// <summary>Creates the scene with a seeded layout.</summary>
        public BenchWorld(int count, Rect2D view, uint seed = 1)
        {
            if (count < 0) throw new ArgumentOutOfRangeException(nameof(count));
            Count = count;
            View = view;
            World = new World(count);
            Sprites = World.Register<Sprite2D>(count);
            Positions = World.Register<Position2D>(count);
            Velocities = World.Register<Velocity2D>(count);
            Table = new SpriteTable(1);
            Sprite = Table.Add(new SpriteInfo { Uv = new float4(0, 0, 1, 1), Size = 1, Pivot = 0.5f });

            var random = new FlintRandom(seed);
            for (var i = 0; i < count; i++)
            {
                var e = World.CreateEntity();
                Positions.Add(e, new Position2D { Value = new float2(random.NextFloat(view.Min.x, view.Max.x), random.NextFloat(view.Min.y, view.Max.y)) });
                Velocities.Add(e, new Velocity2D { Value = new float2(random.NextFloat(-4, 4), random.NextFloat(-4, 4)) });
                var color = 0xFF000000u | (random.NextUInt() & 0x00FFFFFFu);
                Sprites.Add(e, new Sprite2D { Sprite = Sprite, Color = color, Scale = 1, Layer = (short)(i % Layers) });
            }
        }

        /// <summary>Number of sprites.</summary>
        public int Count { get; }
        /// <summary>Camera rectangle; sprites stay inside it.</summary>
        public Rect2D View { get; }
        /// <summary>The ECS world.</summary>
        public World World { get; }
        /// <summary>Sprite components.</summary>
        public ComponentStore<Sprite2D> Sprites { get; }
        /// <summary>Positions.</summary>
        public ComponentStore<Position2D> Positions { get; }
        /// <summary>Velocities.</summary>
        public ComponentStore<Velocity2D> Velocities { get; }
        /// <summary>The single sprite definition.</summary>
        public SpriteTable Table { get; }
        /// <summary>Handle of the single sprite.</summary>
        public SpriteId Sprite { get; }

        /// <summary>Moves every sprite and reflects it at the view edges.</summary>
        public void Step(float deltaTime)
        {
            new IntegrateVelocityJob { Velocities = Velocities.View(), Positions = Positions.View(), DeltaTime = deltaTime }.RunOnAllCores();
            var bounce = new BounceJob { Velocities = Velocities.View(), Positions = Positions.View(), Min = View.Min, Max = View.Max };
            // The game's own rule, spread over the cores from the same size on as the movement.
            if (Count < SpreadFrom) bounce.Run(Count);
            else bounce.Schedule(Count, 4096).Complete();
        }

        /// <inheritdoc />
        public void Dispose()
        {
            Table.Dispose();
            World.Dispose();
        }

        // Positions and velocities are added in the same order, so their dense slots line up.
        [BurstCompile(CompileSynchronously = true)]
        private unsafe struct BounceJob : IJobParallelFor
        {
            public ComponentView<Velocity2D> Velocities;
            public ComponentView<Position2D> Positions;
            public float2 Min, Max;

            public void Execute(int i)
            {
                ref var p = ref Positions.Data[i].Value;
                ref var v = ref Velocities.Data[i].Value;
                var below = p < Min;
                var above = p > Max;
                v = math.select(v, math.abs(v), below);
                v = math.select(v, -math.abs(v), above);
                p = math.clamp(p, Min, Max);
            }
        }
    }
}
