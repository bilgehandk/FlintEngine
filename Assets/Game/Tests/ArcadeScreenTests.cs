using System.IO;
using Flint.Core;
using Flint.Host;
using Game.Arcade;
using NUnit.Framework;
using Unity.Mathematics;

namespace Game.Tests
{
    /// <summary>How the arena fits screens of different shapes.</summary>
    public sealed class ArcadeScreenTests
    {
        private const string Content = "Assets/StreamingAssets/Flint/";
        private ArcadeApp app;
        private HostLoop loop;

        [TearDown]
        public void TearDown()
        {
            loop?.Dispose();
            app?.Dispose();
            loop = null;
            app = null;
        }

        private void Open(ScreenInfo screen, IInputSource input = null)
        {
            var assets = new MemoryAssetProvider();
            foreach (var path in Directory.GetFiles(Content, "arcade*.bytes")) assets.Add(Path.GetFileName(path), File.ReadAllBytes(path));
            app = new ArcadeApp(assets, new MemorySaveStore());
            loop = new HostLoop(app, 256, spriteCapacity: 1024, input: input) { Screen = screen };
            Run(3);
        }

        private void Run(int frames)
        {
            for (var i = 0; i < frames; i++) loop.Frame(1.0 / 60);
        }

        // The rectangle around all wall tiles, found through the game's own question.
        private Rect2D Arena()
        {
            float2 min = 1000, max = -1000;
            for (var x = -14.5f; x < 15; x++)
            for (var y = -14.5f; y < 15; y++)
            {
                if (!app.IsWall(new float2(x, y))) continue;
                min = math.min(min, new float2(x, y) - 0.5f);
                max = math.max(max, new float2(x, y) + 0.5f);
            }

            return new Rect2D(min, max);
        }

        // Phones: with a notch at the top and a home indicator at the bottom, and without either.
        [TestCase(1080, 2340, 0, 0)]
        [TestCase(1170, 2532, 102, 141)]
        [TestCase(750, 1334, 0, 0)]
        [TestCase(1536, 2048, 48, 40)]
        public void Arena_OnATallScreen_FillsItBelowTheTexts(int width, int height, int bottomInset, int topInset)
        {
            var safe = new Rect2D(new float2(0, bottomInset), new float2(width, height - topInset));
            Open(ScreenInfo.FromPixels(width, height, safe));
            var screen = loop.Screen;
            var view = loop.Camera.View(screen.Aspect);
            var size = view.Max - view.Min;
            var arena = Arena();
            var min = (arena.Min - view.Min) / size;
            var max = (arena.Max - view.Min) / size;

            Assert.GreaterOrEqual(min.x, 0, "left");
            Assert.LessOrEqual(max.x, 1, "right");
            Assert.GreaterOrEqual(min.y, screen.SafeArea.Min.y - 1e-4f, "bottom");
            // Two lines of text take 14 hundredths of the height under the top of the safe area.
            Assert.LessOrEqual(max.y, screen.SafeArea.Max.y - 0.14f + 1e-4f, "top");
            var filled = math.max((max.x - min.x) / 1f, (max.y - min.y) / (screen.SafeArea.Max.y - screen.SafeArea.Min.y - 0.14f));
            Assert.GreaterOrEqual(filled, 0.9f, "the arena is as large as one side allows");
            Assert.GreaterOrEqual(max.y - min.y, 0.55f, "most of the height");
        }

        [TestCase(1920, 1080)]
        [TestCase(2532, 1170)]
        [TestCase(1024, 1024)]
        public void Arena_OnAWideOrSquareScreen_StaysAsItWas(int width, int height)
        {
            Open(ScreenInfo.FromPixels(width, height));
            var arena = Arena();
            Assert.AreEqual(new float2(20, 12), arena.Max - arena.Min);
            Assert.AreEqual(float2.zero, loop.Camera.Center);
            Assert.AreEqual(math.max(7.2f, 10.4f / loop.Screen.Aspect), loop.Camera.HalfHeight, 1e-4f);
        }

        private float2 PositionOf(Entity entity) => loop.World.Store<Position2D>().Get(entity).Value;

        private Entity Slime(int index) => loop.World.Store<Velocity2D>().EntityAt(index);

        [Test]
        public void Rotating_MirrorsTheWholeArena_AndBackAgain()
        {
            Open(ScreenInfo.FromPixels(1920, 1080));
            var coin = PositionOf(app.Coin);
            var slime = PositionOf(Slime(0));
            var velocity = loop.World.Store<Velocity2D>().Get(Slime(0)).Value;
            var hash = loop.World.ComputeHash();

            loop.Screen = ScreenInfo.FromPixels(1080, 2340);
            Run(3);
            Assert.AreEqual(new float2(12, 20), Arena().Max - Arena().Min);
            Assert.AreEqual(coin.yx, PositionOf(app.Coin));
            Assert.AreEqual(slime.yx, PositionOf(Slime(0)));
            Assert.AreEqual(velocity.yx, loop.World.Store<Velocity2D>().Get(Slime(0)).Value);
            Assert.AreEqual(slime.yx, loop.World.Store<PreviousPosition2D>().Get(Slime(0)).Value);

            loop.Screen = ScreenInfo.FromPixels(1920, 1080);
            Run(3);
            Assert.AreEqual(hash, loop.World.ComputeHash());
        }

        [Test]
        public void Rotating_WhilePaused_TurnsTheArenaAndStaysPaused()
        {
            var input = new ScriptedKeys();
            Open(ScreenInfo.FromPixels(1920, 1080), input);
            input.Press(InputButton.Start);
            Run(5);
            input.Press(InputButton.Start);
            Run(2);
            Assert.AreEqual(ArcadePhase.Paused, app.Phase);
            var coin = PositionOf(app.Coin);
            var slime = PositionOf(Slime(0));

            loop.Screen = ScreenInfo.FromPixels(1080, 2340);
            Run(4);
            Assert.AreEqual(ArcadePhase.Paused, app.Phase);
            Assert.AreEqual(coin.yx, PositionOf(app.Coin));
            Assert.AreEqual(slime.yx, PositionOf(Slime(0)), "paused things do not move while turning");
            Assert.AreEqual(0, loop.TimeScale);
        }

        [Test]
        public void TallArena_SlimesStayInside_AndNewGamesStartOnTheFloor()
        {
            var input = new ScriptedKeys();
            Open(ScreenInfo.FromPixels(1080, 2340), input);
            foreach (var entity in new[] { app.Player, app.Coin, Slime(0), Slime(1) })
                Assert.IsFalse(app.IsWall(PositionOf(entity)), $"{PositionOf(entity)}");
            input.Press(InputButton.Start);
            Run(2);
            Assert.AreEqual(ArcadePhase.Playing, app.Phase);
            for (var step = 0; step < 1200; step++)
            {
                loop.World.Store<Position2D>().Get(app.Player).Value = 50;
                Run(1);
                for (var i = 0; i < app.SlimeCount; i++)
                {
                    var position = PositionOf(Slime(i));
                    Assert.IsFalse(app.IsWall(position), $"step {step}: {position}");
                    Assert.IsTrue(math.all(math.abs(position) < new float2(6, 10)), $"step {step}: {position}");
                }
            }
        }

        private sealed class ScriptedKeys : IInputSource
        {
            private ulong pressed;

            public void Press(InputButton button) => pressed |= RawInput.Bit(button);

            public void Poll(ref RawInput input)
            {
                input = new RawInput { Pointer = 0.5f, Pressed = pressed, Released = pressed };
                pressed = 0;
            }
        }
    }
}
