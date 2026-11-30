using System;
using Flint.Core;
using Flint.Host;
using Unity.Jobs;
using Unity.Mathematics;

namespace Game
{
    /// <summary>
    /// Shows the content pipeline, input, the fixed timestep, interpolation, the camera and collision together: an atlas
    /// and a scene are loaded, then the logo is steered with the movement keys or by holding the pointer, the primary button
    /// or a click bursts sparks and Start pauses. Stone pillars block the logo, and sparks it touches light up.
    /// </summary>
    public sealed class PlaygroundApp : IFlintApp, IDisposable
    {
        public const int InitialSparks = 300;
        public const int BurstSize = 24;
        public const int MaxSparks = 2000;
        public const float PlayerSpeed = 9;
        public const float CameraHalfHeight = 7;
        /// <summary>Room for the entities of the arena scene.</summary>
        public const int SceneCapacity = 256;
        public const string AtlasFile = "playground.atlas.bytes";
        public const string SceneFile = "arena.scene.bytes";
        /// <summary>Half size of the arena in world units.</summary>
        public static readonly float2 ArenaHalfSize = new float2(24, 14);
        /// <summary>Color of the sparks the player has touched.</summary>
        public const uint TouchTint = 0xFF60FF60;
        private const float SparkRadius = 0.2f;
        private const uint PlayerLayer = 1;
        private const uint SparkLayer = 2;

        private static readonly uint[] Tints = { 0xFFFFFFFF, 0xFF9FD0FF, 0xFFB0B0FF, 0xC0FFFFFF };

        private readonly IAssetProvider assets;
        private AssetRequest atlasRequest;
        private AssetRequest sceneRequest;
        private SpriteLibrary library;
        private SpriteId ember;
        private ComponentStore<Position2D> positions;
        private ComponentStore<PreviousPosition2D> previous;
        private ComponentStore<Velocity2D> velocities;
        private ComponentStore<Sprite2D> sprites;
        private ComponentStore<Collider2D> colliders;
        private ComponentStore<TileBody2D> tileBodies;
        private CollisionDetector collisions;
        private Tilemap walls;
        private CommandBuffer commands;
        private FlintRandom random;

        public PlaygroundApp(IAssetProvider assets) => this.assets = assets ?? throw new ArgumentNullException(nameof(assets));

        /// <summary>Whether the content arrived and the arena was built.</summary>
        public bool Ready { get; private set; }
        public Entity Player { get; private set; }
        public int SparkCount => velocities.Count;

        public void Initialize(World world)
        {
            const int capacity = MaxSparks + SceneCapacity;
            positions = world.Register<Position2D>(capacity);
            previous = world.Register<PreviousPosition2D>(capacity);
            velocities = world.Register<Velocity2D>(capacity);
            sprites = world.Register<Sprite2D>(capacity);
            colliders = world.Register<Collider2D>(capacity);
            tileBodies = world.Register<TileBody2D>(1);
            collisions = new CollisionDetector(capacity, capacity);
            commands = world.CreateCommandBuffer(16 * 1024);
            random = new FlintRandom(2026);
            atlasRequest = assets.Load(AtlasFile);
            sceneRequest = assets.Load(SceneFile);
        }

        public void FixedStep(World world, in InputState input, float deltaTime)
        {
            // The world only ever changes inside a fixed step, also when the content arrives.
            if (!Ready)
            {
                if (atlasRequest.IsDone && sceneRequest.IsDone) Build(world);
                return;
            }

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
            LightTouchedSparks();
        }

        public void Render(World world, RenderFrame frame)
        {
            if (!Ready) return;
            if (frame.Input.WasPressed(InputButton.Start)) frame.TimeScale = frame.TimeScale > 0 ? 0 : 1;

            var focus = math.lerp(previous.Get(Player).Value, positions.Get(Player).Value, frame.Alpha);
            frame.Camera = new Camera2D(focus, CameraHalfHeight);
            frame.Sprites.Prepare(sprites, positions, library.Table, frame.View, previous, frame.Alpha);
        }

        public void Dispose()
        {
            atlasRequest?.Dispose();
            sceneRequest?.Dispose();
            commands.Dispose();
            collisions?.Dispose();
            collisions = null;
            walls?.Dispose();
            walls = null;
            library?.Dispose();
            library = null;
        }

        private void Build(World world)
        {
            if (!atlasRequest.Succeeded || !sceneRequest.Succeeded)
                throw new InvalidOperationException($"The playground content failed to load: {atlasRequest.Error} {sceneRequest.Error}");

            library = new SpriteLibrary();
            library.AddAtlas(SpriteAtlas.Load(atlasRequest.GetBytes()));
            ember = library.Find("ember");

            var scene = SceneAsset.Load(sceneRequest.GetBytes());
            using (var arena = scene.Bind(world, ComponentSchema.CreateStandard(), library))
                Player = arena.Instantiate()[scene.IndexOf("player")];
            walls = BuildWalls(library.Find("stone"));

            for (var i = 0; i < InitialSparks; i++)
                Spawn(new float2(random.NextFloat(-ArenaHalfSize.x, ArenaHalfSize.x), random.NextFloat(-ArenaHalfSize.y, ArenaHalfSize.y)));
            world.Playback(ref commands);
            Ready = true;
        }

        // The stones inside the arena are solid tiles. The ring around it needs none: positions are clamped to the arena.
        private Tilemap BuildWalls(SpriteId stone)
        {
            var size = (int2)(2 * ArenaHalfSize);
            var map = new Tilemap(size.x, size.y, -ArenaHalfSize, 1);
            for (var i = 0; i < sprites.Count; i++)
            {
                var entity = sprites.EntityAt(i);
                if (sprites.Get(entity).Sprite.Value != stone.Value) continue;
                var cell = map.CellAt(positions.Get(entity).Value);
                if (math.all(cell >= 0 & cell < size)) map.SetSolid(cell, true);
            }

            return map;
        }

        // The masks only allow contacts between the player and a spark.
        private void LightTouchedSparks()
        {
            collisions.Detect(colliders.View(), positions.View());
            for (var i = 0; i < collisions.Count; i++)
            {
                var contact = collisions[i];
                sprites.Get(contact.A == Player ? contact.B : contact.A).Color = TouchTint;
            }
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

            var moved = position;
            walls.View().Move(ref moved, tileBodies.Get(Player).HalfSize, offset);
            position = math.clamp(moved, -ArenaHalfSize, ArenaHalfSize);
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
            commands.Set(spark, colliders.Id, Collider2D.Circle(SparkRadius, SparkLayer, PlayerLayer));
            commands.Set(spark, velocities.Id, new Velocity2D { Value = new float2(math.cos(angle), math.sin(angle)) * speed });
            commands.Set(spark, sprites.Id, new Sprite2D
            {
                Sprite = ember,
                Color = Tints[random.NextInt(0, Tints.Length)],
                Scale = random.NextFloat(2.5f, 6),
            });
        }
    }
}
