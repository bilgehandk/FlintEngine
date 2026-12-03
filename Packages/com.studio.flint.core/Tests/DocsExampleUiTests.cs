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

        // snippet:ui-scroll
        // A field of the screen: how far the list has moved.
        private ScrollState scroll;

        // Between Begin and End. Only the rows in view are drawn, so a thousand cost what ten do.
        private int Scores(Ui ui, in Rect2D window, int[] scores, float deltaTime)
        {
            var clicked = -1;
            var rows = ui.BeginList(100, window, scores.Length, rowHeight: 10, ref scroll, deltaTime);
            for (var i = rows.First; i < rows.End; i++)
            {
                var row = ui.Row(i);
                if (ui.Button(101 + i, row, "")) clicked = i;
                ui.Number(row, scores[i], 4, TextAlign.Right);
            }

            ui.EndList();
            return clicked;
        }
        // endsnippet

        [Test]
        public void Docs_ScrollExample_ReportsTheTappedRow()
        {
            using var library = new SpriteLibrary();
            library.Add("white", new SpriteInfo { Size = 1 });
            library.Add("sheet", new SpriteInfo { Size = new float2(10, 1) });
            using var font = BitmapFont.Create(new FontAsset("sheet", new[] { "0123456789" }), library, "font");
            using var ui = new Ui(font, library, "white", 512);
            var view = new Rect2D(-50, 50);
            var tap = new InputState
            {
                Pointer = 0.5f, Pressed = RawInput.Bit(InputButton.Pointer), Released = RawInput.Bit(InputButton.Pointer),
            };
            ui.Begin(view, view, tap);
            var clicked = Scores(ui, new Rect2D(new float2(-20, -25), new float2(20, 25)), new int[1000], 1f / 60);
            ui.End();
            Assert.AreEqual(2, clicked);
        }

        // snippet:ui-textfield
        // Made once: typing changes it without creating strings.
        private readonly TextBuffer playerName = new TextBuffer(12);

        // Between Begin and End. True when the player confirmed a name, with Enter, "done" on a phone or the button.
        private bool AskName(Ui ui)
        {
            ui.TextField(200, ui.Place(UiAnchor.Center, new float2(60, 10)), playerName, out var entered, "NAME");
            var ok = ui.Button(201, ui.Place(UiAnchor.Center, new float2(30, 9), new float2(0, -13)), "OK", playerName.Length > 0);
            return entered && playerName.Length > 0 || ok;
        }
        // endsnippet

        [Test]
        public void Docs_TextFieldExample_AcceptsATypedName()
        {
            using var library = new SpriteLibrary();
            library.Add("white", new SpriteInfo { Size = 1 });
            library.Add("sheet", new SpriteInfo { Size = new float2(10, 1) });
            using var font = BitmapFont.Create(new FontAsset("sheet", new[] { "NAMEOK" }), library, "font");
            using var ui = new Ui(font, library, "white");
            var view = new Rect2D(-50, 50);
            bool Frame(InputState input)
            {
                ui.Begin(view, view, input);
                var done = AskName(ui);
                ui.End();
                return done;
            }

            Assert.IsFalse(Frame(new InputState
            {
                Pointer = 0.5f, Pressed = RawInput.Bit(InputButton.Pointer), Released = RawInput.Bit(InputButton.Pointer),
            }));
            var typing = new InputState();
            typing.Typed.Add('A');
            typing.Typed.Add('\r');
            Assert.IsTrue(Frame(typing));
            Assert.AreEqual("A", playerName.ToString());
        }

        // snippet:ui-transition
        // Elements of a designed screen come and go by themselves; the screen is drawn as always.
        private static void OpenSettings(UiElementRef menu, UiElementRef settings)
        {
            menu.Hide(UiTransition.SlideFromLeft, 0.3f);
            settings.Show(UiTransition.Pop, 0.3f);
        }
        // endsnippet

        [Test]
        public void Docs_TransitionExample_SwapsTheTwo()
        {
            var menu = UiNode.Create("Menu", UiNodeKind.Group);
            var settings = UiNode.Create("Settings", UiNodeKind.Group);
            settings.Hidden = true;
            var screen = new UiScreen(new[] { menu, settings }, new UiScaler { Mode = UiScaleMode.ConstantPixelSize, ConstantFactor = 1 });
            OpenSettings(screen.Element("Menu"), screen.Element("Settings"));
            Assert.IsTrue(screen.Element("Menu").IsTransitioning);
            Assert.IsTrue(screen.Element("Settings").Active);
        }

        private const string Strings = @"{ ""format"": ""flint.strings"", ""version"": 1,
            ""languages"": [""en"", ""tr""],
            ""strings"": { ""menu.play"": [""PLAY"", ""OYNA""], ""menu.score"": [""SCORE"", ""PUAN""] } }";

        // snippet:ui-language
        // In OnLoad: the saved choice, else English. Screens follow whenever the language changes.
        private static void ChooseLanguage(TextTable texts, SaveData save)
        {
            texts.TrySetLanguage(save.GetString("language", "en"));
        }

        // Immediate widgets ask the table; looking a text up allocates nothing.
        private static void Heading(Ui ui, TextTable texts) =>
            ui.Label(ui.Place(UiAnchor.Top, new float2(60, 10)), texts["menu.score"], 8);
        // endsnippet

        [Test]
        public void Docs_LanguageExample_ReadsTheSavedChoice()
        {
            var texts = TextJson.Parse(Strings);
            var save = new SaveData();
            save.SetString("language", "tr");
            ChooseLanguage(texts, save);
            Assert.AreEqual("OYNA", texts["menu.play"]);
            using var library = new SpriteLibrary();
            library.Add("white", new SpriteInfo { Size = 1 });
            library.Add("sheet", new SpriteInfo { Size = new float2(10, 1) });
            using var font = BitmapFont.Create(new FontAsset("sheet", new[] { "PUAN" }), library, "font");
            using var ui = new Ui(font, library, "white");
            ui.Begin(new Rect2D(-50, 50), new Rect2D(-50, 50), default);
            Heading(ui, texts);
            ui.End();
            Assert.AreEqual(4, ui.Stream.Count);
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
