using System.IO;
using Flint.Core;
using Flint.Core3D;
using Flint.Host;
using Flint.Host3D;
using Flint.TestSupport;
using Game.Jewels;
using Game.Jewels3D;
using NUnit.Framework;
using Unity.Mathematics;

namespace Game.Tests
{
    // The match three sample with its board in 3D: the same rules, played by tapping what is seen.
    public sealed class Jewels3DTests
    {
        private sealed class ScriptedInput : IInputSource
        {
            public RawInput Next = new RawInput { Pointer = 0.5f };

            public void Poll(ref RawInput input)
            {
                input = Next;
                Next.Pressed = Next.Released = 0;
            }
        }

        private const string Content = "Assets/StreamingAssets/Flint/";
        private Jewels3DApp app;
        private ScriptedInput input;
        private HostLoop loop;

        [SetUp]
        public void SetUp()
        {
            var provider = new MemoryAssetProvider();
            foreach (var file in Jewels3DApp.Files) provider.Add(file, File.ReadAllBytes(Content + file));
            app = new Jewels3DApp(provider, new MemorySaveStore(), seed: 5);
            input = new ScriptedInput();
            loop = new HostLoop(app, 512, spriteCapacity: 1024, input: input) { Screen = ScreenInfo.FromPixels(540, 960) };
            Run(3);
            Settle();
        }

        [TearDown]
        public void TearDown()
        {
            loop.Dispose();
            app.Dispose();
        }

        private void Run(int frames)
        {
            for (var i = 0; i < frames; i++) loop.Frame(1.0 / 60);
        }

        private void Settle()
        {
            for (var i = 0; i < 900 && app.Game.Phase != JewelsPhase.Waiting; i++) Run(1);
            Assert.AreEqual(JewelsPhase.Waiting, app.Game.Phase);
        }

        private void Tap(float2 screen)
        {
            input.Next.Pointer = screen;
            input.Next.Held = input.Next.Pressed = RawInput.Bit(InputButton.Pointer);
            Run(1);
            input.Next.Held = 0;
            input.Next.Released = RawInput.Bit(InputButton.Pointer);
            Run(1);
        }

        [Test]
        public void EveryCell_IsAGemOnATile_WhereTheScreenShowsIt()
        {
            var size = app.Game.Board.Size;
            // A tile and a gem per cell, and their shadows.
            Assert.AreEqual(3 * size.x * size.y, app.Stage.Queue.InstanceCount);
            for (var y = 0; y < size.y; y++)
            for (var x = 0; x < size.x; x++)
            {
                var screen = app.Game.ScreenOf(new int2(x, y));
                Assert.IsTrue(math.all(screen > 0 & screen < 1), $"cell {x},{y} at {screen}");
                Assert.IsTrue(app.Stage.TryPick(app.World, screen, 540f / 960, out var hit), $"cell {x},{y}");
                Assert.AreEqual(app.GemAt(new int2(x, y)), hit, $"cell {x},{y}");
            }
        }

        [Test]
        public void TappingTwoGemsThatMakeALine_Scores()
        {
            Assert.IsTrue(app.Game.Board.TryFindMove(out var a, out var b));

            Tap(app.Game.ScreenOf(a));
            Assert.AreEqual(a, app.Game.Selected);
            Tap(app.Game.ScreenOf(b));
            Run(15);
            Settle();

            Assert.Greater(app.Game.Score, 0);
            Assert.AreEqual(JewelsApp.Moves - 1, app.Game.MovesLeft);
        }

        [Test]
        public void TheGemsFollowTheBoard_AndTurn()
        {
            var cell = new int2(2, 3);
            var gem = app.GemAt(cell);
            var drawn = app.World.Store<Mesh3D>().Get(gem);
            var before = app.World.Store<Rotation3D>().Get(gem).Value;

            Run(10);

            Assert.AreEqual(app.MeshOf(app.Game.Board[cell]).Value, drawn.Mesh.Value);
            Assert.AreNotEqual(before.value, app.World.Store<Rotation3D>().Get(gem).Value.value);
        }

        [Test]
        public void AWaitingBoard_DrawsWithoutAllocating()
        {
            Run(30);
            System.Action frame = () => loop.Frame(1.0 / 60);

            AllocAssert.Zero(frame);
        }
    }
}
