using System;
using Flint.Core;
using Unity.Burst;
using Unity.Jobs;
using Unity.Mathematics;

namespace Flint.Benchmarks
{
    /// <summary>
    /// The shared benchmark scene, fully inside the camera view so that every path draws exactly the same content.
    /// As the sprite scene, every sprite moves and bounces. As the mixed scene, which is closer to a game, three in ten
    /// move, two in ten stand and play a four frame animation and the other half is scenery that never changes.
    /// </summary>
    public sealed class BenchWorld : IDisposable
    {
        /// <summary>Number of sorting layers the sprites are spread over.</summary>
        public const int Layers = 4;
        /// <summary>Frames of the animation of the mixed scene: the quarters of the texture.</summary>
        public const int Frames = 4;
        /// <summary>Seconds each frame of that animation is shown.</summary>
        public const float FrameSeconds = 0.1f;
        private const int SpreadFrom = 16384;

        /// <summary>Creates the scene with a seeded layout.</summary>
        public BenchWorld(int count, Rect2D view, uint seed = 1, bool mixed = false)
        {
            if (count < 0) throw new ArgumentOutOfRangeException(nameof(count));
            Count = count;
            View = view;
            Movers = mixed ? count * 3 / 10 : count;
            var animated = mixed ? count / 5 : 0;
            World = new World(count);
            Sprites = World.Register<Sprite2D>(count);
            Positions = World.Register<Position2D>(count);
            Velocities = World.Register<Velocity2D>(count);
            Animations = World.Register<SpriteAnimation2D>(Math.Max(animated, 1));
            Table = new SpriteTable(1 + Frames);
            Sprite = Table.Add(new SpriteInfo { Uv = new float4(0, 0, 1, 1), Size = 1, Pivot = 0.5f });
            Clips = new AnimationTable(1);
            var frames = new AnimationFrame[Frames];
            for (var i = 0; i < Frames; i++)
            {
                var corner = new float2(i % 2, i / 2) * 0.5f;
                var id = Table.Add(new SpriteInfo { Uv = new float4(corner, corner + 0.5f), Size = 1, Pivot = 0.5f });
                frames[i] = new AnimationFrame(id, FrameSeconds);
            }

            var pulse = Clips.Add(frames, true);
            var random = new FlintRandom(seed);
            // Movers come first, so that their velocities and positions share dense slots.
            for (var i = 0; i < count; i++)
            {
                var e = World.CreateEntity();
                Positions.Add(e, new Position2D { Value = new float2(random.NextFloat(view.Min.x, view.Max.x), random.NextFloat(view.Min.y, view.Max.y)) });
                if (i < Movers) Velocities.Add(e, new Velocity2D { Value = new float2(random.NextFloat(-4, 4), random.NextFloat(-4, 4)) });
                var color = 0xFF000000u | (random.NextUInt() & 0x00FFFFFFu);
                var sprite = Sprite;
                if (i >= Movers && i < Movers + animated)
                {
                    // Not all in step with each other.
                    var animation = SpriteAnimation2D.Play(pulse);
                    animation.Time = random.NextFloat(0, Frames * FrameSeconds);
                    Animations.Add(e, animation);
                    sprite = frames[math.min((int)(animation.Time / FrameSeconds), Frames - 1)].Sprite;
                }

                Sprites.Add(e, new Sprite2D { Sprite = sprite, Color = color, Scale = 1, Layer = (short)(i % Layers) });
            }
        }

        /// <summary>Number of sprites.</summary>
        public int Count { get; }
        /// <summary>Number of sprites that move: the first ones.</summary>
        public int Movers { get; }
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
        /// <summary>Animations: those of the sprites right after the movers.</summary>
        public ComponentStore<SpriteAnimation2D> Animations { get; }
        /// <summary>The whole texture and, after it, the frames of the animation.</summary>
        public SpriteTable Table { get; }
        /// <summary>The clip of the animation.</summary>
        public AnimationTable Clips { get; }
        /// <summary>Handle of the sprite that shows the whole texture.</summary>
        public SpriteId Sprite { get; }

        /// <summary>Moves the movers, reflects them at the view edges and advances the animations.</summary>
        public void Step(float deltaTime)
        {
            new IntegrateVelocityJob { Velocities = Velocities.View(), Positions = Positions.View(), DeltaTime = deltaTime }.RunOnAllCores();
            var bounce = new BounceJob { Velocities = Velocities.View(), Positions = Positions.View(), Min = View.Min, Max = View.Max };
            // The game's own rule, spread over the cores from the same size on as the movement.
            if (Movers < SpreadFrom) bounce.Run(Movers);
            else bounce.Schedule(Movers, 4096).Complete();
            if (Animations.Count > 0)
                new AnimateSpritesJob { Animations = Animations.View(), Sprites = Sprites.View(), Clips = Clips.View(), DeltaTime = deltaTime }.Run();
        }

        /// <inheritdoc />
        public void Dispose()
        {
            Clips.Dispose();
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
