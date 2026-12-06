using System;
using System.Collections.Generic;
using Flint.Core;
using Flint.TestSupport;
using NUnit.Framework;
using Unity.Mathematics;

namespace Flint.Host.EditorTests
{
    public sealed class HostLoopTests
    {
        private sealed class CountingApp : IFlintApp
        {
            public int Initialized, Steps, Renders;
            public float LastDelta, LastAlpha;
            public SpriteRenderQueue LastQueue;
            public List<string> Log;
            public readonly List<InputState> StepInputs = new List<InputState>(64);
            public InputState FrameInput;
            public Action<RenderFrame> OnRender;
            public bool Record = true;

            public void Initialize(World world) => Initialized++;

            public void FixedStep(World world, in InputState input, float deltaTime)
            {
                Steps++;
                LastDelta = deltaTime;
                if (Record) StepInputs.Add(input);
            }

            public void Render(World world, RenderFrame frame)
            {
                Renders++;
                LastAlpha = frame.Alpha;
                LastQueue = frame.Sprites;
                FrameInput = frame.Input;
                Log?.Add("render");
                OnRender?.Invoke(frame);
            }
        }

        private sealed class RecordingDrawer : ISpriteDrawer
        {
            public readonly List<string> Log = new List<string>();
            public SpriteRenderQueue LastQueue;
            public int Draws;

            public void Draw(SpriteRenderQueue queue)
            {
                Draws++;
                LastQueue = queue;
                Log.Add("draw");
            }
        }

        private sealed class FakeInput : IInputSource
        {
            public RawInput Next;
            public int Polls;
            public RawInput Seen;

            public void Poll(ref RawInput input)
            {
                Polls++;
                Seen = input;
                input = Next;
                Next.Pressed = Next.Released = 0;
            }
        }

        private sealed class TypingApp : IFlintApp, ITextApp
        {
            public TextBuffer EditedText { get; set; }
            public void Initialize(World world) { }
            public void FixedStep(World world, in InputState input, float deltaTime) { }
            public void Render(World world, RenderFrame frame) { }
        }

        private sealed class TypingInput : ITextInputSource
        {
            public TextBuffer Edited;
            public void Edit(TextBuffer text) => Edited = text;
            public void Poll(ref RawInput input) { }
        }

        [Test]
        public void TheTiltsOfTheWorld_AreHandedToTheSpriteQueueWheneverTheyAreRegistered()
        {
            var app = new CountingApp();
            using var loop = new HostLoop(app, 4);
            loop.Frame(0.02f);
            Assert.IsNull(app.LastQueue.Tilts);

            var tilts = loop.World.Register<Tilt2D>(1);
            loop.Frame(0.02f);

            Assert.AreSame(tilts, app.LastQueue.Tilts);
        }

        [Test]
        public void TheFarSidesOfTheWorld_AreHandedToTheSpriteQueueWheneverTheyAreRegistered()
        {
            var app = new CountingApp();
            using var loop = new HostLoop(app, 4);
            loop.Frame(0.02f);
            Assert.IsNull(app.LastQueue.Backs);

            var backs = loop.World.Register<Back2D>(1);
            loop.Frame(0.02f);

            Assert.AreSame(backs, app.LastQueue.Backs);
        }

        [Test]
        public void TheSlicesAndMasksOfTheWorld_AreHandedToTheSpriteQueue()
        {
            var app = new CountingApp();
            using var loop = new HostLoop(app, 4);
            loop.Frame(0.02f);
            Assert.IsNull(app.LastQueue.Slices);
            Assert.IsNull(app.LastQueue.Masks);
            Assert.IsNull(app.LastQueue.Masked);

            var slices = loop.World.Register<Sliced2D>(1);
            var masks = loop.World.Register<Mask2D>(1);
            var masked = loop.World.Register<Masked2D>(1);
            loop.Frame(0.02f);

            Assert.AreSame(slices, app.LastQueue.Slices);
            Assert.AreSame(masks, app.LastQueue.Masks);
            Assert.AreSame(masked, app.LastQueue.Masked);
        }

        [Test]
        public void HostLoop_Frame_TellsTheSourceWhatTheAppEdits()
        {
            var app = new TypingApp { EditedText = new TextBuffer(4) };
            var input = new TypingInput();
            using var loop = new HostLoop(app, 16, input: input);
            loop.Frame(1.0 / 60);
            Assert.AreSame(app.EditedText, input.Edited);
            loop.Paused = true;
            loop.Frame(1.0 / 60);
            Assert.IsNull(input.Edited, "a game stopped for inspection takes no typing");
            loop.Paused = false;
            app.EditedText = null;
            loop.Frame(1.0 / 60);
            Assert.IsNull(input.Edited);
        }

        [Test]
        public void Rewind_PassesWhatIsEditedOn()
        {
            var app = new TypingApp { EditedText = new TextBuffer(4) };
            var input = new TypingInput();
            using var history = new FlintRewind(save => app, new MemorySaveStore(), new RewindSettings { Input = input, Capacity = 8 });
            history.Frame(1.0 / 60);
            Assert.AreSame(app.EditedText, input.Edited);
            input.Edited = null;
            history.Seek(1);
            Assert.IsNull(input.Edited, "playing recorded frames again opens no keyboard");
        }

        private const double Step = 1.0 / 60;
        private static readonly ulong Fire = RawInput.Bit(InputButton.Primary);

        [Test]
        public void HostLoop_Frame_RunsFixedStepsThenRendersOnce()
        {
            var app = new CountingApp();
            using var loop = new HostLoop(app, 16);
            Assert.AreEqual(2, loop.Frame(2.5 / 60));
            Assert.AreEqual(1, app.Initialized);
            Assert.AreEqual(2, app.Steps);
            Assert.AreEqual(1, app.Renders);
            Assert.AreEqual(1f / 60, app.LastDelta, 1e-6f);
            Assert.AreEqual(0.5f, app.LastAlpha, 1e-4f);
            Assert.AreEqual(2, loop.Tick);
        }

        [Test]
        public void HostLoop_Frame_DrawsTheQueueTheAppPrepared()
        {
            var drawer = new RecordingDrawer();
            var app = new CountingApp { Log = drawer.Log };
            using var loop = new HostLoop(app, 16, drawer);
            loop.Frame(Step);
            loop.Frame(Step);
            Assert.AreEqual(2, drawer.Draws);
            Assert.AreSame(loop.Sprites, app.LastQueue);
            Assert.AreSame(loop.Sprites, drawer.LastQueue);
            CollectionAssert.AreEqual(new[] { "render", "draw", "render", "draw" }, drawer.Log);
        }

        [Test]
        public void HostLoop_Sprites_UsesTheRequestedCapacity()
        {
            using var loop = new HostLoop(new CountingApp(), 16, spriteCapacity: 8);
            var sprites = loop.World.Register<Sprite2D>(8);
            var positions = loop.World.Register<Position2D>(8);
            using var table = new SpriteTable(1);
            var id = table.Add(new SpriteInfo { Size = 1, Pivot = 0.5f });
            for (var i = 0; i < 8; i++)
            {
                var e = loop.World.CreateEntity();
                positions.Add(e, default);
                sprites.Add(e, new Sprite2D { Sprite = id, Scale = 1 });
            }

            loop.Sprites.Prepare(sprites, positions, table, new Rect2D(-1, 1));
            Assert.AreEqual(8, loop.Sprites.QuadCount);
            Assert.AreEqual(0, loop.Sprites.GrowthCount);
        }

        [Test]
        public void HostLoop_Dispose_ReleasesTheQueue()
        {
            var loop = new HostLoop(new CountingApp(), 16);
            var queue = loop.Sprites;
            loop.Dispose();
            Assert.Throws<ObjectDisposedException>(() => queue.ChunkVertices(0));
        }

        [Test]
        public void HostLoop_Constructor_RejectsBadArguments()
        {
            Assert.Throws<ArgumentNullException>(() => new HostLoop(null, 16));
            Assert.Throws<ArgumentOutOfRangeException>(() => new HostLoop(new CountingApp(), 16, spriteCapacity: -1));
        }

        [Test]
        public void HostLoop_Frame_PollsInputExactlyOncePerFrame()
        {
            var input = new FakeInput();
            using var loop = new HostLoop(new CountingApp(), 16, input: input);
            loop.Frame(3 * Step);
            loop.Frame(0);
            Assert.AreEqual(2, input.Polls);
        }

        [Test]
        public void HostLoop_Poll_ReceivesThePreviousResult()
        {
            var input = new FakeInput { Next = new RawInput { Pointer = 0.25f } };
            using var loop = new HostLoop(new CountingApp(), 16, input: input);
            loop.Frame(Step);
            loop.Frame(Step);
            Assert.AreEqual(new float2(0.25f, 0.25f), input.Seen.Pointer);
        }

        [Test]
        public void HostLoop_Frame_GivesAPressToTheFirstStepOnly()
        {
            var input = new FakeInput { Next = new RawInput { Held = Fire } };
            var app = new CountingApp();
            using var loop = new HostLoop(app, 16, input: input);
            loop.Frame(3 * Step);
            Assert.AreEqual(3, app.StepInputs.Count);
            Assert.AreEqual(Fire, app.StepInputs[0].Pressed);
            Assert.AreEqual(0UL, app.StepInputs[1].Pressed);
            Assert.AreEqual(0UL, app.StepInputs[2].Pressed);
            Assert.AreEqual(Fire, app.StepInputs[2].Held);
        }

        [Test]
        public void HostLoop_Frame_KeepsAPressUntilAStepRuns()
        {
            var input = new FakeInput { Next = new RawInput { Pressed = Fire, Released = Fire } };
            var app = new CountingApp();
            using var loop = new HostLoop(app, 16, input: input);
            loop.Frame(0.25 * Step);
            Assert.AreEqual(0, app.StepInputs.Count);
            Assert.AreEqual(Fire, app.FrameInput.Pressed, "the frame sees its own edges immediately");
            loop.Frame(Step);
            Assert.AreEqual(1, app.StepInputs.Count);
            Assert.AreEqual(Fire, app.StepInputs[0].Pressed);
            Assert.AreEqual(0UL, app.FrameInput.Pressed, "the frame does not see older edges again");
        }

        [Test]
        public void HostLoop_Pointer_IsMappedThroughTheCameraOfTheLastRender()
        {
            var input = new FakeInput { Next = new RawInput { Pointer = new float2(1, 1) } };
            var app = new CountingApp { OnRender = f => f.Camera = new Camera2D(new float2(100, 0), 10) };
            using var loop = new HostLoop(app, 16, input: input) { Screen = ScreenInfo.FromPixels(200, 100) };

            loop.Frame(Step);
            Assert.AreEqual(new float2(10, 5), app.StepInputs[0].PointerWorld, "default camera before the first render");
            loop.Frame(Step);
            Assert.AreEqual(new float2(120, 10), app.StepInputs[1].PointerWorld);
            Assert.AreEqual(new float2(120, 10), app.FrameInput.PointerWorld);
        }

        [Test]
        public void HostLoop_TimeScaleZero_PausesStepsButKeepsRendering()
        {
            var app = new CountingApp();
            using var loop = new HostLoop(app, 16);
            loop.Frame(0.5 * Step);
            loop.TimeScale = 0;
            for (var i = 0; i < 10; i++) Assert.AreEqual(0, loop.Frame(Step));
            Assert.AreEqual(11, app.Renders);
            Assert.AreEqual(0.5f, app.LastAlpha, 1e-4f, "a paused frame must not move");
        }

        [Test]
        public void HostLoop_Pause_DoesNotReplayPressesAfterResuming()
        {
            var input = new FakeInput();
            var app = new CountingApp();
            using var loop = new HostLoop(app, 16, input: input);
            loop.TimeScale = 0;
            input.Next = new RawInput { Pressed = Fire, Released = Fire };
            loop.Frame(Step);
            Assert.AreEqual(Fire, app.FrameInput.Pressed, "menus read frame input while paused");
            loop.TimeScale = 1;
            loop.Frame(Step);
            Assert.AreEqual(0UL, app.StepInputs[0].Pressed);
        }

        [Test]
        public void HostLoop_App_CanPauseAndResumeThroughTheFrame()
        {
            var input = new FakeInput();
            var app = new CountingApp();
            app.OnRender = f =>
            {
                if (f.Input.WasPressed(InputButton.Start)) f.TimeScale = f.TimeScale == 0 ? 1 : 0;
            };
            using var loop = new HostLoop(app, 16, input: input);
            var start = RawInput.Bit(InputButton.Start);

            input.Next = new RawInput { Pressed = start, Released = start };
            loop.Frame(Step);
            Assert.AreEqual(0, loop.TimeScale);
            Assert.AreEqual(0, loop.Frame(Step));
            input.Next = new RawInput { Pressed = start, Released = start };
            loop.Frame(Step);
            Assert.AreEqual(1, loop.Frame(Step));
        }

        [TestCase(0.5f, 60)]
        [TestCase(1f, 120)]
        [TestCase(2f, 240)]
        public void HostLoop_TimeScale_ScalesTheNumberOfSteps(float scale, int expected)
        {
            var app = new CountingApp { Record = false };
            using var loop = new HostLoop(app, 16);
            loop.TimeScale = scale;
            for (var i = 0; i < 120; i++) loop.Frame(Step);
            Assert.AreEqual(expected, app.Steps);
            Assert.AreEqual(1f / 60, app.LastDelta, 1e-6f, "the step length never changes");
        }

        [TestCase(-1f)]
        [TestCase(float.NaN)]
        [TestCase(float.PositiveInfinity)]
        public void HostLoop_TimeScale_RejectsInvalidValues(float scale)
        {
            using var loop = new HostLoop(new CountingApp(), 16);
            Assert.Throws<ArgumentOutOfRangeException>(() => loop.TimeScale = scale);
            Assert.AreEqual(1, loop.TimeScale);
        }

        [Test]
        public void HostLoop_RenderFrame_DescribesTheScreenAndCamera()
        {
            var screen = ScreenInfo.FromPixels(400, 200, new Rect2D(new float2(40, 0), new float2(400, 200)));
            Rect2D view = default, safe = default;
            ScreenInfo seen = default;
            var delta = 0f;
            var app = new CountingApp
            {
                OnRender = f =>
                {
                    f.Camera = new Camera2D(new float2(1, 2), 4);
                    view = f.View;
                    safe = f.SafeView;
                    seen = f.Screen;
                    delta = f.DeltaTime;
                },
            };
            using var loop = new HostLoop(app, 16) { Screen = screen };
            loop.Frame(0.02);

            Assert.AreEqual(new int2(400, 200), seen.Size);
            Assert.AreEqual(0.02f, delta, 1e-6f);
            Assert.AreEqual(new float2(-7, -2), view.Min);
            Assert.AreEqual(new float2(9, 6), view.Max);
            Assert.AreEqual(-5.4f, safe.Min.x, 1e-5f);
            Assert.AreEqual(9f, safe.Max.x, 1e-5f);
            Assert.AreEqual(4, loop.Camera.HalfHeight);
        }

        [Test]
        public void HostLoop_PixelsPerUnit_SnapsTheCameraAndTheView()
        {
            Rect2D view = default;
            var app = new CountingApp
            {
                OnRender = f =>
                {
                    f.PixelsPerUnit = 16;
                    f.Camera = new Camera2D(0, 5);
                    view = f.View;
                },
            };
            using var loop = new HostLoop(app, 16) { Screen = ScreenInfo.FromPixels(1920, 1080) };
            loop.Frame(Step);
            Assert.AreEqual(5.625f, loop.Camera.HalfHeight, 1e-5f);
            Assert.AreEqual(11.25f, view.Max.y - view.Min.y, 1e-4f);
        }

        [Test]
        public void HostLoop_Screen_DefaultsToAUsableSize()
        {
            using var loop = new HostLoop(new CountingApp(), 16);
            Assert.AreEqual(new int2(1920, 1080), loop.Screen.Size);
        }

        [TestCase(double.NaN)]
        [TestCase(-1.0)]
        [TestCase(double.PositiveInfinity)]
        public void HostLoop_Frame_ReportsZeroDeltaForInvalidTimes(double bad)
        {
            var delta = -1f;
            var app = new CountingApp { OnRender = f => delta = f.DeltaTime };
            using var loop = new HostLoop(app, 16);
            Assert.AreEqual(0, loop.Frame(bad));
            Assert.AreEqual(0f, delta);
        }

        [Test]
        public void HostLoop_Frame_DoesNotAllocate()
        {
            var input = new FakeInput { Next = new RawInput { Held = Fire } };
            var app = new CountingApp { Record = false, OnRender = f => { f.PixelsPerUnit = 16; var unused = f.SafeView; } };
            using var loop = new HostLoop(app, 16, input: input);
            Action frame = () => loop.Frame(Step);
            AllocAssert.Zero(frame);
        }

        [Test]
        public void HostLoop_Constructor_PropagatesInitializeFailure()
        {
            Assert.Throws<InvalidOperationException>(() => new HostLoop(new FailingApp(), 16));
        }

        private sealed class FailingApp : IFlintApp
        {
            public void Initialize(World world) => throw new InvalidOperationException("boom");
            public void FixedStep(World world, in InputState input, float deltaTime) { }
            public void Render(World world, RenderFrame frame) { }
        }

        /// <summary>A small game: an entity steered by input that drops a marker on every press.</summary>
        private sealed class SteeringApp : IFlintApp
        {
            public readonly List<InputState> Recorded = new List<InputState>();
            private ComponentStore<Position2D> positions;
            private Entity player;

            public void Initialize(World world)
            {
                positions = world.Register<Position2D>(256);
                player = world.CreateEntity();
                positions.Add(player, default);
            }

            public void FixedStep(World world, in InputState input, float deltaTime)
            {
                Recorded.Add(input);
                positions.Get(player).Value += input.Move * 4 * deltaTime;
                if (input.WasPressed(InputButton.Primary)) positions.Add(world.CreateEntity(), positions.Get(player));
            }

            public void Render(World world, RenderFrame frame) { }
        }

        [Test]
        public void HostLoop_RecordedStepInput_ReplaysTheSimulationExactly([Values(1, 2, 3)] int seed)
        {
            var random = new FlintRandom((ulong)seed);
            var input = new FakeInput();
            var app = new SteeringApp();
            using var loop = new HostLoop(app, 256, input: input);
            for (var frame = 0; frame < 300; frame++)
            {
                input.Next = new RawInput { Held = (ulong)random.NextInt(0, 32) };
                loop.Frame(random.NextFloat(0, 0.04f));
            }

            var replay = new SteeringApp();
            using var world = new World(256);
            replay.Initialize(world);
            foreach (var step in app.Recorded) replay.FixedStep(world, step, 1f / 60);

            Assert.Greater(app.Recorded.Count, 100, $"seed {seed}");
            Assert.AreEqual(loop.World.ComputeHash(), world.ComputeHash(), $"seed {seed}");
        }
    }
}
