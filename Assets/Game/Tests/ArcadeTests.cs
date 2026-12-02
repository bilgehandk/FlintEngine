using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Flint.Core;
using Flint.Host;
using Flint.TestSupport;
using Flint.Tools;
using Game.Arcade;
using Game.Editor;
using NUnit.Framework;
using Unity.Jobs;
using Unity.Mathematics;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

namespace Game.Tests
{
    public sealed class ArcadeTests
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

        private sealed class Speakers : IAudioOutput
        {
            public readonly List<int> Played = new List<int>(4096);
            public void Play(int voice, SoundId sound, float volume, float pitch) => Played.Add(sound.Value);
        }

        private const string Content = "Assets/StreamingAssets/Flint/";

        private static readonly string[] ContentFiles =
        {
            ArcadeApp.AtlasFile, ArcadeApp.SceneFile, ArcadeApp.AnimationFile, ArcadeApp.FontFile, ArcadeApp.TilemapFile,
            ArcadeApp.TallTilemapFile, ArcadeApp.EffectFile,
        };

        private static readonly SoundCatalog Sounds = new SoundCatalog(new[] { "burst", "pickup" }, new[] { 0.25f, 0.12f });

        // Where the buttons are on a 1600 x 900 screen, from the bottom left corner.
        private static readonly float2 MiddleButton = new float2(0.5f, 0.5f);
        private static readonly float2 LowerButton = new float2(0.5f, 0.37f);
        private static readonly float2 PauseButton = new float2(0.96f, 0.96f);

        // Outside the arena, where nothing is touched.
        private static readonly float2 FarAway = new float2(50, 50);

        private MemorySaveStore store;
        private ArcadeApp app;
        private ScriptedInput input;
        private Speakers speakers;
        private HostLoop loop;

        private static MemoryAssetProvider CommittedContent()
        {
            var provider = new MemoryAssetProvider();
            foreach (var file in ContentFiles) provider.Add(file, File.ReadAllBytes(Content + file));
            return provider;
        }

        [SetUp]
        public void SetUp()
        {
            store = new MemorySaveStore();
            Open();
        }

        [TearDown]
        public void TearDown() => Close();

        private void Open()
        {
            app = new ArcadeApp(CommittedContent(), store);
            input = new ScriptedInput();
            speakers = new Speakers();
            loop = new HostLoop(app, 256, spriteCapacity: 1024, input: input, sounds: Sounds, audio: speakers)
                { Screen = ScreenInfo.FromPixels(1600, 900) };
            Run(2);
        }

        private void Close()
        {
            loop.Dispose();
            app.Dispose();
        }

        private void Run(int frames)
        {
            for (var i = 0; i < frames; i++) loop.Frame(1.0 / 60);
        }

        private void Press(InputButton button)
        {
            input.Next.Pressed = input.Next.Released = RawInput.Bit(button);
            Run(1);
        }

        private void Click(float2 screen)
        {
            input.Next.Pointer = screen;
            input.Next.Held = input.Next.Pressed = RawInput.Bit(InputButton.Pointer);
            Run(1);
            input.Next.Held = 0;
            input.Next.Released = RawInput.Bit(InputButton.Pointer);
            Run(1);
        }

        private void Hold(InputButton button, int frames)
        {
            input.Next.Held = RawInput.Bit(button);
            Run(frames);
            input.Next.Held = 0;
            Run(1);
        }

        private void Play()
        {
            Press(InputButton.Start);
            Run(1);
            Assert.AreEqual(ArcadePhase.Playing, app.Phase);
        }

        private ref Position2D PositionOf(Entity entity) => ref loop.World.Store<Position2D>().Get(entity);

        private float2 Player => PositionOf(app.Player).Value;

        private Entity[] Slimes()
        {
            var velocities = loop.World.Store<Velocity2D>();
            return Enumerable.Range(0, velocities.Count).Select(velocities.EntityAt).ToArray();
        }

        // Slimes out of the way, so a test is about one thing.
        private void CalmSlimes()
        {
            foreach (var slime in Slimes())
            {
                loop.World.Store<Velocity2D>().Get(slime).Value = 0;
                PositionOf(slime).Value = FarAway;
                loop.World.Store<PreviousPosition2D>().Get(slime).Value = FarAway;
            }
        }

        private void TouchCoin()
        {
            PositionOf(app.Player).Value = PositionOf(app.Coin).Value;
            Run(1);
        }

        private void TouchSlime()
        {
            PositionOf(app.Player).Value = PositionOf(Slimes()[0]).Value;
            Run(1);
        }

        private void LoseAllLives()
        {
            for (var i = 0; i < ArcadeRules.StartLives; i++)
            {
                TouchSlime();
                PositionOf(app.Player).Value = 0;
                Run((int)(ArcadeRules.InvulnerableSeconds * 60) + 5);
            }
        }

        [Test]
        public void Arcade_OpensWithTheMenuAndAWorldThatStandsStill()
        {
            Assert.AreEqual(ArcadePhase.Menu, app.Phase);
            Assert.AreEqual(4, loop.World.EntityCount);
            Assert.AreEqual(2, app.SlimeCount);
            var before = loop.World.ComputeHash();
            input.Next.Held = RawInput.Bit(InputButton.Left);
            Run(30);
            Assert.AreEqual(before, loop.World.ComputeHash());
            Assert.Greater(loop.Sprites.QuadCount, 240, "tiles and menu");
        }

        [Test]
        public void Arcade_StartKeyOrPlayButton_StartsTheGame()
        {
            Play();
            var slime = PositionOf(Slimes()[0]).Value;
            Run(10);
            Assert.AreNotEqual(slime, PositionOf(Slimes()[0]).Value);
            Close();
            Open();
            Click(MiddleButton);
            Run(1);
            Assert.AreEqual(ArcadePhase.Playing, app.Phase);
            Assert.IsFalse(app.Rules.Dashing, "the click that started the game is not a tap");
        }

        [Test]
        public void Arcade_StartingWithTheKeyboard_DoesNotDash()
        {
            Press(InputButton.Down);
            input.Next.Pressed = input.Next.Released = RawInput.Bit(InputButton.Primary);
            // A frame too short for a step: the press is still waiting when the game starts.
            loop.Frame(1.0 / 600);
            Run(3);
            Assert.AreEqual(ArcadePhase.Playing, app.Phase);
            Assert.IsFalse(app.Rules.Dashing);
        }

        [Test]
        public void Arcade_MovementKeys_MoveTheHeroAndWallsStopIt()
        {
            Play();
            CalmSlimes();
            Hold(InputButton.Right, 10);
            Assert.Greater(Player.x, 0.5f);
            Hold(InputButton.Left, 240);
            Assert.AreEqual(-9 + 0.35f, Player.x, 0.05f);
        }

        [Test]
        public void Arcade_Hero_LooksTheWayItWalks()
        {
            Play();
            CalmSlimes();
            var sprites = loop.World.Store<Sprite2D>();
            Hold(InputButton.Left, 3);
            Assert.Less(sprites.Get(app.Player).Scale.x, 0);
            Hold(InputButton.Up, 3);
            Assert.Less(sprites.Get(app.Player).Scale.x, 0, "walking up keeps the side");
            Press(InputButton.Primary);
            Run(30);
            Assert.AreEqual(-1, sprites.Get(app.Player).Scale.x, 1e-5f, "the dash pop ends at the normal size");
            Hold(InputButton.Right, 3);
            Assert.Greater(sprites.Get(app.Player).Scale.x, 0);
        }

        [Test]
        public void Arcade_DraggingAFinger_SteersFromWhereItStarted()
        {
            Play();
            CalmSlimes();
            input.Next.Pointer = new float2(0.2f, 0.3f);
            input.Next.Held = input.Next.Pressed = RawInput.Bit(InputButton.Pointer);
            Run(5);
            Assert.AreEqual(0, math.length(Player), 1e-4f, "a finger that has not moved does not steer");
            input.Next.Pointer = new float2(0.2f, 0.5f);
            Run(10);
            Assert.Greater(Player.y, 0.5f);
            Assert.AreEqual(0, Player.x, 1e-3f);
            input.Next.Held = 0;
            input.Next.Released = RawInput.Bit(InputButton.Pointer);
            Run(1);
            var stopped = Player;
            Run(5);
            Assert.AreEqual(stopped, Player);
            Assert.IsFalse(app.Rules.Dashing);
        }

        [Test]
        public void Arcade_TapOrPrimary_DashesTheLastWayWalked()
        {
            Play();
            CalmSlimes();
            Hold(InputButton.Up, 2);
            var before = Player.y;
            Press(InputButton.Primary);
            Assert.IsTrue(app.Rules.Dashing);
            Run(12);
            Assert.Greater(Player.y - before, 2f);
            Run(90);
            Click(new float2(0.2f, 0.3f));
            Assert.IsTrue(app.Rules.Dashing, "a tap dashes");
        }

        [Test]
        public void Arcade_Coin_ScoresSoundsAndMovesElsewhere()
        {
            Play();
            CalmSlimes();
            var coin = app.Coin;
            var place = PositionOf(coin).Value;
            TouchCoin();
            Assert.AreEqual(ArcadeRules.CoinPoints, app.Rules.Score);
            Assert.AreEqual(coin, app.Coin);
            Assert.Greater(math.distance(PositionOf(coin).Value, place), 3);
            CollectionAssert.AreEqual(new[] { Sounds.Find("pickup").Value }, speakers.Played);
        }

        [Test]
        public void Arcade_CoinsNeverLandInAWall()
        {
            Play();
            CalmSlimes();
            for (var i = 0; i < 60; i++)
            {
                TouchCoin();
                var position = PositionOf(app.Coin).Value;
                Assert.IsFalse(app.IsWall(position), $"coin {i} at {position}");
                Assert.IsTrue(math.all(math.abs(position) < new float2(10, 6)));
                CalmSlimes();
            }
        }

        [Test]
        public void Arcade_EveryFifthCoin_BringsAnotherSlime()
        {
            Play();
            for (var i = 0; i < ArcadeRules.CoinsPerSlime; i++)
            {
                CalmSlimes();
                TouchCoin();
            }

            Assert.AreEqual(3, app.SlimeCount);
            var newcomer = Slimes()[2];
            Assert.Greater(math.distance(PositionOf(newcomer).Value, Player), 4);
            Assert.IsFalse(app.IsWall(PositionOf(newcomer).Value));
        }

        [Test]
        public void Arcade_SlimeCount_StopsAtTheMost()
        {
            Play();
            for (var i = 0; i < ArcadeRules.CoinsPerSlime * (ArcadeRules.MaxSlimes + 3); i++)
            {
                CalmSlimes();
                TouchCoin();
            }

            Assert.AreEqual(ArcadeRules.MaxSlimes, app.SlimeCount);
            Assert.AreEqual(0, loop.World.GrowthCount);
        }

        [Test]
        public void Arcade_TouchingASlime_CostsALifeAndBlinks()
        {
            Play();
            TouchSlime();
            Assert.AreEqual(ArcadeRules.StartLives - 1, app.Rules.Lives);
            CollectionAssert.AreEqual(new[] { Sounds.Find("burst").Value }, speakers.Played);
            var colors = new HashSet<uint>();
            for (var i = 0; i < 30; i++)
            {
                Run(1);
                colors.Add(loop.World.Store<Sprite2D>().Get(app.Player).Color);
            }

            Assert.AreEqual(2, colors.Count);
            CalmSlimes();
            PositionOf(app.Player).Value = 0;
            Run(120);
            Assert.AreEqual(uint.MaxValue, loop.World.Store<Sprite2D>().Get(app.Player).Color);
        }

        [Test]
        public void Arcade_SlimesBounceOffWallsAndStayInside()
        {
            Play();
            for (var i = 0; i < 1200; i++)
            {
                PositionOf(app.Player).Value = FarAway;
                Run(1);
                foreach (var slime in Slimes())
                {
                    var position = PositionOf(slime).Value;
                    Assert.IsFalse(app.IsWall(position), $"step {i}: {position}");
                    Assert.Greater(math.length(loop.World.Store<Velocity2D>().Get(slime).Value), 1);
                }

            }
        }

        [Test]
        public void Arcade_LastLife_EndsTheGameAndKeepsTheBestScore()
        {
            Play();
            CalmSlimes();
            TouchCoin();
            CalmSlimes();
            LoseAllLives();
            Assert.AreEqual(ArcadePhase.Over, app.Phase);
            Assert.AreEqual(ArcadeRules.CoinPoints, app.Best);
            Assert.AreEqual(ArcadeRules.CoinPoints, store.Read(ArcadeApp.BestKey));
            var frozen = loop.World.ComputeHash();
            Run(30);
            var hash = loop.World.ComputeHash();
            Run(30);
            Assert.AreEqual(hash, loop.World.ComputeHash(), $"the world stands still, first {frozen}");
            Close();
            Open();
            Assert.AreEqual(ArcadeRules.CoinPoints, app.Best, "loaded again");
        }

        [Test]
        public void Arcade_AWorseGame_KeepsTheOldBest()
        {
            Close();
            store.Write(ArcadeApp.BestKey, 500);
            Open();
            Play();
            LoseAllLives();
            Assert.AreEqual(500, app.Best);
            Assert.AreEqual(500, store.Read(ArcadeApp.BestKey));
        }

        [Test]
        public void Arcade_Again_StartsAFreshGame()
        {
            Play();
            for (var i = 0; i < ArcadeRules.CoinsPerSlime; i++)
            {
                CalmSlimes();
                TouchCoin();
            }

            CalmSlimes();
            LoseAllLives();
            Click(MiddleButton);
            Run(1);
            Assert.AreEqual(ArcadePhase.Playing, app.Phase);
            Assert.AreEqual(0, app.Rules.Score);
            Assert.AreEqual(ArcadeRules.StartLives, app.Rules.Lives);
            Assert.AreEqual(2, app.SlimeCount);
            Assert.AreEqual(4, loop.World.EntityCount);
        }

        [Test]
        public void Arcade_GameOver_MenuButtonGoesBack()
        {
            Play();
            LoseAllLives();
            Click(LowerButton);
            Run(1);
            Assert.AreEqual(ArcadePhase.Menu, app.Phase);
            Assert.AreEqual(4, loop.World.EntityCount);
        }

        [Test]
        public void Arcade_DashingIntoTheEnd_DoesNotRestartAtOnce()
        {
            // Started with the keyboard, so a button has the focus on every later screen.
            Press(InputButton.Down);
            Press(InputButton.Primary);
            Run(2);
            Assert.AreEqual(ArcadePhase.Playing, app.Phase);
            for (var i = 1; i < ArcadeRules.StartLives; i++)
            {
                TouchSlime();
                PositionOf(app.Player).Value = 0;
                CalmSlimes();
                Run((int)(ArcadeRules.InvulnerableSeconds * 60) + 5);
            }

            Assert.AreEqual(1, app.Rules.Lives);
            // Dash and wait: the next press cannot dash yet, so the slime gets its touch.
            Press(InputButton.Primary);
            Run(20);
            PositionOf(Slimes()[0]).Value = Player;
            input.Next.Pressed = input.Next.Released = RawInput.Bit(InputButton.Primary);
            Run(3);
            Assert.AreEqual(ArcadePhase.Over, app.Phase, "the key that was meant to dash does not press AGAIN");
            Press(InputButton.Primary);
            Run(2);
            Assert.AreEqual(ArcadePhase.Playing, app.Phase, "a new press does");
        }

        [Test]
        public void Arcade_StartKey_PausesAndResumes()
        {
            Play();
            Press(InputButton.Start);
            Assert.AreEqual(ArcadePhase.Paused, app.Phase);
            Assert.AreEqual(0, loop.TimeScale);
            var hash = loop.World.ComputeHash();
            Run(30);
            Assert.AreEqual(hash, loop.World.ComputeHash());
            Press(InputButton.Back);
            Assert.AreEqual(ArcadePhase.Playing, app.Phase);
            Assert.AreEqual(1, loop.TimeScale);
        }

        [Test]
        public void Arcade_PauseButton_PausesWithoutDashing()
        {
            Play();
            Click(PauseButton);
            Assert.AreEqual(ArcadePhase.Paused, app.Phase);
            Assert.IsFalse(app.Rules.Dashing);
            Click(MiddleButton);
            Run(2);
            Assert.AreEqual(ArcadePhase.Playing, app.Phase);
            Assert.IsFalse(app.Rules.Dashing);
        }

        [Test]
        public void Arcade_PauseMenu_GoesBackToTheMenu()
        {
            Play();
            Press(InputButton.Start);
            Click(LowerButton);
            Run(1);
            Assert.AreEqual(ArcadePhase.Menu, app.Phase);
            Assert.AreEqual(1, loop.TimeScale);
        }

        // Up and Primary move and dash in the game; they must not walk to the pause button and press it.
        [Test]
        public void Arcade_GameKeys_NeverPressTheInterface()
        {
            Play();
            CalmSlimes();
            Press(InputButton.Up);
            Press(InputButton.Primary);
            Run(2);
            Assert.AreEqual(ArcadePhase.Playing, app.Phase);
        }

        [Test]
        public void Arcade_SoundSwitch_SilencesAndIsRemembered()
        {
            Assert.IsTrue(app.SoundOn);
            Click(LowerButton);
            Assert.IsFalse(app.SoundOn);
            Play();
            CalmSlimes();
            TouchCoin();
            CollectionAssert.IsEmpty(speakers.Played);
            Close();
            Open();
            Assert.IsFalse(app.SoundOn);
        }

        // A tall screen plays in the arena with its axes swapped.
        [TestCase(1600, 900, 10, 6)]
        [TestCase(1170, 2532, 6, 10)]
        [TestCase(1024, 768, 10, 6)]
        public void Arcade_Camera_ShowsTheWholeArena(int width, int height, int halfWidth, int halfHeight)
        {
            loop.Screen = ScreenInfo.FromPixels(width, height);
            Play();
            var view = loop.Camera.View(loop.Screen.Aspect);
            var half = new float2(halfWidth, halfHeight);
            Assert.IsTrue(math.all(view.Min <= -half), $"{view.Min}");
            Assert.IsTrue(math.all(view.Max >= half), $"{view.Max}");
        }

        // The corners of a drawn quad, counted from the last one: the interface is drawn last.
        private unsafe Rect2D QuadFromEnd(int back)
        {
            var first = loop.Sprites.Vertices + (loop.Sprites.QuadCount - 1 - back) * 4;
            var rect = new Rect2D(first[0].Position.xy, first[0].Position.xy);
            for (var i = 1; i < 4; i++)
                rect = new Rect2D(math.min(rect.Min, first[i].Position.xy), math.max(rect.Max, first[i].Position.xy));
            return rect;
        }

        // Regression: the space after "BEST" was lost and the number stuck to the word.
        [Test]
        public void Arcade_Menu_LeavesAGapBeforeTheBestScore()
        {
            // From the end: SOUND (5), the switch (2), PLAY (4) and its button, the number, then BEST.
            var number = QuadFromEnd(12);
            var last = QuadFromEnd(13);
            var before = QuadFromEnd(14);
            var width = last.Max.x - last.Min.x;
            Assert.Less(last.Min.x - before.Max.x, 0.5f * width, "letters of a word");
            Assert.Greater(number.Min.x - last.Max.x, 0.7f * width);
        }

        // Regression: the second line of the texts covered the top wall on a wide screen.
        [TestCase(1600, 900)]
        [TestCase(1024, 768)]
        public void Arcade_Hud_StaysAboveTheArena(int width, int height)
        {
            loop.Screen = ScreenInfo.FromPixels(width, height);
            Play();
            // SCORE and its number, LIVES and its number, the button and its two bars.
            for (var back = 0; back < 15; back++)
            {
                var quad = QuadFromEnd(back);
                Assert.IsTrue(quad.Min.y >= 6 || quad.Min.x >= 10 || quad.Max.x <= -10, $"quad {back}: {quad.Min} {quad.Max}");
            }
        }

        [Test]
        public void Arcade_WholeFrame_IsOneDrawCall()
        {
            Play();
            Run(5);
            Assert.AreEqual(1, loop.Sprites.BatchCount);
        }

        [Test]
        public void Arcade_AHit_ShakesTheCamera_ThenItSettles()
        {
            Play();
            CalmSlimes();
            Run(2);
            var rest = loop.Camera.Center;
            TouchSlime();
            CalmSlimes();
            // Away from where the slimes are put, so that there is one hit only.
            PositionOf(app.Player).Value = 0;
            var moved = 0f;
            for (var i = 0; i < 10; i++)
            {
                Run(1);
                moved = math.max(moved, math.distance(loop.Camera.Center, rest));
            }

            Assert.Greater(moved, 0.05f);
            Run(90);
            Assert.AreEqual(0, math.distance(loop.Camera.Center, rest), 1e-4f);
        }

        [Test]
        public void Arcade_Playing_AllocatesNothing()
        {
            Play();
            Run(30);
            var frame = 0;
            Action step = () =>
            {
                frame++;
                input.Next.Held = RawInput.Bit(frame % 120 < 60 ? InputButton.Left : InputButton.Right);
                if (frame % 50 == 0) input.Next.Pressed = RawInput.Bit(InputButton.Primary);
                if (frame % 20 == 0) PositionOf(app.Player).Value = PositionOf(app.Coin).Value;
                loop.Frame(1.0 / 60);
            };
            AllocAssert.Zero(step, 200);
            Assert.AreEqual(0, loop.World.GrowthCount);
            Assert.AreEqual(0, loop.Sprites.GrowthCount);
        }

        [Test]
        public void Arcade_WhileLoading_ShowsNothing()
        {
            var content = CommittedContent();
            content.Hold = true;
            using var loading = new ArcadeApp(content, store);
            using var waiting = new HostLoop(loading, 256, input: input);
            for (var i = 0; i < 5; i++) waiting.Frame(1.0 / 60);
            Assert.AreEqual(ArcadePhase.Loading, loading.Phase);
            Assert.AreEqual(0, waiting.Sprites.QuadCount);
        }

        [Test]
        public void Arcade_MissingContent_FailsWithTheFileName()
        {
            using var broken = new ArcadeApp(new MemoryAssetProvider(), store);
            using var failing = new HostLoop(broken, 256);
            var error = Assert.Throws<InvalidOperationException>(() => failing.Frame(1.0 / 60));
            StringAssert.Contains(ArcadeApp.SceneFile, error.Message);
        }

        [Test]
        public void Arcade_RequiresItsDependencies()
        {
            Assert.Throws<ArgumentNullException>(() => new ArcadeApp(null, store));
            Assert.Throws<ArgumentNullException>(() => new ArcadeApp(new MemoryAssetProvider(), null));
        }

        [Test]
        public void Arcade_CommittedContent_MatchesItsSources()
        {
            var root = Path.Combine("Temp", "FlintArcade");
            try
            {
                ContentCompiler.CompileFolder("Assets/Game/Source", root, root);
                foreach (var file in ContentFiles)
                    CollectionAssert.AreEqual(File.ReadAllBytes(Path.Combine(root, file)), File.ReadAllBytes(Content + file),
                        $"{file} is stale: run Flint/Compile Game Content");
                CollectionAssert.AreEqual(Pixels(Path.Combine(root, "arcade.png")), Pixels(ArcadeSetup.TexturePath),
                    "the atlas texture is stale");
            }
            finally
            {
                Directory.Delete(root, true);
            }
        }

        private static Color32[] Pixels(string path)
        {
            var texture = new Texture2D(2, 2);
            texture.LoadImage(File.ReadAllBytes(path));
            var pixels = texture.GetPixels32();
            UnityEngine.Object.DestroyImmediate(texture);
            return pixels;
        }

        [Test]
        public void Arcade_Scene_IsWhatABuildStarts()
        {
            Assert.AreEqual(ArcadeSetup.ScenePath, EditorBuildSettings.scenes.First(s => s.enabled).path);
            var scene = EditorSceneManager.OpenScene(ArcadeSetup.ScenePath);
            var host = scene.GetRootGameObjects().Select(r => r.GetComponent<FlintHost>()).Single(h => h != null);
            Assert.IsInstanceOf<ArcadeAsset>(host.AppAsset);
            using (var created = (IDisposable)host.AppAsset.CreateApp())
                Assert.IsInstanceOf<ArcadeApp>(created);
            Assert.IsNotNull(host.ViewCamera);
            Assert.AreEqual(ArcadeSetup.MaterialPath, AssetDatabase.GetAssetPath(host.SpriteMaterial));
            Assert.AreEqual(ArcadeSetup.TexturePath, AssetDatabase.GetAssetPath(host.SpriteMaterial.mainTexture));
            CollectionAssert.AreEquivalent(new[] { "burst", "pickup", "theme" }, host.Sounds.Select(clip => clip.name));
            EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
        }
    }
}
