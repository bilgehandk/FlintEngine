using System;
using System.Collections.Generic;
using Flint.Core;
using Flint.Host;
using Flint.TestSupport;
using NUnit.Framework;
using Unity.Mathematics;

namespace Flint.Tools.Tests
{
    // The host side of a game made of behaviours, driven frame by frame in the editor.
    public sealed class FlintGameTests
    {
        private sealed class Game : FlintGame
        {
            public Action<Game> Build;

            public Game(IAssetProvider assets, GameFiles files) : base(assets, new MemorySaveStore(), files)
            {
            }

            protected override void OnLoad() => Build?.Invoke(this);
        }

        private sealed class Counter : FlintBehaviour
        {
            public int Started, Updated, Drawn;
            public float MinimumDelta = float.MaxValue;
            public Action<Counter> Gui;
            public BehaviourScene S => Scene;

            protected override void Start() => Started++;

            protected override void Update()
            {
                Updated++;
                MinimumDelta = math.min(MinimumDelta, Time.deltaTime);
            }

            public Ui Shown;

            protected override void OnGUI(Ui ui)
            {
                Shown = ui;
                Drawn++;
                Gui?.Invoke(this);
            }
        }

        private Game game;
        private HostLoop loop;

        [TearDown]
        public void TearDown()
        {
            loop?.Dispose();
            game?.Dispose();
            loop = null;
            game = null;
        }

        private static MemoryAssetProvider Assets()
        {
            var atlas = new SpriteAtlas(32, 32, new[]
            {
                new NamedSprite("pixel", new SpriteInfo { Uv = 1, Size = 1, Pivot = 0.5f }),
                new NamedSprite("sheet", new SpriteInfo { Uv = 1, Size = new float2(10, 1) }),
            });
            var assets = new MemoryAssetProvider();
            assets.Add("t.atlas.bytes", atlas.ToBytes());
            assets.Add("t.font.bytes", new FontAsset("sheet", new[] { "0123456789" }).ToBytes());
            assets.Add("t.fx.bytes", EffectJson.Compile(
                "{ \"format\": \"flint.effects\", \"version\": 1, \"effects\": [ { \"name\": \"a\", \"sprite\": \"pixel\", \"burst\": 4, \"lifetime\": 0.5 } ] }"));
            return assets;
        }

        private void Start(Action<Game> build, bool effects = false, string fontName = "t", string screen = null, IInputSource source = null)
        {
            var assets = Assets();
            var button = UiNode.Create("Play", UiNodeKind.Button);
            assets.Add("t.strings.bytes", new TextTable(new[] { "en", "tr" }, new[] { "play" }, new[] { new[] { "1", "2" } }).ToBytes());
            var label = UiNode.Create("Title", UiNodeKind.Text);
            label.Text = "@play";
            assets.Add("title.screen.bytes", new UiScreen(new[] { label }, new UiScaler { Mode = UiScaleMode.ConstantPixelSize, ConstantFactor = 1 }).ToBytes());
            assets.Add("menu.screen.bytes", new UiScreen(new[] { button }, new UiScaler { Mode = UiScaleMode.ConstantPixelSize, ConstantFactor = 1 }).ToBytes());
            game = new Game(assets, new GameFiles
            {
                Screens = screen == null ? null : new[] { screen },
                Strings = screen == "title.screen.bytes" ? "t.strings.bytes" : null,
                Atlas = "t.atlas.bytes", Font = "t.font.bytes", FontName = fontName,
                Effects = effects ? "t.fx.bytes" : null, Capacity = 32,
            }) { Build = build };
            loop = new HostLoop(game, 128, spriteCapacity: 256, input: source);
            Frames(1);
        }

        private void Frames(int count)
        {
            for (var i = 0; i < count; i++) loop.Frame(1.0 / 60);
        }

        private void StartTiles(string tilemap, string[] layers)
        {
            var assets = Assets();
            const string map = "{ \"format\": \"flint.tilemap\", \"version\": 1, \"tiles\": [ { \"sprite\": \"pixel\", \"solid\": true } ], \"rows\": ";
            assets.Add("a.tilemap.bytes", TileMapJson.Compile(map + "[\"0..\"] }"));
            assets.Add("b.tilemap.bytes", TileMapJson.Compile(map + "[\"..0\"] }"));
            game = new Game(assets, new GameFiles
            {
                Atlas = "t.atlas.bytes", Font = "t.font.bytes", FontName = "t", Tilemap = tilemap, TileLayers = layers, Capacity = 8,
            }) { Build = g => { } };
            loop = new HostLoop(game, 16, spriteCapacity: 64);
            Frames(1);
        }

        [Test]
        public void FurtherTileLayers_JoinTheLevel()
        {
            StartTiles("a.tilemap.bytes", new[] { "b.tilemap.bytes" });
            var level = game.Scene.Level.Collision;
            Assert.IsTrue(level.IsSolid(new int2(0, 0)));
            Assert.IsFalse(level.IsSolid(new int2(1, 0)));
            Assert.IsTrue(level.IsSolid(new int2(2, 0)));
        }

        [Test]
        public void TileLayers_WithoutATilemap_AreRefused() =>
            Assert.Throws<InvalidOperationException>(() => StartTiles(null, new[] { "b.tilemap.bytes" }));

        private void StartStory(string dialogues, string[] tables)
        {
            var assets = Assets();
            assets.Add("t.dialogue.bytes", DialogueJson.Compile(
                "{ \"format\": \"flint.dialogue\", \"version\": 1, \"dialogues\": { \"hi\": { \"start\": \"a\", \"nodes\": { \"a\": { \"text\": \"Hello\" } } } } }"));
            assets.Add("items.table.bytes", TableJson.Compile(
                "{ \"format\": \"flint.table\", \"version\": 1, \"columns\": [ { \"name\": \"id\", \"type\": \"text\" } ], \"rows\": [ [ \"key\" ] ] }"));
            game = new Game(assets, new GameFiles { Atlas = "t.atlas.bytes", Dialogues = dialogues, Tables = tables, Capacity = 8 }) { Build = g => { } };
            loop = new HostLoop(game, 16, spriteCapacity: 64);
            Frames(1);
        }

        [Test]
        public void DialoguesAndTables_AreLoadedWithTheGame()
        {
            StartStory("t.dialogue.bytes", new[] { "items.table.bytes" });
            Assert.IsTrue(game.Dialogues.TryGet("hi", out _));
            Assert.AreEqual("key", game.GetTable("items.table.bytes").Id(0));
            Assert.Throws<ArgumentException>(() => game.GetTable("other.table.bytes"));
        }

        [Test]
        public void AGameWithoutAStory_HasNoDialoguesOrTables()
        {
            StartStory(null, null);
            Assert.IsNull(game.Dialogues);
            Assert.Throws<ArgumentException>(() => game.GetTable("items.table.bytes"));
        }

        [Test]
        public void ATextFieldBeingEdited_IsWhatTheGameEdits()
        {
            var name = new TextBuffer(8);
            var input = new Pointer();
            Start(g =>
            {
                var counter = g.Scene.Add<Counter>(g.Scene.Create(0));
                counter.Gui = c => c.Shown.TextField(1, c.Shown.Place(UiAnchor.Center, new float2(40, 10)), name, out _);
            }, source: input);
            Assert.IsNull(game.EditedText);
            input.Next = new RawInput { Held = RawInput.Bit(InputButton.Pointer), Pointer = 0.5f };
            Frames(1);
            input.Next = new RawInput { Pointer = 0.5f };
            Frames(1);
            Assert.AreSame(name, game.EditedText);
            input.Next.Typed.Add('7');
            Frames(1);
            Assert.AreEqual("7", name.ToString());
            game.Restart();
            Frames(1);
            Assert.IsNull(game.EditedText, "a scene started over edits nothing");
        }

        private sealed class Pointer : IInputSource
        {
            public RawInput Next;
            public void Poll(ref RawInput input) => input = Next;
        }

        [Test]
        public void TheTextsOfTheGame_TranslateItsScreens()
        {
            string loaded = null;
            Start(g => loaded = g.Texts["play"], screen: "title.screen.bytes");
            Assert.AreEqual("1", loaded, "they are there when the scene is built");
            var title = game.GetScreen("title.screen.bytes").Element("Title");
            Assert.AreEqual("1", title.Text);
            game.Texts.Language = "tr";
            game.Restart();
            Frames(2);
            Assert.AreEqual("2", title.Text);
        }

        [Test]
        public void AGameWithoutTexts_HasNone()
        {
            Start(g => { });
            Assert.IsNull(game.Texts);
        }

        [Test]
        public void ABakedScreen_ComesWithTheGame_AndStartsFreshAfterARestart()
        {
            UiScreen menu = null;
            Counter counter = null;
            Start(g =>
            {
                menu = g.GetScreen("menu.screen.bytes");
                counter = g.Scene.Add<Counter>(g.Scene.Create(0));
                counter.Gui = c => menu.Draw(c.Shown);
            }, screen: "menu.screen.bytes");
            Frames(2);
            Assert.AreEqual(new float2(loop.Screen.Size), counter.Shown.ScreenPixels);
            Assert.AreEqual(1f / 60, counter.Shown.DeltaTime, 1e-5f);
            Assert.Greater(loop.Sprites.QuadCount, 0);
            var play = menu.Element("Play");
            play.Active = false;
            game.Restart();
            Frames(2);
            Assert.IsTrue(play.Active, "the screen is as designed again");
            Assert.Throws<ArgumentException>(() => game.GetScreen("other.screen.bytes"));
        }

        [Test]
        public void Loading_StartsBehaviours_WithoutAnEmptyStep()
        {
            Counter counter = null;
            Start(g => counter = g.Scene.Add<Counter>(g.Scene.Create(0)));
            Frames(3);
            Assert.AreEqual(1, counter.Started);
            Assert.Greater(counter.Drawn, 0);
            Assert.Greater(counter.Updated, 0);
            Assert.Greater(counter.MinimumDelta, 0, "no Update sees a step of no length");
        }

        [Test]
        public void WhilePaused_NewBehavioursStillAppear_AndCanBeRemoved()
        {
            Counter menu = null, panel = null;
            var made = Entity.Null;
            var close = false;
            Start(g =>
            {
                menu = g.Scene.Add<Counter>(g.Scene.Create(0));
                menu.Gui = m =>
                {
                    m.Gui = n =>
                    {
                        if (close) n.S.Destroy(made);
                    };
                    m.S.TimeScale = 0;
                    made = m.S.Create(0);
                    panel = m.S.Add<Counter>(made);
                };
            });
            Frames(5);
            var updates = menu.Updated;
            Frames(3);
            Assert.AreEqual(updates, menu.Updated, "paused");
            Assert.AreEqual(1, panel.Started);
            Assert.Greater(panel.Drawn, 0);
            close = true;
            Frames(3);
            Assert.AreEqual(1, game.Scene.Count);
        }

        [Test]
        public void AnExceptionInOnGui_DoesNotBreakTheInterface()
        {
            Counter counter = null;
            var throws = false;
            Start(g =>
            {
                counter = g.Scene.Add<Counter>(g.Scene.Create(0));
                counter.Gui = c =>
                {
                    if (!throws) return;
                    throws = false;
                    throw new ApplicationException("once");
                };
            });
            throws = true;
            Assert.Throws<ApplicationException>(() => Frames(3));
            var drawn = counter.Drawn;
            Frames(3);
            Assert.AreEqual(drawn + 3, counter.Drawn);
        }

        [Test]
        public void Particles_SlowDownWithTheGame()
        {
            Start(g =>
            {
                g.Scene.Burst("a", 0);
                g.Scene.TimeScale = 0.1f;
            }, effects: true);
            Frames(60);
            Assert.AreEqual(4, game.Scene.Particles.Count);
            game.Scene.TimeScale = 1;
            Frames(60);
            Assert.AreEqual(0, game.Scene.Particles.Count);
        }

        [Test]
        public void AGameThatCannotBeBuilt_SaysSoOnce()
        {
            Assert.Throws<ArgumentException>(() => Start(null, fontName: ""));
            Assert.DoesNotThrow(() => Frames(5));
            Assert.IsFalse(game.IsLoaded);
        }
    }
}
