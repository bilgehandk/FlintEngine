using NUnit.Framework;
using Unity.Jobs;
using Unity.Mathematics;

namespace Flint.Core.Tests
{
    // The documentation site quotes the marked regions, so they are compiled and run with every test pass.
    public sealed class DocsExampleUiTests
    {
        // snippet:ui-menu
        private enum Screen
        {
            Menu,
            Playing,
        }

        // Called from Render. The widgets report clicks; the game decides what they mean.
        private static Screen Menu(Ui ui, in Rect2D view, in Rect2D safe, in InputState input, ref float volume)
        {
            var next = Screen.Menu;
            ui.Begin(view, safe, input);
            ui.Label(ui.Place(UiAnchor.Top, new float2(80, 20), new float2(0, -5)), "EMBER RUN", 10);
            if (ui.Button(1, ui.Place(UiAnchor.Center, new float2(40, 10)), "PLAY")) next = Screen.Playing;
            ui.Slider(2, ui.Place(UiAnchor.Center, new float2(40, 6), new float2(0, -12)), ref volume);
            ui.End();
            // frame.Sprites.Prepare(..., ui.Stream) draws it.
            return next;
        }
        // endsnippet

        [Test]
        public void Docs_UiExample_StartsTheGameWhenPlayIsClicked()
        {
            using var library = new SpriteLibrary();
            library.Add("white", new SpriteInfo { Size = 1 });
            library.Add("sheet", new SpriteInfo { Size = new float2(10, 1) });
            using var font = BitmapFont.Create(new FontAsset("sheet", new[] { "EMBRUNPLAY" }), library, "font");
            using var ui = new Ui(font, library, "white");
            var view = new Rect2D(-50, 50);
            var volume = 1f;
            var tap = new InputState
            {
                Pointer = 0.5f, Pressed = RawInput.Bit(InputButton.Pointer), Released = RawInput.Bit(InputButton.Pointer),
            };
            Assert.AreEqual(Screen.Playing, Menu(ui, view, view, tap, ref volume));
        }

        // snippet:ui-layout
        // layout = UiLayout.Load(bytes of menu.ui.bytes); values = layout.CreateValues(); play = layout.IndexOf("play");
        private static bool DrawMenu(Ui ui, UiLayout layout, float[] values, int play,
            in Rect2D view, in Rect2D safe, in InputState input)
        {
            ui.Begin(view, safe, input);
            // The position of the button clicked, or of the toggle or slider changed; -1 for nothing.
            var acted = layout.Draw(ui, values);
            ui.End();
            return acted == play;
        }
        // endsnippet

        [Test]
        public void Docs_LayoutExample_ReportsThePlayButton()
        {
            using var library = new SpriteLibrary();
            library.Add("white", new SpriteInfo { Size = 1 });
            library.Add("sheet", new SpriteInfo { Size = new float2(10, 1) });
            using var font = BitmapFont.Create(new FontAsset("sheet", new[] { "PLAY" }), library, "font");
            using var ui = new Ui(font, library, "white");
            var layout = UiLayout.Load(UiJson.Compile(
                "{\"format\":\"flint.ui\",\"version\":1,\"elements\":[{\"name\":\"play\",\"kind\":\"button\",\"size\":[40,10],\"text\":\"PLAY\"}]}"));
            var view = new Rect2D(-50, 50);
            var tap = new InputState
            {
                Pointer = 0.5f, Pressed = RawInput.Bit(InputButton.Pointer), Released = RawInput.Bit(InputButton.Pointer),
            };
            Assert.IsTrue(DrawMenu(ui, layout, layout.CreateValues(), layout.IndexOf("play"), view, view, tap));
        }

        [Test]
        public void Docs_TweenAndGestureExample_Works()
        {
            using var world = new World(4);
            var positions = world.Register<Position2D>(4);
            var sprites = world.Register<Sprite2D>(4);
            var tweens = world.Register<Tween2D>(4);
            var coin = world.CreateEntity();
            sprites.Add(coin, default);
            var gestures = new GestureRecognizer();
            var input = new InputState
            {
                Pointer = 0.5f, Pressed = RawInput.Bit(InputButton.Pointer), Released = RawInput.Bit(InputButton.Pointer),
            };
            var tapped = false;
            const float deltaTime = 0.25f;

            // snippet:tween-gesture
            // A coin that pulses for ever.
            var pulse = Tween2D.Scale(1, 1.4f, 0.5f, Ease.SineInOut);
            pulse.Mode = TweenMode.PingPong;
            tweens.Add(coin, pulse);

            // In FixedStep. The recognizer is a field: it remembers the touch between steps.
            new TweenJob { Tweens = tweens.View(), Positions = positions.View(), Sprites = sprites.View(), DeltaTime = deltaTime }.Run();
            if (gestures.Update(input, deltaTime, aspect: 0.5f, out var gesture))
                tapped = gesture.Kind == GestureKind.Tap;
            // endsnippet

            Assert.IsTrue(tapped);
            Assert.AreEqual(1.2f, sprites.Get(coin).Scale.x, 1e-5f);
        }
    }
}
