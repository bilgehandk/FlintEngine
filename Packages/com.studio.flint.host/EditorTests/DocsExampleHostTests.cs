using System;
using Flint.Core;
using NUnit.Framework;
using Unity.Jobs;
using Unity.Mathematics;

namespace Flint.Host.EditorTests
{
    // The documentation site quotes the marked regions, so they are compiled and run with every test pass.
    public sealed class DocsExampleHostTests
    {
        // snippet:app
        public sealed class PlayerApp : IFlintApp, IDisposable
        {
            private readonly SpriteTable table = new SpriteTable(1);
            private ComponentStore<Position2D> positions;
            private ComponentStore<PreviousPosition2D> previous;
            private ComponentStore<Sprite2D> sprites;
            private Entity player;

            public void Initialize(World world)
            {
                positions = world.Register<Position2D>(1);
                previous = world.Register<PreviousPosition2D>(1);
                sprites = world.Register<Sprite2D>(1);
                var square = table.Add(new SpriteInfo { Uv = new float4(0, 0, 1, 1), Size = 1, Pivot = 0.5f });

                player = world.CreateEntity();
                positions.Add(player, default);
                previous.Add(player, default);
                sprites.Add(player, new Sprite2D { Sprite = square, Color = uint.MaxValue, Scale = 1 });
            }

            public void FixedStep(World world, in InputState input, float deltaTime)
            {
                // First remember where everything was, then move it.
                new SnapshotPositionsJob { Positions = positions.View(), Previous = previous.View() }.Run();
                positions.Get(player).Value += input.Move * 8 * deltaTime;
            }

            public void Render(World world, RenderFrame frame)
            {
                if (frame.Input.WasPressed(InputButton.Start)) frame.TimeScale = frame.TimeScale > 0 ? 0 : 1;

                var focus = math.lerp(previous.Get(player).Value, positions.Get(player).Value, frame.Alpha);
                frame.Camera = new Camera2D(focus, 7);
                frame.Sprites.Prepare(sprites, positions, table, frame.View, previous, frame.Alpha);
            }

            public void Dispose() => table.Dispose();
        }
        // endsnippet

        private sealed class Keys : IInputSource
        {
            public ulong Held;
            public void Poll(ref RawInput input) => input = new RawInput { Held = Held, Pointer = 0.5f };
        }

        [Test]
        public void Docs_AppExample_MovesDrawsAndPauses()
        {
            using var app = new PlayerApp();
            var keys = new Keys { Held = RawInput.Bit(InputButton.Right) };
            using var loop = new HostLoop(app, 16, input: keys);
            for (var i = 0; i < 30; i++) loop.Frame(1.0 / 60);

            Assert.AreEqual(1, loop.Sprites.QuadCount);
            Assert.AreEqual(4, loop.Camera.Center.x, 0.2f);

            keys.Held = RawInput.Bit(InputButton.Start);
            loop.Frame(1.0 / 60);
            Assert.AreEqual(0, loop.TimeScale);
        }

        [Test]
        public void Docs_ReplayExample_ReproducesTheWorld()
        {
            var recorded = new System.Collections.Generic.List<InputState>
            {
                new InputState { Move = new float2(1, 0) },
                new InputState { Move = new float2(0, 1) },
            };
            ulong Play()
            {
                using var app = new PlayerApp();
                // snippet:replay
                using var world = new World(16);
                app.Initialize(world);
                foreach (var step in recorded) app.FixedStep(world, step, 1f / 60);
                var hash = world.ComputeHash();
                // endsnippet
                return hash;
            }

            Assert.AreEqual(Play(), Play());
        }

        [Test]
        public void Docs_BindingsExample_AddsAKey()
        {
            // snippet:bindings
            var bindings = new System.Collections.Generic.List<KeyBinding>(UnityInputSource.DefaultBindings())
            {
                new KeyBinding(UnityEngine.KeyCode.LeftShift, InputButton.Secondary),
            };
            var source = new UnityInputSource(new UnityInputBackend(), bindings.ToArray());
            // endsnippet
            Assert.IsNotNull(source);
        }

        [Test]
        public void Docs_CameraExample_MapsThePointerAndSnaps()
        {
            // snippet:camera
            var camera = new Camera2D(center: new float2(10, 5), halfHeight: 6);
            var screen = new int2(1920, 1080);

            // Integer zoom for 16 pixel art; the view only ever grows.
            var snapped = PixelPerfect.Snap(camera, screen, pixelsPerUnit: 16);
            var view = snapped.View(screen.x / (float)screen.y);

            // Where in the world is the middle of the right screen edge?
            var edge = snapped.ScreenToWorld(new float2(1, 0.5f), screen.x / (float)screen.y);
            // endsnippet
            Assert.AreEqual(view.Max.x, edge.x, 1e-4f);
            Assert.GreaterOrEqual(snapped.HalfHeight, 6);
        }
    }
}
