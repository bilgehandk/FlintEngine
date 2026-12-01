using System.IO;
using System.Linq;
using Flint.Core;
using NUnit.Framework;
using Unity.Jobs;

namespace Flint.Studio.Tests
{
    public sealed class AnimationDocumentTests
    {
        private const string Text = "{\"format\": \"flint.animations\", \"version\": 1, \"clips\": [\n"
            + "  {\"name\": \"run\", \"loop\": true, \"fps\": 4, \"frames\": [\"a\", {\"sprite\": \"b\", \"duration\": 0.5}, \"c\"]},\n"
            + "  {\"name\": \"die\", \"frames\": [{\"sprite\": \"c\", \"duration\": 0.2}]}\n"
            + "]}\n";

        private static string Sprites(AnimationDocument document, string clip) =>
            string.Join(" ", document.Find(clip).Frames.Select(f => f.Sprite));

        [Test]
        public void Parse_KeepsWhatTheFileSays_AndWritesItBackUnchanged()
        {
            var document = AnimationDocument.Parse(Text);
            Assert.AreEqual(Text, document.ToJson());
            CollectionAssert.AreEqual(new[] { "run", "die" }, document.Clips.Select(c => c.Name).ToArray());
            var run = document.Find("run");
            Assert.IsTrue(run.Loop);
            Assert.AreEqual(4, run.Fps);
            Assert.IsNull(run.Frames[0].Duration);
            Assert.AreEqual(0.5f, run.Frames[1].Duration);
            Assert.AreEqual(0.25f, run.DurationOf(0));
            Assert.AreEqual(0.5f, run.DurationOf(1));
            Assert.AreEqual(1f, run.Length, 1e-6f);
            Assert.IsFalse(document.Find("die").Loop);
            Assert.IsNull(document.Find("nothing"));
            Assert.IsFalse(document.IsDirty);
        }

        [TestCase("Assets/Game/Source/arcade.anim.json")]
        [TestCase("Assets/Game/Source/ember.anim.json")]
        public void TheGamesOwnFiles_SurviveLoadingAndSaving(string path)
        {
            var text = File.ReadAllText(path);
            Assert.AreEqual(text, AnimationDocument.Parse(text).ToJson());
        }

        [Test]
        public void Empty_HasNoClips_AndCompiles()
        {
            var document = AnimationDocument.Empty();
            Assert.IsEmpty(document.Clips);
            Assert.AreEqual("{\"format\": \"flint.animations\", \"version\": 1, \"clips\": []}\n", document.ToJson());
            Assert.DoesNotThrow(() => AnimationJson.Compile(document.ToJson()));
        }

        [Test]
        public void AddClip_NamesItAfterItsFirstSprite_Uniquely()
        {
            var document = AnimationDocument.Empty();
            Assert.AreEqual("hero", document.AddClip(new[] { "hero", "hero1" }));
            Assert.AreEqual("hero-2", document.AddClip(new[] { "hero" }));
            Assert.AreEqual("coin", document.AddClip(new[] { "coin1" }), "frame numbers are not part of the name");
            var clip = document.Find("hero");
            Assert.IsTrue(clip.Loop);
            Assert.AreEqual(AnimationDocument.DefaultFps, clip.Fps);
            Assert.AreEqual("hero hero1", Sprites(document, "hero"));
            Assert.Throws<FlintAssetException>(() => document.AddClip(new string[0]));
        }

        [Test]
        public void Frames_CanBeAddedMovedChangedAndRemoved()
        {
            var document = AnimationDocument.Parse(Text);
            document.InsertFrame("run", 1, "x");
            Assert.AreEqual("a x b c", Sprites(document, "run"));
            document.InsertFrame("run", 4, "y");
            Assert.AreEqual("a x b c y", Sprites(document, "run"));
            document.MoveFrame("run", 0, 3);
            Assert.AreEqual("x b c a y", Sprites(document, "run"));
            document.SetSprite("run", 0, "z");
            document.SetDuration("run", 0, 0.75f);
            Assert.AreEqual(0.75f, document.Find("run").DurationOf(0));
            document.SetDuration("run", 0, null);
            Assert.AreEqual(0.25f, document.Find("run").DurationOf(0));
            document.RemoveFrame("run", 4);
            Assert.AreEqual("z b c a", Sprites(document, "run"));
        }

        [Test]
        public void ClipSettings_CanBeChanged()
        {
            var document = AnimationDocument.Parse(Text);
            document.Rename("run", "walk");
            document.SetLoop("walk", false);
            document.SetFps("walk", 10);
            var walk = document.Find("walk");
            Assert.IsFalse(walk.Loop);
            Assert.AreEqual(0.1f, walk.DurationOf(0), 1e-6f);
            Assert.AreEqual(0.5f, walk.DurationOf(1), "its own duration stays");
            document.RemoveClip("die");
            Assert.AreEqual(1, document.Clips.Count);
        }

        [Test]
        public void Changes_TheCompilerWouldRefuse_LeaveNothingBehind()
        {
            var document = AnimationDocument.Parse(Text);
            Assert.Throws<FlintAssetException>(() => document.Rename("run", "die"));
            Assert.Throws<FlintAssetException>(() => document.Rename("run", ""));
            Assert.Throws<FlintAssetException>(() => document.SetFps("run", 0), "frames without a duration need it");
            Assert.Throws<FlintAssetException>(() => document.SetFps("run", -1));
            Assert.Throws<FlintAssetException>(() => document.SetFps("run", float.NaN));
            Assert.Throws<FlintAssetException>(() => document.SetDuration("die", 0, null), "there is no fps to fall back to");
            Assert.Throws<FlintAssetException>(() => document.SetDuration("run", 0, 0));
            Assert.Throws<FlintAssetException>(() => document.RemoveFrame("die", 0));
            Assert.Throws<FlintAssetException>(() => document.RemoveFrame("run", 9));
            Assert.Throws<FlintAssetException>(() => document.InsertFrame("run", 9, "a"));
            Assert.Throws<FlintAssetException>(() => document.InsertFrame("run", 0, ""));
            Assert.Throws<FlintAssetException>(() => document.MoveFrame("run", 0, 3));
            Assert.Throws<FlintAssetException>(() => document.SetLoop("nothing", true));
            Assert.AreEqual(Text, document.ToJson());
            Assert.IsFalse(document.CanUndo);
        }

        [Test]
        public void Edits_CanBeUndone_AndSaved()
        {
            const string path = "Temp/FlintAnimationDocument.anim.json";
            try
            {
                var document = AnimationDocument.Parse(Text);
                var changes = 0;
                document.Changed += () => changes++;
                document.SetLoop("run", false);
                Assert.IsTrue(document.IsDirty);
                document.Undo();
                Assert.AreEqual(Text, document.ToJson());
                document.Redo();
                Assert.AreEqual(3, changes);
                document.Save(path);
                Assert.IsFalse(document.IsDirty);
                Assert.AreEqual(document.ToJson(), AnimationDocument.Open(path).ToJson());
                var restored = AnimationDocument.Restore(Text, File.ReadAllText(path));
                Assert.IsTrue(restored.IsDirty);
                Assert.AreEqual(Text, restored.ToJson());
            }
            finally
            {
                File.Delete(path);
            }
        }

        // The preview must show the frame the game shows.
        [TestCase(true)]
        [TestCase(false)]
        public void FrameAt_AgreesWithTheEngine(bool loop)
        {
            var document = AnimationDocument.Parse(Text);
            document.SetLoop("run", loop);
            using var library = new SpriteLibrary();
            foreach (var name in new[] { "a", "b", "c" }) library.Add(name, new SpriteInfo { Size = 1 });
            using var clips = new AnimationLibrary();
            clips.Add(AnimationAsset.Load(AnimationJson.Compile(document.ToJson())), library);
            using var world = new World(1);
            var sprites = world.Register<Sprite2D>(1);
            var animations = world.Register<SpriteAnimation2D>(1);
            var entity = world.CreateEntity();
            sprites.Add(entity, default);
            animations.Add(entity, SpriteAnimation2D.Play(clips.Find("run")));
            var run = document.Find("run");
            var time = 0f;
            for (var step = 0; step < 60; step++)
            {
                const float delta = 0.0625f;
                new AnimateSpritesJob
                {
                    Animations = animations.View(), Sprites = sprites.View(), Clips = clips.Table.View(), DeltaTime = delta,
                }.Run();
                time += delta;
                Assert.AreEqual(library.Find(run.Frames[run.FrameAt(time)].Sprite).Value, sprites.Get(entity).Sprite.Value, $"at {time}");
            }
        }

        [Test]
        public void StartOf_IsWhenAFrameBegins()
        {
            var run = AnimationDocument.Parse(Text).Find("run");
            Assert.AreEqual(0, run.StartOf(0));
            Assert.AreEqual(0.25f, run.StartOf(1));
            Assert.AreEqual(0.75f, run.StartOf(2));
            Assert.AreEqual(0, run.FrameAt(float.NaN));
        }

        [Test]
        public void Problems_NameMissingSprites_AndClipNamesTakenByAnotherFile()
        {
            var document = AnimationDocument.Parse(Text);
            Assert.IsEmpty(document.Problems(_ => true, new string[0]));
            var problems = document.Problems(name => name != "c", new[] { "die" });
            Assert.AreEqual(3, problems.Count);
            StringAssert.Contains("run", problems[0]);
            StringAssert.Contains("'c'", problems[0]);
            Assert.IsTrue(problems.Any(p => p.Contains("another file")));
        }
    }
}
