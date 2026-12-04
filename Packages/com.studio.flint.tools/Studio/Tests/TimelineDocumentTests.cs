using System.IO;
using System.Linq;
using Flint.Core;
using NUnit.Framework;
using Unity.Mathematics;

namespace Flint.Studio.Tests
{
    public sealed class TimelineDocumentTests
    {
        private const string Scene = "{\"format\": \"flint.scene\", \"version\": 1, \"entities\": ["
            + "{\"name\": \"hero\", \"components\": {\"flint.position\": {\"Value\": [1, 2]}, \"flint.sprite\": {\"Sprite\": \"stone\", \"Scale\": [2, 3]}}},"
            + "{\"components\": {\"flint.position\": {\"Value\": [5, 5]}}}]}";

        private static StudioSession Session() => new StudioSession(SceneDocument.Parse(Scene, ComponentSchema.CreateStandard()));

        [Test]
        public void ANewClip_IsNamed_Loops_AndCompiles()
        {
            var document = TimelineDocument.Empty();

            Assert.AreEqual(0, document.Add("hero"));
            Assert.AreEqual(1, document.Add("hero"));
            Assert.AreEqual(2, document.Add("door"));

            CollectionAssert.AreEqual(new[] { "clip", "clip 2", "clip" }, document.Clips.Select(c => c.Name));
            Assert.AreEqual(TimelineLoop.Loop, document.Clips[0].Loop);
            Assert.AreEqual(1, document.Clips[0].Length);
            Assert.AreEqual(3, TimelineAsset.Load(TimelineJson.Compile(document.ToJson())).Clips.Count);
            document.Remove(1);
            Assert.AreEqual(2, document.Clips.Count);
            document.Undo();
            Assert.AreEqual(3, document.Clips.Count);
        }

        [Test]
        public void Keys_AreKeptInOrder_ReplacedAtTheSameTime_AndRemovedWithTheirTrack()
        {
            var document = TimelineDocument.Empty();
            document.Add("hero");

            document.SetKey(0, TimelineProperty.RotationZ, 1, 90);
            document.SetKey(0, TimelineProperty.RotationZ, 0, 0);
            document.SetEase(0, TimelineProperty.RotationZ, 0, Ease.QuadIn);
            document.SetKey(0, TimelineProperty.RotationZ, 0.0001f, 10);

            var keys = document.Clips[0].Keys(TimelineProperty.RotationZ);
            CollectionAssert.AreEqual(new[] { 0f, 1f }, keys.Select(k => k.Time));
            CollectionAssert.AreEqual(new[] { 10f, 90f }, keys.Select(k => k.Value));
            Assert.AreEqual(Ease.QuadIn, keys[0].Ease, "a new value keeps the easing");
            Assert.AreEqual(30, document.ValueAt(0, TimelineProperty.RotationZ, 0.5f), 1e-3f);
            Assert.AreEqual(1, document.ValueAt(0, TimelineProperty.ScaleX, 0.5f), "a property without keys rests");
            Assert.AreEqual(0, document.ValueAt(0, TimelineProperty.PositionX, 0.5f));

            document.RemoveKey(0, TimelineProperty.RotationZ, 0);
            document.RemoveKey(0, TimelineProperty.RotationZ, 0);

            Assert.AreEqual(0, document.Clips[0].Keys(TimelineProperty.RotationZ).Count);
            StringAssert.DoesNotContain("rotation.z", document.ToJson());
        }

        [Test]
        public void MovingAKey_StaysInsideTheClip_AndSwallowsTheKeyItLandsOn()
        {
            var document = TimelineDocument.Empty();
            document.Add("hero");
            document.SetKey(0, TimelineProperty.Alpha, 0, 1);
            document.SetKey(0, TimelineProperty.Alpha, 0.5f, 0.5f);

            using (document.Gesture("Move key"))
            {
                Assert.AreEqual(1, document.MoveKey(0, TimelineProperty.Alpha, 1, 7));
                Assert.AreEqual(1, document.Clips[0].Keys(TimelineProperty.Alpha)[1].Time);
                Assert.AreEqual(0, document.MoveKey(0, TimelineProperty.Alpha, 1, 0));
            }

            Assert.AreEqual(0.5f, document.Clips[0].Keys(TimelineProperty.Alpha).Single().Value);
            document.Undo();
            Assert.AreEqual(2, document.Clips[0].Keys(TimelineProperty.Alpha).Count, "one drag, one step");
        }

        [Test]
        public void WhatWouldNotCompile_IsRefused_AndChangesNothing()
        {
            var document = TimelineDocument.Empty();
            document.Add("hero");
            document.Add("hero");
            document.SetKey(0, TimelineProperty.PositionX, 1, 3);
            var before = document.ToJson();

            Assert.Throws<FlintAssetException>(() => document.SetLength(0, 0.5f));
            Assert.Throws<FlintAssetException>(() => document.SetLength(0, 0));
            Assert.Throws<FlintAssetException>(() => document.Rename(0, "clip 2"));
            Assert.Throws<FlintAssetException>(() => document.Rename(0, ""));
            Assert.Throws<FlintAssetException>(() => document.SetKey(0, TimelineProperty.PositionX, 2, 1));
            Assert.Throws<FlintAssetException>(() => document.SetKey(0, TimelineProperty.PositionX, 0, float.NaN));

            Assert.AreEqual(before, document.ToJson());
            document.SetLength(0, 2);
            document.Rename(0, "walk");
            document.SetLoop(0, TimelineLoop.PingPong);
            Assert.AreEqual("walk", document.Clips[0].Name);
            Assert.AreEqual(2, document.Clips[0].Length);
            Assert.AreEqual(TimelineLoop.PingPong, document.Clips[0].Loop);
        }

        [Test]
        public void PlayingFirst_PutsAClipBeforeTheOthersOfItsEntity()
        {
            var document = TimelineDocument.Empty();
            document.Add("door");
            document.Add("hero");
            document.Add("hero");

            Assert.AreEqual(1, document.PlayFirst(2));

            CollectionAssert.AreEqual(new[] { "clip", "clip 2", "clip" }, document.Clips.Select(c => c.Name));
            CollectionAssert.AreEqual(new[] { 1, 2 }, document.ClipsOf("hero"));
        }

        [Test]
        public void TheFile_RoundTrips()
        {
            var document = TimelineDocument.Empty();
            document.Add("a \"quoted\" name");
            document.SetKey(0, TimelineProperty.ScaleY, 0.25f, 1.5f);
            document.SetEase(0, TimelineProperty.ScaleY, 0, Ease.BackOut);
            var path = Path.GetTempFileName();
            try
            {
                document.Save(path);
                Assert.IsFalse(document.IsDirty);

                var back = TimelineDocument.Parse(File.ReadAllText(path));

                Assert.AreEqual(document.ToJson(), back.ToJson());
                var restored = TimelineDocument.Restore(TimelineDocument.Empty().ToJson(), document.ToJson());
                Assert.IsTrue(restored.IsDirty);
            }
            finally
            {
                File.Delete(path);
            }
        }

        [Test]
        public void TheSession_UndoesSceneAndTimelineInTheOrderTheyWereMade()
        {
            var session = Session();

            session.Timeline.Add("hero");
            session.AddEntity(0, 0);
            session.Timeline.SetKey(0, TimelineProperty.PositionX, 0, 1);
            Assert.IsTrue(session.IsDirty);

            session.Undo();
            Assert.AreEqual(0, session.Timeline.Clips[0].Keys(TimelineProperty.PositionX).Count);
            Assert.AreEqual(3, session.Document.Entities.Count);
            session.Undo();
            Assert.AreEqual(2, session.Document.Entities.Count);
            session.Undo();
            Assert.AreEqual(0, session.Timeline.Clips.Count);
            session.Redo();
            Assert.AreEqual(1, session.Timeline.Clips.Count);
        }

        [Test]
        public void RenamingAnEntity_TakesItsClipsAlong_InOneStep()
        {
            var session = Session();
            var hero = session.Document.Entities[0].Id;
            session.Timeline.Add("hero");

            session.Rename(hero, "knight");

            Assert.AreEqual("knight", session.Timeline.Clips[0].Entity);
            Assert.Throws<FlintAssetException>(() => session.Rename(hero, ""));
            session.Undo();
            Assert.AreEqual("hero", session.Document.Find(hero).Name);
            Assert.AreEqual("hero", session.Timeline.Clips[0].Entity);
            session.Redo();
            Assert.AreEqual("knight", session.Timeline.Clips[0].Entity);
        }

        [Test]
        public void ANewClipForAnUnnamedEntity_NamesItFirst()
        {
            var session = Session();
            var other = session.Document.Entities[1].Id;

            var clip = session.AddTimeline(other);

            Assert.AreEqual("entity", session.Document.Find(other).Name);
            Assert.AreEqual("entity", session.Timeline.Clips[clip].Entity);
            session.Undo();
            Assert.AreEqual(0, session.Timeline.Clips.Count);
            Assert.AreEqual("", session.Document.Find(other).Name);
            Assert.IsFalse(session.CanUndo);
        }

        [Test]
        public void TheSession_SavesTheTimelineBesideTheScene()
        {
            var folder = Path.Combine(Path.GetTempPath(), "flint-session-" + Path.GetRandomFileName());
            Directory.CreateDirectory(folder);
            try
            {
                var path = folder + "/a.scene.json";
                File.WriteAllText(path, Scene);
                var session = StudioSession.Open(path, ComponentSchema.CreateStandard());
                session.Save();
                Assert.IsFalse(File.Exists(folder + "/a.timeline.json"), "no file for no clips");

                session.Timeline.Add("hero");
                session.Save();

                Assert.IsFalse(session.IsDirty);
                Assert.AreEqual(1, StudioSession.Open(path, ComponentSchema.CreateStandard()).Timeline.Clips.Count);
            }
            finally
            {
                Directory.Delete(folder, true);
            }
        }

        [Test]
        public void Recording_TurnsADragIntoKeysAtThePlayhead_AsOneStep()
        {
            var document = TimelineDocument.Empty();
            document.Add("hero");
            document.SetKey(0, TimelineProperty.PositionX, 0, 1);
            var origin = new float2(200, 200);

            using (var move = new RecordSession(document, 0, 0.5f, GizmoMode.Move, GizmoHandle.X))
            {
                move.Update(origin, new float2(250, 200), new float2(300, 200), new float2(2, 0), 0);
                move.Update(origin, new float2(250, 200), new float2(300, 200), new float2(3.2f, 0), 0.5f);
            }

            CollectionAssert.AreEqual(new[] { 1f, 4f }, document.Clips[0].Keys(TimelineProperty.PositionX).Select(k => k.Value));
            Assert.AreEqual(0, document.Clips[0].Keys(TimelineProperty.PositionY).Count, "the other axis got no key");
            document.Undo();
            Assert.AreEqual(1, document.Clips[0].Keys(TimelineProperty.PositionX).Count);

            using (var turn = new RecordSession(document, 0, 0, GizmoMode.Rotate, GizmoHandle.Ring))
                turn.Update(origin, new float2(260, 200), new float2(200, 140), default, 0);
            Assert.AreEqual(90, document.ValueAt(0, TimelineProperty.RotationZ, 0), 1e-2f);

            using (var grow = new RecordSession(document, 0, 1, GizmoMode.Scale, GizmoHandle.Both))
                grow.Update(origin, new float2(235, 200), new float2(270, 200), default, 0);
            Assert.AreEqual(2, document.ValueAt(0, TimelineProperty.ScaleX, 1), 1e-3f);
            Assert.AreEqual(2, document.ValueAt(0, TimelineProperty.ScaleY, 1), 1e-3f);
        }

        [Test]
        public void APose_ShowsTheEntityAsTheClipHasItAtThatTime()
        {
            var session = Session();
            var hero = session.Document.Entities[0].Id;
            session.Timeline.Add("hero");
            session.Timeline.SetKey(0, TimelineProperty.PositionX, 0, 0);
            session.Timeline.SetKey(0, TimelineProperty.PositionX, 1, 4);
            session.Timeline.SetKey(0, TimelineProperty.RotationZ, 0, 90);
            session.Timeline.SetKey(0, TimelineProperty.RotationY, 0, 60);
            session.Timeline.SetKey(0, TimelineProperty.ScaleY, 0, 2);
            session.Timeline.SetKey(0, TimelineProperty.Alpha, 0, 0.5f);

            var pose = session.Timeline.Pose(0, 0.5f);

            Assert.IsTrue(ScenePicker.TryReadSprite(session.Document, hero, out _, out var sprite, out var position, pose));
            Assert.AreEqual(new float2(3, 2), position);
            Assert.AreEqual(math.PI / 2, sprite.Rotation, 1e-5f);
            Assert.AreEqual(1, sprite.Scale.x, 1e-5f);
            Assert.AreEqual(6, sprite.Scale.y, 1e-5f);
            Assert.AreEqual(128u, sprite.Color >> 24);
            Assert.IsTrue(ScenePicker.TryReadSprite(session.Document, hero, out _, out sprite, out position));
            Assert.AreEqual(new float2(1, 2), position, "the scene itself is untouched");
            Assert.IsTrue(ScenePicker.TryBounds(session.Document, _ => null, hero, 0.5f, out var bounds, pose));
            Assert.AreEqual(2.5f, bounds.Min.x, 1e-5f);
        }
    }
}
