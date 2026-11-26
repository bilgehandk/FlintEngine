using System;
using Flint.Core;
using Flint.Host;
using Unity.Jobs;
using Unity.Mathematics;

namespace Game
{
    /// <summary>
    /// Shows input, the fixed timestep, interpolation and the camera together: steer the logo with the movement
    /// keys or by holding the pointer, press the primary button or click for a burst of sparks, Start pauses.
    /// </summary>
    public sealed class PlaygroundApp : IFlintApp, IDisposable
    {
        public const int InitialSparks = 300;
        public const int BurstSize = 24;
        public const int MaxSparks = 2000;
        public const float PlayerSpeed = 9;
        public const float CameraHalfHeight = 7;
        /// <summary>Half size of the arena in world units.</summary>
        public static readonly float2 ArenaHalfSize = new float2(24, 14);

        private static readonly uint[] Tints = { 0xFFFFFFFF, 0xFF9FD0FF, 0xFFB0B0FF, 0xC0FFFFFF };

        private SpriteTable table;
        private SpriteId logo;
        private ComponentStore<Position2D> positions;
        private ComponentStore<PreviousPosition2D> previous;
        private ComponentStore<Velocity2D> velocities;
        private ComponentStore<Sprite2D> sprites;
        private CommandBuffer commands;
        private FlintRandom random;

        public Entity Player { get; private set; }
        public int SparkCount => velocities.Count;

        public void Initialize(World world)
        {
            const int capacity = MaxSparks + 1;
            positions = world.Register<Position2D>(capacity);
            previous = world.Register<PreviousPosition2D>(capacity);
            velocities = world.Register<Velocity2D>(capacity);
            sprites = world.Register<Sprite2D>(capacity);
            table = new SpriteTable(1);
            logo = table.Add(new SpriteInfo { Uv = new float4(0, 0, 1, 1), Size = 1, Pivot = 0.5f });
            commands = world.CreateCommandBuffer(16 * 1024);
            random = new FlintRandom(2026);

            for (var i = 0; i < InitialSparks; i++)
                Spawn(new float2(random.NextFloat(-ArenaHalfSize.x, ArenaHalfSize.x), random.NextFloat(-ArenaHalfSize.y, ArenaHalfSize.y)));

            Player = world.CreateEntity();
            positions.Add(Player, default);
            previous.Add(Player, default);
            sprites.Add(Player, new Sprite2D { Sprite = logo, Color = uint.MaxValue, Scale = 3, Layer = 1 });
            world.Playback(ref commands);
        }

        public void FixedStep(World world, in InputState input, float deltaTime)
        {
            new SnapshotPositionsJob { Positions = positions.View(), Previous = previous.View() }.Run();
            MovePlayer(input, deltaTime);
            new BounceJob
            {
                Velocities = velocities.View(),
                Positions = positions.View(),
                Limit = ArenaHalfSize,
                DeltaTime = deltaTime,
            }.Run();

            var count = velocities.Count;
            if (input.WasPressed(InputButton.Primary)) count = Burst(positions.Get(Player).Value, count);
            if (input.WasPressed(InputButton.Pointer)) Burst(math.clamp(input.PointerWorld, -ArenaHalfSize, ArenaHalfSize), count);
            world.Playback(ref commands);
        }

        public void Render(World world, RenderFrame frame)
        {
            if (frame.Input.WasPressed(InputButton.Start)) frame.TimeScale = frame.TimeScale > 0 ? 0 : 1;

            var focus = math.lerp(previous.Get(Player).Value, positions.Get(Player).Value, frame.Alpha);
            frame.Camera = new Camera2D(focus, CameraHalfHeight);
            frame.Sprites.Prepare(sprites, positions, table, frame.View, previous, frame.Alpha);
        }

        public void Dispose()
        {
            commands.Dispose();
            table?.Dispose();
            table = null;
        }

        // The movement keys win; otherwise a held pointer pulls the player towards it.
        private void MovePlayer(in InputState input, float deltaTime)
        {
            ref var position = ref positions.Get(Player).Value;
            var reach = PlayerSpeed * deltaTime;
            var offset = input.Move * reach;
            if (math.all(input.Move == 0) && input.IsHeld(InputButton.Pointer))
            {
                var towards = input.PointerWorld - position;
                var distance = math.length(towards);
                offset = distance > reach ? towards * (reach / distance) : towards;
            }

            position = math.clamp(position + offset, -ArenaHalfSize, ArenaHalfSize);
        }

        // Records up to one burst of sparks and returns the spark count after playback.
        private int Burst(float2 origin, int count)
        {
            var amount = math.min(BurstSize, MaxSparks - count);
            for (var i = 0; i < amount; i++) Spawn(origin);
            return count + math.max(amount, 0);
        }

        private void Spawn(float2 position)
        {
            var angle = random.NextFloat(0, 2 * math.PI);
            var speed = random.NextFloat(1, 6);
            var spark = commands.CreateEntity();
            commands.Set(spark, positions.Id, new Position2D { Value = position });
            commands.Set(spark, previous.Id, new PreviousPosition2D { Value = position });
            commands.Set(spark, velocities.Id, new Velocity2D { Value = new float2(math.cos(angle), math.sin(angle)) * speed });
            commands.Set(spark, sprites.Id, new Sprite2D
            {
                Sprite = logo,
                Color = Tints[random.NextInt(0, Tints.Length)],
                Scale = random.NextFloat(0.4f, 1.1f),
            });
        }
    }
}
