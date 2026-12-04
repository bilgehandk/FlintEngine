using System;
using System.Collections.Generic;
using Flint.Core;
using Flint.Core3D;
using Flint.Host;
using Flint.Host3D;
using Game.Jewels;
using Unity.Jobs;
using Unity.Mathematics;
using UnityEngine;

namespace Game.Jewels3D
{
    /// <summary>
    /// <see cref="JewelsApp"/> with its board lying on a table in 3D: the same rules, numbers and effects, with turning
    /// gems on tiles under a tilted camera. A tap is a ray from that camera down to the board.
    /// </summary>
    public sealed class Jewels3DApp : IFlintApp, IAudioApp, IUnderlayApp, IJewelsView, IDisposable
    {
        private const float GemHeight = 0.4f;
        private const float Lift = 0.35f;
        private const float Turn = 0.7f;
        private const float Pitch = 62;
        private const float Fov = 24;
        private static readonly string[] Models = { "ruby", "amber", "topaz", "emerald", "sapphire", "tile" };
        private static readonly string[] ModelFiles = Array.ConvertAll(Models, name => $"jewel3d-{name}.mesh.bytes");

        /// <summary>The compiled content the game loads.</summary>
        public static IReadOnlyList<string> Files { get; } = AllFiles();

        private readonly IAssetProvider assets;
        private readonly AssetRequest[] requests = new AssetRequest[Models.Length];
        private readonly MeshId[] meshes = new MeshId[Models.Length];
        private readonly Entity[] gems = new Entity[JewelsApp.Size.x * JewelsApp.Size.y];
        private readonly Entity[] tiles = new Entity[JewelsApp.Size.x * JewelsApp.Size.y];
        private ComponentStore<Position3D> positions;
        private ComponentStore<Rotation3D> rotations;
        private ComponentStore<Scale3D> scales;
        private ComponentStore<Previous3D> previous;
        private ComponentStore<Mesh3D> drawn;
        private ComponentStore<BlobShadow3D> shadows;
        // The camera without the shake, the flat picture it lies under, and their width over height.
        private Camera3D still;
        private Rect2D picture;
        private float aspect;
        private float spin;
        private bool built;

        /// <summary>Creates the game over the compiled content and a save store.</summary>
        public Jewels3DApp(IAssetProvider assets, ISaveStore store, ulong seed = 1)
        {
            this.assets = assets ?? throw new ArgumentNullException(nameof(assets));
            Game = new JewelsApp(assets, store, seed, this);
            Stage = new MeshStage(Models.Length, 4 * gems.Length) { Background = new Color(0.11f, 0.086f, 0.19f) };
            Stage.Light = new Light3D { Direction = new float3(0.35f, -0.8f, 0.45f), Color = new Color(0.75f, 0.73f, 0.7f), Ambient = new Color(0.42f, 0.42f, 0.5f) };
            Aim(new Rect2D(new float2(-4.2f, -7.4f), new float2(4.2f, 7.4f)), 9f / 16);
        }

        /// <summary>The rules, the score and the interface.</summary>
        public JewelsApp Game { get; }
        /// <summary>The 3D picture.</summary>
        public MeshStage Stage { get; }
        /// <summary>The world of the game.</summary>
        public World World { get; private set; }
        /// <inheritdoc />
        public IUnderlay Underlay => Stage;

        /// <summary>The entity that shows the gem of a cell.</summary>
        public Entity GemAt(int2 cell) => gems[cell.y * JewelsApp.Size.x + cell.x];

        /// <summary>The mesh of a kind of gem, from 1.</summary>
        public MeshId MeshOf(int kind) => meshes[kind - 1];

        /// <inheritdoc />
        public void BindAudio(AudioQueue queue, SoundCatalog sounds) => Game.BindAudio(queue, sounds);

        // snippet:tap-ray
        /// <inheritdoc />
        public float2 BoardAt(float2 shown)
        {
            var ray = still.ScreenRay((shown - picture.Min) / (picture.Max - picture.Min), aspect);
            // The camera looks down, so every ray of the screen reaches the height of the gems.
            ray.TryHitPlane(new float3(0, GemHeight, 0), new float3(0, 1, 0), out var distance);
            return ray.At(distance).xz;
        }

        /// <inheritdoc />
        public float2 ShownAt(float2 board)
        {
            var screen = still.WorldToScreen(new float3(board.x, GemHeight, board.y), aspect).xy;
            return picture.Min + screen * (picture.Max - picture.Min);
        }
        // endsnippet

        /// <inheritdoc />
        public void Initialize(World world)
        {
            World = world;
            Game.Initialize(world);
            var cells = gems.Length;
            positions = world.Register<Position3D>(2 * cells);
            rotations = world.Register<Rotation3D>(cells);
            scales = world.Register<Scale3D>(cells);
            previous = world.Register<Previous3D>(cells);
            drawn = world.Register<Mesh3D>(2 * cells);
            shadows = world.Register<BlobShadow3D>(cells);
            for (var i = 0; i < requests.Length; i++) requests[i] = assets.Load(ModelFiles[i]);
        }

        /// <inheritdoc />
        public void FixedStep(World world, in InputState input, float deltaTime)
        {
            if (built) new SnapshotTransformsJob { Positions = positions.View(), Rotations = rotations.View(), Scales = scales.View(), Previous = previous.View() }.Run();
            Game.FixedStep(world, input, deltaTime);
            if (Game.Phase == JewelsPhase.Loading) return;
            if (!built)
            {
                if (!Loaded()) return;
                Build(world);
            }

            spin += deltaTime * Turn;
            Follow();
        }

        /// <inheritdoc />
        public void Render(World world, RenderFrame frame)
        {
            Game.Render(world, frame);
            if (!built) return;
            var shake = frame.Camera.Center;
            Aim(new Rect2D(frame.View.Min - shake, frame.View.Max - shake), frame.Screen.Aspect);
            var shaken = still;
            shaken.Position += new float3(shake.x, 0, shake.y);
            Stage.View = shaken;
            Stage.Prepare(world, frame.Alpha, aspect);
        }

        /// <inheritdoc />
        public void Dispose()
        {
            foreach (var request in requests) request?.Dispose();
            Game.Dispose();
            Stage.Dispose();
        }

        private static string[] AllFiles()
        {
            var files = new List<string> { JewelsApp.AtlasFile, JewelsApp.FontFile, JewelsApp.EffectFile };
            files.AddRange(ModelFiles);
            return files.ToArray();
        }

        // A tilted camera whose middle shows what the flat picture shows in its middle, about as large.
        private void Aim(Rect2D flat, float shape)
        {
            picture = flat;
            aspect = math.max(shape, 0.01f);
            var distance = (flat.Max.y - flat.Min.y) * 0.5f / math.tan(math.radians(Fov) * 0.5f);
            var middle = new float3(0, GemHeight, 0);
            var from = middle + distance * new float3(0, math.sin(math.radians(Pitch)), -math.cos(math.radians(Pitch)));
            still = Camera3D.Perspective(from, Camera3D.LookAt(from, middle), math.radians(Fov), 1, distance * 3);
            if (!built) Stage.View = still;
        }

        private bool Loaded()
        {
            foreach (var request in requests)
                if (!request.IsDone) return false;
            return true;
        }

        private void Build(World world)
        {
            for (var i = 0; i < requests.Length; i++)
            {
                if (!requests[i].Succeeded) throw new InvalidOperationException($"The game could not be loaded: {requests[i].Error}");
                meshes[i] = Stage.AddMesh(Models[i], MeshAsset.Load(requests[i].GetBytes()));
            }

            var size = JewelsApp.Size;
            for (var i = 0; i < gems.Length; i++)
            {
                var cell = new int2(i % size.x, i / size.x);
                var at = JewelsApp.MiddleOf(cell);
                var tile = tiles[i] = world.CreateEntity();
                positions.Add(tile, new Position3D { Value = new float3(at.x, 0, at.y) });
                drawn.Add(tile, new Mesh3D { Mesh = meshes[Models.Length - 1], Color = TileColor(cell, false) });

                var gem = gems[i] = world.CreateEntity();
                var start = new float3(at.x, GemHeight, at.y);
                positions.Add(gem, new Position3D { Value = start });
                rotations.Add(gem, new Rotation3D { Value = quaternion.identity });
                scales.Add(gem, new Scale3D { Value = 1 });
                previous.Add(gem, new Previous3D { Position = start, Rotation = quaternion.identity, Scale = 1 });
                drawn.Add(gem, new Mesh3D { Color = uint.MaxValue });
                shadows.Add(gem, new BlobShadow3D { Radius = 0.45f, Strength = 0.5f });
            }

            built = true;
        }

        // Gems and tiles take their places from the rules.
        private void Follow()
        {
            var size = JewelsApp.Size;
            var marked = Game.Marked;
            var chosen = Game.Selected.x >= 0;
            var marking = Game.Phase != JewelsPhase.Over;
            for (var i = 0; i < gems.Length; i++)
            {
                var cell = new int2(i % size.x, i / size.x);
                var tile = Game.Tile(cell);
                var isMarked = marking && math.all(cell == marked);
                var height = GemHeight + (isMarked && chosen ? Lift : 0);
                var gem = gems[i];
                positions.Get(gem).Value = new float3(tile.Position.x, height, tile.Position.y);
                previous.Get(gem).Position = new float3(tile.Previous.x, height, tile.Previous.y);
                // Each gem turns at its own place in the round, leaning towards the camera.
                rotations.Get(gem).Value = math.mul(quaternion.RotateX(-0.2f), quaternion.RotateY(spin + i * 0.9f));
                var empty = tile.Kind == MatchBoard.Empty;
                scales.Get(gem).Value = tile.Scale;
                drawn.Get(gem).Mesh = empty ? default : meshes[tile.Kind - 1];
                shadows.Get(gem).Radius = empty ? 0 : 0.45f * tile.Scale;
                drawn.Get(tiles[i]).Color = TileColor(cell, isMarked);
            }
        }

        private static uint TileColor(int2 cell, bool marked) =>
            marked ? 0xFFB8DCF0u : ((cell.x + cell.y) & 1) == 0 ? 0xFF6A4A52u : 0xFF5A3C46u;
    }
}
