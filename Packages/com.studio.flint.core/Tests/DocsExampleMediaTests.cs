using NUnit.Framework;
using Unity.Jobs;
using Unity.Mathematics;

namespace Flint.Core.Tests
{
    // The documentation site quotes the marked regions, so they are compiled and run with every test pass.
    public sealed class DocsExampleMediaTests
    {
        [Test]
        public void Docs_AnimationExample_ShowsTheSecondFrame()
        {
            using var sprites = new SpriteLibrary();
            sprites.Add("walk1", new SpriteInfo { Size = 1 });
            sprites.Add("walk2", new SpriteInfo { Size = 1 });
            var file = AnimationJson.Compile(
                @"{ ""format"": ""flint.animations"", ""version"": 1, ""clips"": [
                     { ""name"": ""walk"", ""loop"": true, ""fps"": 8, ""frames"": [""walk1"", ""walk2""] } ] }");
            using var world = new World(4);
            var drawn = world.Register<Sprite2D>(4);
            var hero = world.CreateEntity();
            drawn.Add(hero, default);

            // snippet:animation
            // Once, when the content has arrived. Keep the library as long as the sprites.
            using var clips = new AnimationLibrary();
            clips.Add(AnimationAsset.Load(file), sprites);
            var animations = world.Register<SpriteAnimation2D>(4);
            animations.Add(hero, SpriteAnimation2D.Play(clips.Find("walk")));

            // In every FixedStep:
            new AnimateSpritesJob
            {
                Animations = animations.View(), Sprites = drawn.View(), Clips = clips.Table.View(), DeltaTime = 0.15f,
            }.Run();
            // endsnippet

            Assert.AreEqual(sprites.Find("walk2"), drawn.Get(hero).Sprite);
        }

        [Test]
        public void Docs_TimelineExample_TurnsACardOver()
        {
            var file = TimelineJson.Compile(
                @"{ ""format"": ""flint.timeline"", ""version"": 1, ""clips"": [
                     { ""entity"": ""card"", ""name"": ""flip"", ""length"": 0.4, ""loop"": ""once"", ""tracks"": [
                       { ""property"": ""rotation.y"", ""keys"": [ { ""t"": 0, ""v"": 0, ""ease"": ""quadInOut"" }, { ""t"": 0.4, ""v"": 180 } ] } ] } ] }");
            using var world = new World(4);
            var positions = world.Register<Position2D>(4);
            var sprites = world.Register<Sprite2D>(4);
            var card = world.CreateEntity();
            positions.Add(card, default);
            sprites.Add(card, new Sprite2D { Color = uint.MaxValue, Scale = 1 });

            // snippet:timeline
            // Once, when the content has arrived. Keep the library as long as the entities play.
            using var timelines = new TimelineLibrary();
            timelines.Add(TimelineAsset.Load(file));
            var playing = world.Register<Timeline2D>(4);
            var tilts = world.Register<Tilt2D>(4);

            // Turn the card over, from the way it looks now.
            tilts.Add(card, default);
            playing.Add(card, Timeline2D.Play(timelines.Find("card", "flip"), positions.Get(card), sprites.Get(card), tilts.Get(card)));

            // In every FixedStep:
            new PlayTimelinesJob
            {
                Timelines = playing.View(), Positions = positions.View(), Sprites = sprites.View(), Tilts = tilts.View(),
                Clips = timelines.View(), DeltaTime = 0.5f,
            }.Run();
            // endsnippet

            Assert.AreEqual(math.PI, tilts.Get(card).Angles.y, 1e-4f);
            Assert.IsTrue(playing.Get(card).Finished);
        }

        [Test]
        public void Docs_ParticleExample_BurstsAndDraws()
        {
            using var sprites = new SpriteLibrary();
            sprites.Add("pixel", new SpriteInfo { Size = 1 });
            var file = EffectJson.Compile(@"{ ""format"": ""flint.effects"", ""version"": 1, ""effects"": [
                { ""name"": ""pickup"", ""sprite"": ""pixel"", ""burst"": 20 },
                { ""name"": ""smoke"", ""sprite"": ""pixel"", ""rate"": 20 } ] }");
            using var stream = new SpriteStream(256);
            var coin = float2.zero;
            const float deltaTime = 0.25f;

            // snippet:particles
            // Once, when the content has arrived.
            using var particles = new ParticlePool(256);
            particles.Add(EffectAsset.Load(file), sprites);
            var pickup = particles.Find("pickup");
            var smoke = particles.Find("smoke");
            var pending = 0f; // one per continuous emitter

            // When something happens.
            particles.Burst(pickup, coin);

            // In every Render, with the frame time; draw them with the other streamed sprites.
            particles.Flow(smoke, new float2(2, 0), deltaTime, ref pending);
            particles.Update(deltaTime);
            particles.Draw(stream);
            // endsnippet

            Assert.AreEqual(particles.Count, stream.Count);
            Assert.Greater(stream.Count, 20);
        }

        [Test]
        public void Docs_MusicExample_FadesTheThemeIn()
        {
            var sounds = new SoundCatalog(new[] { "theme" }, new[] { 8f });
            var music = new MusicPlayer();
            var paused = false;

            // snippet:music
            // An app that is IMusicApp receives the player and looks the track up once.
            var theme = sounds.Find("theme");

            // Ask every frame for what should be heard: the host fades towards it.
            music.Play(theme, fadeSeconds: 1, volume: paused ? 0.15f : 0.35f);
            // music.Stop(0.3f) fades everything out.
            // endsnippet

            music.Update(1);
            Assert.AreEqual(0.35f, music.Deck(0).Volume, 1e-5f);
        }

        [Test]
        public void Docs_TextExample_DrawsLabelAndNumber()
        {
            using var sprites = new SpriteLibrary();
            sprites.Add("hudsheet", new SpriteInfo { Uv = 1, Size = 1 });
            var file = FontJson.Compile(@"{ ""format"": ""flint.font"", ""version"": 1, ""sheet"": ""hudsheet"",
                ""characters"": [""0123456789"", ""SCORE""] }");
            using var world = new World(1);
            var drawn = world.Register<Sprite2D>(1);
            var positions = world.Register<Position2D>(1);
            using var queue = new SpriteRenderQueue(16);
            var view = new Rect2D(-8, 8);
            long score = 1200;

            // snippet:text
            // Once: the sheet is an ordinary sprite of an atlas.
            using var font = BitmapFont.Create(FontAsset.Load(file), sprites, "hud");
            using var text = new SpriteStream(256);

            // In every Render: clear, write, and pass the stream along with the sprites.
            text.Clear();
            var style = TextStyle.Create(layer: 100, scale: 4);
            var pen = font.Draw(text, "SCORE ", view.Min, style);
            font.DrawNumber(text, score, pen, style);   // no string is created
            queue.Prepare(drawn, positions, sprites.Table, view, text);
            // endsnippet

            Assert.AreEqual(9, queue.QuadCount);
        }

        // snippet:text-ttf
        // The content compiler made menu.font.bytes and put the sheet sprite "menu" into the atlas.
        private static float2 DrawTitle(byte[] fontBytes, SpriteLibrary sprites, SpriteStream text, float2 center)
        {
            // Reads both fixed width and proportional fonts. Keep the font; do not load it every frame.
            using var font = BitmapFont.Load(fontBytes, sprites, "menu");
            var style = TextStyle.Create(layer: 100, align: TextAlign.Center);
            font.Draw(text, "PİŞTİ", center, style);
            return font.Measure("PİŞTİ", style.Scale);
        }
        // endsnippet

        [Test]
        public void Docs_ProportionalTextExample_MeasuresByEachLetter()
        {
            using var sprites = new SpriteLibrary();
            sprites.Add("menu", new SpriteInfo { Uv = 1, Size = 1 });
            using var text = new SpriteStream(16);
            var asset = new GlyphFontAsset("menu", 16, 16, 16, new[]
            {
                new FontGlyph('P', 0, 0, 4, 8, 0, 4, 6), new FontGlyph('İ', 4, 0, 2, 10, 0, 4, 3),
                new FontGlyph('Ş', 6, 0, 4, 10, 0, 2, 5), new FontGlyph('T', 10, 0, 4, 8, 0, 4, 5),
            });
            var size = DrawTitle(asset.ToBytes(), sprites, text, 0);
            Assert.AreEqual(5, text.Count);
            Assert.AreEqual((6 + 3 + 5 + 5 + 3) / 16f, size.x, 1e-5f);
        }
    }
}
