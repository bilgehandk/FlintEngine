using System;
using Flint.Core;
using Flint.TestSupport;
using NUnit.Framework;
using Unity.Mathematics;

namespace Flint.Host.EditorTests
{
    public sealed class ScenePlayAppTests
    {
        private struct Marker
        {
            public int Value;
        }

        private sealed class Input : IInputSource
        {
            public RawInput Next;
            public void Poll(ref RawInput input) => input = Next;
        }

        private static ComponentSchema Schema() => ComponentSchema.CreateStandard().Add<Marker>("game.marker");

        private static MemoryAssetProvider Content(string entities)
        {
            var atlas = new SpriteAtlas(4, 4, new[] { new NamedSprite("a", new SpriteInfo { Uv = new float4(0, 0, 1, 1), Size = 1, Pivot = 0.5f }) });
            var scene = "{ \"format\": \"flint.scene\", \"version\": 1, \"entities\": [" + entities + "] }";
            return new MemoryAssetProvider().Add("one.atlas.bytes", atlas.ToBytes()).Add("level.scene.bytes", SceneJson.Compile(scene, Schema()));
        }

        private const string Player = "{ \"name\": \"player\", \"components\": { \"flint.position\": {}, \"flint.sprite\": { \"Sprite\": \"a\" } } }";
        private const string Drifter = "{ \"name\": \"drifter\", \"components\": { \"flint.position\": { \"Value\": [3, 0] }, \"flint.velocity\": { \"Value\": [0, 6] }, \"flint.sprite\": { \"Sprite\": \"a\" }, \"game.marker\": { \"Value\": 7 } } }";

        private static (HostLoop loop, ScenePlayApp app, Input input) Start(string entities)
        {
            var app = new ScenePlayApp(Content(entities), Schema(), "level.scene.bytes", new[] { "one.atlas.bytes" });
            var input = new Input { Next = new RawInput { Pointer = 0.5f } };
            var loop = new HostLoop(app, 256, spriteCapacity: 256, input: input);
            loop.Frame(1.0 / 60);
            return (loop, app, input);
        }

        private static float2 PositionOf(HostLoop loop, ScenePlayApp app, string name) =>
            loop.World.Store<Position2D>().Get(app.Entity(name)).Value;

        [Test]
        public void Play_LoadsTheScene_WithTheGamesComponents_AndDrawsIt()
        {
            var (loop, app, _) = Start(Player + ", " + Drifter);
            using (loop)
            using (app)
            {
                Assert.IsTrue(app.Ready);
                Assert.AreEqual(2, loop.World.EntityCount);
                Assert.AreEqual(2, loop.Sprites.QuadCount);
                Assert.AreEqual(7, loop.World.Store<Marker>().Get(app.Entity("drifter")).Value);
                Assert.AreEqual(Entity.Null, app.Entity("nobody"));
                IEntityNames names = app;
                Assert.AreEqual("drifter", names.NameOf(app.Entity("drifter")));
                Assert.IsNull(names.NameOf(Entity.Null));
                Assert.IsNull(names.NameOf(loop.World.CreateEntity()), "made after the scene");
            }
        }

        [Test]
        public void Play_MovesVelocities_SteersThePlayer_AndFollowsIt()
        {
            var (loop, app, input) = Start(Player + ", " + Drifter);
            using (loop)
            using (app)
            {
                input.Next.Held = RawInput.Bit(InputButton.Right);
                for (var i = 0; i < 60; i++) loop.Frame(1.0 / 60);
                Assert.AreEqual(ScenePlayApp.PlayerSpeed, PositionOf(loop, app, "player").x, 0.2f);
                Assert.AreEqual(6, PositionOf(loop, app, "drifter").y, 0.2f);
                Assert.AreEqual(PositionOf(loop, app, "player").x, loop.Camera.Center.x, 0.3f);
            }
        }

        [Test]
        public void Play_StopsThePlayerAtStandingColliders_AndLetsItSlideAlong()
        {
            const string Hero = "{ \"name\": \"player\", \"components\": { \"flint.position\": {}, \"flint.collider\": { \"HalfSize\": 0.5 } } }";
            const string Wall = "{ \"components\": { \"flint.position\": { \"Value\": [3, 0] }, \"flint.collider\": { \"HalfSize\": [0.5, 20] } } }";
            // A moving body and one on a layer the player ignores do not block.
            const string Mover = "{ \"components\": { \"flint.position\": { \"Value\": [1, 0] }, \"flint.velocity\": {}, \"flint.collider\": { \"HalfSize\": 0.5 } } }";
            const string Ghost = "{ \"components\": { \"flint.position\": { \"Value\": [-2, 0] }, \"flint.collider\": { \"HalfSize\": 0.5, \"Mask\": 0 } } }";
            var (loop, app, input) = Start(Hero + ", " + Wall + ", " + Mover + ", " + Ghost);
            using (loop)
            using (app)
            {
                input.Next.Held = RawInput.Bit(InputButton.Right);
                for (var i = 0; i < 60; i++) loop.Frame(1.0 / 60);
                Assert.AreEqual(2, PositionOf(loop, app, "player").x, 1e-3f);

                input.Next.Held = RawInput.Bit(InputButton.Right) | RawInput.Bit(InputButton.Up);
                for (var i = 0; i < 30; i++) loop.Frame(1.0 / 60);
                Assert.AreEqual(2, PositionOf(loop, app, "player").x, 1e-3f);
                Assert.Greater(PositionOf(loop, app, "player").y, 2);

                input.Next.Held = RawInput.Bit(InputButton.Left);
                for (var i = 0; i < 60; i++) loop.Frame(1.0 / 60);
                Assert.Less(PositionOf(loop, app, "player").x, -3);
            }
        }

        [Test]
        public void Play_WithoutAPlayer_FramesTheWholeScene()
        {
            var (loop, app, _) = Start(Drifter.Replace("[3, 0]", "[40, 10]") + ", " + Drifter.Replace("drifter", "other").Replace("[3, 0]", "[-40, -10]"));
            using (loop)
            using (app)
            {
                var view = loop.Camera.View(16f / 9);
                Assert.Less(view.Min.x, -40);
                Assert.Greater(view.Max.x, 40);
            }
        }

        [Test]
        public void Play_AFrameDoesNotAllocate()
        {
            var (loop, app, _) = Start(Player + ", " + Drifter);
            using (loop)
            using (app)
            {
                loop.Frame(1.0 / 60);
                Action frame = () => loop.Frame(1.0 / 60);
                AllocAssert.Zero(frame);
            }
        }

        [Test]
        public void Play_MissingContent_NamesTheFile()
        {
            using var app = new ScenePlayApp(new MemoryAssetProvider(), Schema(), "gone.scene.bytes", new string[0]);
            using var loop = new HostLoop(app, 16);
            StringAssert.Contains("gone.scene.bytes", Assert.Throws<InvalidOperationException>(() => loop.Frame(1.0 / 60)).Message);
        }

        // Tiles of one unit: a wall column at x 3..4 from y -3 to 3.
        private const string Tiles = "{ \"format\": \"flint.tilemap\", \"version\": 1, \"origin\": [3, -3], \"tiles\": [ { \"sprite\": \"a\", \"solid\": true } ], \"rows\": [ \"0\", \"0\", \"0\", \"0\", \"0\", \"0\" ] }";

        private static (HostLoop loop, ScenePlayApp app, Input input) StartWithTiles(string entities)
        {
            var content = Content(entities).Add("level.tilemap.bytes", TileMapJson.Compile(Tiles));
            var app = new ScenePlayApp(content, Schema(), "level.scene.bytes", new[] { "one.atlas.bytes" }, tilemapFile: "level.tilemap.bytes");
            var input = new Input { Next = new RawInput { Pointer = 0.5f } };
            var loop = new HostLoop(app, 256, spriteCapacity: 256, input: input);
            loop.Frame(1.0 / 60);
            return (loop, app, input);
        }

        [TestCase("\"flint.tile-body\": { \"HalfSize\": 0.5 }", 2.5f)]
        [TestCase("\"flint.collider\": { \"HalfSize\": 0.25 }", 2.75f)]
        [TestCase("\"flint.velocity\": {}", 2.55f)]
        public void Play_DrawsTheTilemap_AndItsSolidTilesStopThePlayer(string body, float stopsAt)
        {
            var (loop, app, input) = StartWithTiles(
                "{ \"name\": \"player\", \"components\": { \"flint.position\": {}, \"flint.sprite\": { \"Sprite\": \"a\" }, " + body + " } }");
            using (loop)
            using (app)
            {
                Assert.AreEqual(7, loop.Sprites.QuadCount, "six tiles and the player");
                input.Next.Held = RawInput.Bit(InputButton.Right);
                for (var i = 0; i < 60; i++) loop.Frame(1.0 / 60);
                Assert.AreEqual(stopsAt, PositionOf(loop, app, "player").x, 1e-3f);
                loop.Frame(1.0 / 60);
                Action frame = () => loop.Frame(1.0 / 60);
                AllocAssert.Zero(frame);
            }
        }

        [Test]
        public void Play_WithoutAPlayer_FramesTheTilemapToo()
        {
            var (loop, app, _) = StartWithTiles("{ \"components\": { \"flint.position\": { \"Value\": [-40, 0] } } }");
            using (loop)
            using (app)
                Assert.AreEqual(-18, loop.Camera.Center.x, 0.01f, "between the entity at -40 and the right edge of the tiles at 4");
        }

        // The drifter turns and tips while a second clip of it and one of a missing entity stay unplayed.
        private const string Timeline = "{ \"format\": \"flint.timeline\", \"version\": 1, \"clips\": ["
            + "{ \"entity\": \"player\", \"name\": \"enter\", \"length\": 1, \"tracks\": ["
            + "{ \"property\": \"position.y\", \"keys\": [ { \"t\": 0, \"v\": 2 }, { \"t\": 1, \"v\": 4 } ] },"
            + "{ \"property\": \"rotation.z\", \"keys\": [ { \"t\": 0, \"v\": 0 }, { \"t\": 1, \"v\": 90 } ] },"
            + "{ \"property\": \"rotation.x\", \"keys\": [ { \"t\": 0, \"v\": 60 } ] } ] },"
            + "{ \"entity\": \"player\", \"name\": \"other\", \"length\": 1, \"tracks\": [ { \"property\": \"position.y\", \"keys\": [ { \"t\": 0, \"v\": 99 } ] } ] },"
            + "{ \"entity\": \"nobody\", \"name\": \"lost\", \"length\": 1, \"tracks\": [] } ] }";

        [Test]
        public void Play_PlaysTheFirstTimelineOfEveryEntity()
        {
            var content = Content(Player + ", " + Drifter).Add("level.timeline.bytes", TimelineJson.Compile(Timeline));
            using var app = new ScenePlayApp(content, Schema(), "level.scene.bytes", new[] { "one.atlas.bytes" }, timelineFile: "level.timeline.bytes");
            using var loop = new HostLoop(app, 256, spriteCapacity: 256);

            loop.Frame(1.0 / 60);

            var player = app.Entity("player");
            Assert.IsTrue(app.Ready);
            Assert.AreEqual(2, PositionOf(loop, app, "player").y, "posed at its start from the first frame");
            Assert.AreEqual(2, loop.World.Store<PreviousPosition2D>().Get(player).Value.y, "and not slid there");
            Assert.AreEqual(math.PI / 3, loop.World.Store<Tilt2D>().Get(player).Angles.x, 1e-5f);
            Assert.IsFalse(loop.World.Store<Tilt2D>().Has(app.Entity("drifter")));

            for (var i = 0; i < 90; i++) loop.Frame(1.0 / 60);

            Assert.AreEqual(4, PositionOf(loop, app, "player").y, 1e-4f);
            Assert.AreEqual(math.PI / 2, loop.World.Store<Sprite2D>().Get(player).Rotation, 1e-4f);
            Action frame = () => loop.Frame(1.0 / 60);
            AllocAssert.Zero(frame);
        }

        private const string Hat = "{ \"name\": \"hat\", \"components\": { \"flint.position\": {}, \"flint.sprite\": { \"Sprite\": \"a\" }, "
            + "\"flint.child\": { \"Parent\": \"player\", \"Position\": [0, 1] } } }";

        [Test]
        public void Play_ChildrenFollowTheirParent_FromTheFirstFrame()
        {
            var (loop, app, input) = Start(Player + ", " + Hat);
            using (loop)
            using (app)
            {
                var hat = app.Entity("hat");
                Assert.AreEqual(1, PositionOf(loop, app, "hat").y);
                Assert.AreEqual(1, loop.World.Store<PreviousPosition2D>().Get(hat).Value.y, "and not slid there");
                input.Next.Held = RawInput.Bit(InputButton.Right);
                for (var i = 0; i < 60; i++) loop.Frame(1.0 / 60);
                Assert.Greater(PositionOf(loop, app, "hat").x, 7);
                Assert.AreEqual(PositionOf(loop, app, "player").x, PositionOf(loop, app, "hat").x, 1e-4f);
                Action frame = () => loop.Frame(1.0 / 60);
                AllocAssert.Zero(frame);
            }
        }

        [Test]
        public void Play_AChildsTimelineMovesItWithinItsParent()
        {
            const string clip = "{ \"format\": \"flint.timeline\", \"version\": 1, \"clips\": ["
                + "{ \"entity\": \"hat\", \"name\": \"lift\", \"length\": 1, \"tracks\": ["
                + "{ \"property\": \"position.y\", \"keys\": [ { \"t\": 0, \"v\": 0 }, { \"t\": 1, \"v\": 2 } ] } ] } ] }";
            var content = Content(Player.Replace("\"flint.position\": {}", "\"flint.position\": { \"Value\": [5, 0] }") + ", " + Hat)
                .Add("level.timeline.bytes", TimelineJson.Compile(clip));
            using var app = new ScenePlayApp(content, Schema(), "level.scene.bytes", new[] { "one.atlas.bytes" }, timelineFile: "level.timeline.bytes");
            using var loop = new HostLoop(app, 256, spriteCapacity: 256);
            for (var i = 0; i < 90; i++) loop.Frame(1.0 / 60);
            Assert.AreEqual(5, PositionOf(loop, app, "hat").x, 1e-4f);
            Assert.AreEqual(3, PositionOf(loop, app, "hat").y, 1e-4f);
        }

        [Test]
        public void Play_HandsTheProjectsInputMapToTheLoop()
        {
            var map = InputJson.Compile("{ \"format\": \"flint.input\", \"version\": 1, \"actions\": [ { \"name\": \"jump\", \"keys\": [ \"F\" ] } ] }");
            var content = Content(Player).Add("input.bytes", map);
            using var app = new ScenePlayApp(content, Schema(), "level.scene.bytes", new[] { "one.atlas.bytes" }, inputFile: "input.bytes");
            using var loop = new HostLoop(app, 256, spriteCapacity: 256);

            loop.Frame(1.0 / 60);

            Assert.IsTrue(app.Ready);
            Assert.AreEqual("jump", app.InputMap[0].Name);

            using var missing = new ScenePlayApp(Content(Player), Schema(), "level.scene.bytes", new[] { "one.atlas.bytes" }, inputFile: "input.bytes");
            using var other = new HostLoop(missing, 256, spriteCapacity: 256);
            Assert.Throws<InvalidOperationException>(() => other.Frame(1.0 / 60));
        }

        [Test]
        public void Constructor_RejectsMissingArguments()
        {
            var content = new MemoryAssetProvider();
            Assert.Throws<ArgumentNullException>(() => new ScenePlayApp(null, Schema(), "s", new string[0]));
            Assert.Throws<ArgumentNullException>(() => new ScenePlayApp(content, null, "s", new string[0]));
            Assert.Throws<ArgumentNullException>(() => new ScenePlayApp(content, Schema(), null, new string[0]));
            Assert.Throws<ArgumentNullException>(() => new ScenePlayApp(content, Schema(), "s", null));
        }
    }
}
