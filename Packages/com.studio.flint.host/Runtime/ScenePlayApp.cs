using System;
using System.Collections.Generic;
using Flint.Core;
using Unity.Jobs;
using Unity.Mathematics;

namespace Flint.Host
{
    /// <summary>
    /// Plays one compiled scene without game code, to try a level: the first timeline of every entity plays, children follow their parents, entities with a velocity move, the move input steers
    /// the entity called <c>player</c>, which is stopped by solid tiles and by colliders that have no velocity, and the
    /// camera follows it, or shows the whole scene when there is none. The project's input map, if given, binds the keys.
    /// </summary>
    public sealed class ScenePlayApp : IFlintApp, IInputMapApp, IEntityNames, IUnderlayApp, IDisposable
    {
        /// <summary>How many pickups the player has collected.</summary>
        public int CoinsCollected { get; private set; }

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
        private readonly string tilemapFile;
        private readonly SpriteStream stream = new SpriteStream(256);
        private readonly string timelineFile;
        private readonly TimelineLibrary clips = new TimelineLibrary();
        private TileLevel level;
        private AssetRequest tilemapRequest;
        private AssetRequest timelineRequest;
        private readonly string inputFile;
        private readonly IScenePlayExtension extension;
        private AssetRequest inputRequest;
        private ComponentStore<Timeline2D> timelines;
        private ComponentStore<Tilt2D> tilts;
        private AssetRequest[] requests;
        private SceneAsset scene;
        private Entity[] created = Array.Empty<Entity>();
        private ComponentStore<Position2D> positions;
        private ComponentStore<PreviousPosition2D> previous;
        private ComponentStore<Velocity2D> velocities;
        private ComponentStore<Sprite2D> sprites;
        private ComponentStore<Collider2D> colliders;
        private ComponentStore<TileBody2D> tileBodies;
        private ComponentStore<Child2D> children;
        private readonly CollisionDetector collisions;
        private readonly Hierarchy2D hierarchy;
        private Entity player;
        private Rect2D bounds;

        /// <summary>
        /// Plays <paramref name="sceneFile"/> with the sprites of <paramref name="atlasFiles"/>, in the order of their
        /// materials. <paramref name="capacity"/> is the room of each component store;
        /// <paramref name="tilemapFile"/> and <paramref name="timelineFile"/> are the scene's tilemap and timelines, if
        /// it has them, and <paramref name="inputFile"/> the project's input map. <paramref name="extension"/> plays what
        /// the host does not know, such as meshes; the app disposes it.
        /// </summary>
        public ScenePlayApp(IAssetProvider assets, ComponentSchema schema, string sceneFile, IReadOnlyList<string> atlasFiles,
            int capacity = 4096, string tilemapFile = null, string timelineFile = null, string inputFile = null,
            IScenePlayExtension extension = null)
        {
            this.inputFile = inputFile;
            this.extension = extension;
            this.tilemapFile = tilemapFile;
            this.timelineFile = timelineFile;
            this.assets = assets ?? throw new ArgumentNullException(nameof(assets));
            this.schema = schema ?? throw new ArgumentNullException(nameof(schema));
            this.sceneFile = sceneFile ?? throw new ArgumentNullException(nameof(sceneFile));
            if (atlasFiles == null) throw new ArgumentNullException(nameof(atlasFiles));
            this.atlasFiles = new string[atlasFiles.Count];
            for (var i = 0; i < atlasFiles.Count; i++) this.atlasFiles[i] = atlasFiles[i];
            this.capacity = capacity;
            collisions = new CollisionDetector(capacity, capacity);
            hierarchy = new Hierarchy2D(capacity);
        }

        /// <summary>Whether the content arrived and the scene was built.</summary>
        public bool Ready { get; private set; }

        /// <inheritdoc />
        public InputMap InputMap { get; private set; }

        /// <inheritdoc />
        public IUnderlay Underlay => extension?.Underlay;

        /// <summary>The entity with this name in the scene, or <see cref="Core.Entity.Null"/>.</summary>
        public Entity Entity(string name)
        {
            var index = scene?.IndexOf(name) ?? -1;
            return index >= 0 && index < created.Length ? created[index] : Core.Entity.Null;
        }

        /// <inheritdoc />
        public string NameOf(Entity entity)
        {
            var index = Array.IndexOf(created, entity);
            return index < 0 ? null : scene.NameOf(index);
        }

        /// <inheritdoc />
        public void Initialize(World world)
        {
            extension?.Register(schema);
            schema.RegisterStores(world, capacity);
            // The systems below need these, whatever the schema holds.
            ComponentSchema.CreateStandard().RegisterStores(world, capacity);
            positions = world.Store<Position2D>();
            previous = world.Store<PreviousPosition2D>();
            velocities = world.Store<Velocity2D>();
            sprites = world.Store<Sprite2D>();
            colliders = world.Store<Collider2D>();
            tileBodies = world.Store<TileBody2D>();
            tilts = world.Store<Tilt2D>();
            children = world.Store<Child2D>();
            if (!world.TryStore(out timelines)) timelines = world.Register<Timeline2D>(capacity);
            requests = new AssetRequest[atlasFiles.Length + 1];
            requests[0] = assets.Load(sceneFile);
            for (var i = 0; i < atlasFiles.Length; i++) requests[i + 1] = assets.Load(atlasFiles[i]);
            if (tilemapFile != null) tilemapRequest = assets.Load(tilemapFile);
            if (timelineFile != null) timelineRequest = assets.Load(timelineFile);
            if (inputFile != null) inputRequest = assets.Load(inputFile);
            extension?.Load(assets);
        }

        /// <inheritdoc />
        public void FixedStep(World world, in InputState input, float deltaTime)
        {
            if (!Ready)
            {
                for (var i = 0; i < requests.Length; i++)
                    if (!requests[i].IsDone) return;
                if (tilemapRequest != null && !tilemapRequest.IsDone) return;
                if (timelineRequest != null && !timelineRequest.IsDone) return;
                if (inputRequest != null && !inputRequest.IsDone) return;
                if (extension != null && !extension.IsLoaded) return;
                Build(world);
                return;
            }

            new SnapshotPositionsJob { Positions = positions.View(), Previous = previous.View() }.Run();
            new IntegrateVelocityJob { Positions = positions.View(), Velocities = velocities.View(), DeltaTime = deltaTime }.RunOnAllCores();
            Roam(deltaTime);
            Pose(world, deltaTime);
            Follow();
            if (!world.IsAlive(player) || !positions.Has(player)) return;
            var offset = input.Move * (PlayerSpeed * deltaTime);
            if (level?.Collision == null) positions.Get(player).Value += offset;
            else level.Collision.View().Move(ref positions.Get(player).Value, PlayerHalfSize(world), offset);
            PushPlayerOut();
            // The player moved after the children were placed.
            Follow();
        }

        // What has a velocity and a tile body is stopped by the walls and turns round, as in the sample game; it never leaves the level.
        private void Roam(float deltaTime)
        {
            if (level?.Collision == null) return;
            var walls = level.Collision.View();
            for (var i = 0; i < velocities.Count; i++)
            {
                var entity = velocities.EntityAt(i);
                if (!tileBodies.Has(entity) || !positions.Has(entity) || !previous.Has(entity)) continue;
                var velocity = velocities.Get(entity).Value;
                var at = previous.Get(entity).Value;
                var hits = walls.Move(ref at, tileBodies.Get(entity).HalfSize, velocity * deltaTime);
                if ((hits & (TileHits.Left | TileHits.Right)) != 0) velocity.x = -velocity.x;
                if ((hits & (TileHits.Down | TileHits.Up)) != 0) velocity.y = -velocity.y;
                positions.Get(entity).Value = at;
                velocities.Get(entity).Value = velocity;
            }
        }

        private void Follow() => hierarchy.Resolve(children, positions, sprites);

        private void Pose(World world, float deltaTime)
        {
            new PlayTimelinesJob
            {
                Timelines = timelines.View(), Positions = positions.View(), Sprites = sprites.View(), Tilts = tilts.View(),
                Children = children.View(), Clips = clips.View(), DeltaTime = deltaTime,
            }.Run();
            extension?.PoseTimelines(world, clips.View(), deltaTime);
        }

        // Every entity starts the first clip the file has for it; clips of entities the scene lost are left out.
        private void StartTimelines(World world)
        {
            if (!timelineRequest.Succeeded) throw new InvalidOperationException($"The scene could not be loaded: {timelineRequest.Error}");
            var asset = TimelineAsset.Load(timelineRequest.GetBytes());
            clips.Add(asset);
            foreach (var clip in asset.Clips)
            {
                var entity = Entity(clip.Entity);
                if (!world.IsAlive(entity) || timelines.Has(entity)) continue;
                var id = clips.Find(clip.Entity, clip.Name);
                positions.TryGet(entity, out var position);
                sprites.TryGet(entity, out var sprite);
                tilts.TryGet(entity, out var tilt);
                if ((clips.Has(id, TimelineProperty.RotationX) || clips.Has(id, TimelineProperty.RotationY)) && !tilts.Has(entity))
                    tilts.Add(entity, tilt);
                timelines.Add(entity, children.TryGet(entity, out var child)
                    ? Timeline2D.Play(id, child, sprite, tilt)
                    : Timeline2D.Play(id, position, sprite, tilt));
                extension?.StartTimeline(world, entity, clips, id);
            }

            Pose(world, 0);
        }

        // The box that meets the tiles: the tile body, else the collider, else a little less than a unit.
        private float2 PlayerHalfSize(World world)
        {
            if (tileBodies.TryGet(player, out var body) && math.all(body.HalfSize > 0)) return body.HalfSize;
            if (colliders.TryGet(player, out var collider) && collider.HalfSize.x > 0)
                return collider.Shape == ColliderShape.Circle ? new float2(collider.HalfSize.x) : collider.HalfSize;
            return 0.45f;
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
                var touched = first ? contact.B : contact.A;
                if (velocities.Has(touched)) continue;
                // A round collider that stands is a pickup, such as a coin: it is collected and shows up somewhere else.
                if (colliders.Get(touched).Shape == ColliderShape.Circle)
                {
                    Respawn(touched);
                    continue;
                }

                // Neighbouring wall pieces report the same overlap, so move only as far as is still needed.
                ref var position = ref positions.Get(player).Value;
                var other = first ? contact.B : contact.A;
                if (Overlap2D.Test(colliders.Get(player), position, colliders.Get(other), positions.Get(other).Value, out var normal, out var depth))
                    position -= normal * depth;
            }
        }

        private Unity.Mathematics.Random random = new Unity.Mathematics.Random(0x51F7u);

        // A free floor tile, or a free spot of the scene without tiles, away from the player.
        private void Respawn(Entity pickup)
        {
            CoinsCollected++;
            var hero = positions.Get(player).Value;
            var size = bounds.Max - bounds.Min;
            var map = level?.Collision;
            var place = positions.Get(pickup).Value;
            for (var attempt = 0; attempt < 64; attempt++)
            {
                float2 candidate;
                if (map != null)
                {
                    var cell = new int2(random.NextInt(0, map.Size.x), random.NextInt(0, map.Size.y));
                    if (map.IsSolid(cell)) continue;
                    candidate = bounds.Min + ((float2)cell + 0.5f) * size / (float2)map.Size;
                }
                else
                {
                    candidate = bounds.Min + random.NextFloat2() * size;
                }

                if (math.distance(candidate, hero) < 3) continue;
                place = candidate;
                break;
            }

            positions.Get(pickup).Value = place;
            if (previous.Has(pickup)) previous.Get(pickup).Value = place;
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

            stream.Clear();
            level?.Draw(stream, frame.View);
            frame.Sprites.Prepare(sprites, positions, library.Table, frame.View, previous, frame.Alpha, stream);
            extension?.Render(world, frame);
        }

        /// <inheritdoc />
        public void Dispose()
        {
            if (requests != null)
                foreach (var request in requests) request?.Dispose();
            requests = null;
            tilemapRequest?.Dispose();
            tilemapRequest = null;
            timelineRequest?.Dispose();
            timelineRequest = null;
            inputRequest?.Dispose();
            inputRequest = null;
            clips.Dispose();
            level?.Dispose();
            level = null;
            stream.Dispose();
            collisions.Dispose();
            hierarchy.Dispose();
            library.Dispose();
            extension?.Dispose();
        }

        private void Build(World world)
        {
            foreach (var request in requests)
                if (!request.Succeeded) throw new InvalidOperationException($"The scene could not be loaded: {request.Error}");

            for (var i = 1; i < requests.Length; i++) library.AddAtlas(SpriteAtlas.Load(requests[i].GetBytes()));
            var first = true;
            if (tilemapRequest != null)
            {
                if (!tilemapRequest.Succeeded) throw new InvalidOperationException($"The scene could not be loaded: {tilemapRequest.Error}");
                var map = TileMapAsset.Load(tilemapRequest.GetBytes());
                level = TileLevel.Create(map, library);
                if (map.Size.x > 0)
                {
                    bounds = new Rect2D(map.Origin, map.Origin + (float2)map.Size * map.TileSize);
                    first = false;
                }
            }

            scene = SceneAsset.Load(requests[0].GetBytes());
            var names = extension?.Build();
            using (var template = scene.Bind(world, schema, library, names)) created = template.Instantiate().ToArray();
            player = Entity("player");
            if (timelineRequest != null) StartTimelines(world);
            if (inputRequest != null)
            {
                if (!inputRequest.Succeeded) throw new InvalidOperationException($"The scene could not be loaded: {inputRequest.Error}");
                InputMap = InputMap.Load(inputRequest.GetBytes());
            }

            Follow();

            // Everything that moves is drawn between its last two positions.
            foreach (var entity in created)
            {
                if (!positions.TryGet(entity, out var position)) continue;
                bounds = first
                    ? new Rect2D(position.Value, position.Value)
                    : new Rect2D(math.min(bounds.Min, position.Value), math.max(bounds.Max, position.Value));
                first = false;
                if ((entity == player || velocities.Has(entity) || timelines.Has(entity) || children.Has(entity)) && !previous.Has(entity))
                    previous.Add(entity, new PreviousPosition2D { Value = position.Value });
            }

            Ready = true;
        }
    }
}
