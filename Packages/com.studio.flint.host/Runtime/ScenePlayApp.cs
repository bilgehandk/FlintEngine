using System;
using System.Collections.Generic;
using Flint.Core;
using Unity.Jobs;
using Unity.Mathematics;

namespace Flint.Host
{
    /// <summary>
    /// Plays one compiled scene without game code, to try a level: entities with a velocity move, the move input steers
    /// the entity called <c>player</c>, which is stopped by colliders that have no velocity, and the camera follows it,
    /// or shows the whole scene when there is none.
    /// </summary>
    public sealed class ScenePlayApp : IFlintApp, IDisposable
    {
        /// <summary>World units per second of the steered player.</summary>
        public const float PlayerSpeed = 8;
        /// <summary>Half of the visible height while following the player.</summary>
        public const float FollowHalfHeight = 8;

        private readonly IAssetProvider assets;
        private readonly ComponentSchema schema;
        private readonly string sceneFile;
        private readonly string[] atlasFiles;
        private readonly int capacity;
        private readonly SpriteLibrary library = new SpriteLibrary();
        private AssetRequest[] requests;
        private SceneAsset scene;
        private Entity[] created = Array.Empty<Entity>();
        private ComponentStore<Position2D> positions;
        private ComponentStore<PreviousPosition2D> previous;
        private ComponentStore<Velocity2D> velocities;
        private ComponentStore<Sprite2D> sprites;
        private ComponentStore<Collider2D> colliders;
        private readonly CollisionDetector collisions;
        private Entity player;
        private Rect2D bounds;

        /// <summary>
        /// Plays <paramref name="sceneFile"/> with the sprites of <paramref name="atlasFiles"/>, in the order of their
        /// materials. <paramref name="capacity"/> is the room of each component store.
        /// </summary>
        public ScenePlayApp(IAssetProvider assets, ComponentSchema schema, string sceneFile, IReadOnlyList<string> atlasFiles,
            int capacity = 4096)
        {
            this.assets = assets ?? throw new ArgumentNullException(nameof(assets));
            this.schema = schema ?? throw new ArgumentNullException(nameof(schema));
            this.sceneFile = sceneFile ?? throw new ArgumentNullException(nameof(sceneFile));
            if (atlasFiles == null) throw new ArgumentNullException(nameof(atlasFiles));
            this.atlasFiles = new string[atlasFiles.Count];
            for (var i = 0; i < atlasFiles.Count; i++) this.atlasFiles[i] = atlasFiles[i];
            this.capacity = capacity;
            collisions = new CollisionDetector(capacity, capacity);
        }

        /// <summary>Whether the content arrived and the scene was built.</summary>
        public bool Ready { get; private set; }

        /// <summary>The entity with this name in the scene, or <see cref="Core.Entity.Null"/>.</summary>
        public Entity Entity(string name)
        {
            var index = scene?.IndexOf(name) ?? -1;
            return index >= 0 && index < created.Length ? created[index] : Core.Entity.Null;
        }

        /// <inheritdoc />
        public void Initialize(World world)
        {
            schema.RegisterStores(world, capacity);
            // The systems below need these, whatever the schema holds.
            ComponentSchema.CreateStandard().RegisterStores(world, capacity);
            positions = world.Store<Position2D>();
            previous = world.Store<PreviousPosition2D>();
            velocities = world.Store<Velocity2D>();
            sprites = world.Store<Sprite2D>();
            colliders = world.Store<Collider2D>();
            requests = new AssetRequest[atlasFiles.Length + 1];
            requests[0] = assets.Load(sceneFile);
            for (var i = 0; i < atlasFiles.Length; i++) requests[i + 1] = assets.Load(atlasFiles[i]);
        }

        /// <inheritdoc />
        public void FixedStep(World world, in InputState input, float deltaTime)
        {
            if (!Ready)
            {
                for (var i = 0; i < requests.Length; i++)
                    if (!requests[i].IsDone) return;
                Build(world);
                return;
            }

            new SnapshotPositionsJob { Positions = positions.View(), Previous = previous.View() }.Run();
            new IntegrateVelocityJob { Positions = positions.View(), Velocities = velocities.View(), DeltaTime = deltaTime }.Run();
            if (!world.IsAlive(player) || !positions.Has(player)) return;
            positions.Get(player).Value += input.Move * (PlayerSpeed * deltaTime);
            PushPlayerOut();
        }

        // Standing colliders are walls: the player is moved back out of them, which lets it slide along.
        private void PushPlayerOut()
        {
            collisions.Detect(colliders.View(), positions.View());
            for (var i = 0; i < collisions.Count; i++)
            {
                var contact = collisions[i];
                var first = contact.A == player;
                if (!first && contact.B != player) continue;
                if (velocities.Has(first ? contact.B : contact.A)) continue;
                // Neighbouring wall pieces report the same overlap, so move only as far as is still needed.
                ref var position = ref positions.Get(player).Value;
                var other = first ? contact.B : contact.A;
                if (Overlap2D.Test(colliders.Get(player), position, colliders.Get(other), positions.Get(other).Value, out var normal, out var depth))
                    position -= normal * depth;
            }
        }

        /// <inheritdoc />
        public void Render(World world, RenderFrame frame)
        {
            if (!Ready) return;
            if (world.IsAlive(player) && positions.Has(player))
            {
                var focus = math.lerp(previous.Get(player).Value, positions.Get(player).Value, frame.Alpha);
                frame.Camera = new Camera2D(focus, FollowHalfHeight);
            }
            else
            {
                var half = (bounds.Max - bounds.Min) * 0.5f;
                var needed = math.max(half.y, half.x / math.max(frame.Screen.Aspect, 0.01f)) * 1.2f;
                frame.Camera = new Camera2D((bounds.Min + bounds.Max) * 0.5f, math.max(needed, FollowHalfHeight));
            }

            frame.Sprites.Prepare(sprites, positions, library.Table, frame.View, previous, frame.Alpha);
        }

        /// <inheritdoc />
        public void Dispose()
        {
            if (requests != null)
                foreach (var request in requests) request?.Dispose();
            requests = null;
            collisions.Dispose();
            library.Dispose();
        }

        private void Build(World world)
        {
            foreach (var request in requests)
                if (!request.Succeeded) throw new InvalidOperationException($"The scene could not be loaded: {request.Error}");

            for (var i = 1; i < requests.Length; i++) library.AddAtlas(SpriteAtlas.Load(requests[i].GetBytes()));
            scene = SceneAsset.Load(requests[0].GetBytes());
            using (var template = scene.Bind(world, schema, library)) created = template.Instantiate().ToArray();
            player = Entity("player");

            // Everything that moves is drawn between its last two positions.
            var first = true;
            foreach (var entity in created)
            {
                if (!positions.TryGet(entity, out var position)) continue;
                bounds = first
                    ? new Rect2D(position.Value, position.Value)
                    : new Rect2D(math.min(bounds.Min, position.Value), math.max(bounds.Max, position.Value));
                first = false;
                if ((entity == player || velocities.Has(entity)) && !previous.Has(entity))
                    previous.Add(entity, new PreviousPosition2D { Value = position.Value });
            }

            Ready = true;
        }
    }
}
