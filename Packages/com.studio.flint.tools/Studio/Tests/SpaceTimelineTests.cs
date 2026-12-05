using System.IO;
using System.Linq;
using Flint.Core;
using Flint.Core3D;
using NUnit.Framework;
using Unity.Mathematics;

namespace Flint.Studio.Tests
{
    // Animating and reusing 3D entities in the editor.
    public sealed class SpaceTimelineTests
    {
        private const string Folder = "Temp/FlintSpaceTimeline";

        private static ComponentSchema Schema => ComponentSchema.CreateStandard().Add3D();

        [TearDown]
        public void TearDown()
        {
            if (Directory.Exists(Folder)) Directory.Delete(Folder, true);
        }

        private static StudioSession Open(string entities =
            @"{ ""name"": ""gem"", ""components"": { ""flint3d.position"": { ""Value"": [1, 2, 3] }, ""flint3d.rotation"": { ""Value"": [90, 0, 0] } } }")
        {
            Directory.CreateDirectory(Folder);
            var path = Folder + "/space.scene.json";
            File.WriteAllText(path, @"{ ""format"": ""flint.scene"", ""version"": 1, ""entities"": [" + entities + "] }");
            return StudioSession.Open(path, Schema, Folder);
        }

        private static void Near(float3 expected, float3 actual) =>
            Assert.Less(math.distance(expected, actual), 1e-4f, $"expected {expected}, got {actual}");

        [Test]
        public void DepthTracks_RestAtNothingAndAtOne_AndAreKeptInTheFile()
        {
            var session = Open();
            var clip = session.AddTimeline(session.Document.Entities[0].Id);

            Assert.AreEqual(0, TimelineDocument.Rest(TimelineProperty.PositionZ));
            Assert.AreEqual(1, TimelineDocument.Rest(TimelineProperty.ScaleZ));
            Assert.AreEqual(1, session.Timeline.ValueAt(clip, TimelineProperty.ScaleZ, 0.5f));
            session.Timeline.SetKey(clip, TimelineProperty.PositionZ, 0, 2);
            session.Timeline.SetKey(clip, TimelineProperty.ScaleZ, 1, 3);

            var read = TimelineDocument.Parse(session.Timeline.ToJson());
            Assert.AreEqual(2, read.Clips[0].Keys(TimelineProperty.PositionZ).Single().Value);
            Assert.AreEqual(3, read.Clips[0].Keys(TimelineProperty.ScaleZ).Single().Value);
        }

        [Test]
        public void ThePose_PlacesTurnsAndSizesItsEntityInSpace_AndNoOther()
        {
            var session = Open(@"{ ""name"": ""gem"", ""components"": { ""flint3d.position"": { ""Value"": [1, 2, 3] }, ""flint3d.rotation"": { ""Value"": [90, 0, 0] } } },
              { ""name"": ""other"", ""components"": { ""flint3d.position"": { ""Value"": [0, 0, 0] } } }");
            var gem = session.Document.Entities[0].Id;
            var clip = session.AddTimeline(gem);
            session.Timeline.SetKey(clip, TimelineProperty.PositionZ, 0, -1);
            session.Timeline.SetKey(clip, TimelineProperty.RotationY, 0, 90);
            session.Timeline.SetKey(clip, TimelineProperty.ScaleZ, 0, 3);
            var pose = session.Timeline.Pose(clip, 0);

            Assert.IsTrue(SceneSpace.TryRead(session.Document, gem, pose, out var posed));
            Assert.IsTrue(SceneSpace.TryRead(session.Document, session.Document.Entities[1].Id, pose, out var other));

            Near(new float3(1, 2, 2), posed.Position);
            Near(new float3(1, 1, 3), posed.Scale);
            var expected = math.mul(quaternion.RotateY(math.PI / 2), quaternion.RotateX(math.PI / 2));
            Assert.Greater(math.abs(math.dot(expected, posed.Rotation)), 0.99999f);
            Near(0, other.Position);
            Near(1, other.Scale);
        }

        [Test]
        public void Recording_WritesKeysForTheAxesThatWereDragged_AsOneStep()
        {
            var session = Open();
            var clip = session.AddTimeline(session.Document.Entities[0].Id);
            var scene = session.Document.ToJson();

            using (var drag = new RecordSession3D(session.Timeline, clip, 0.5f))
            {
                drag.Move(new float3(2, 0, 0), 0);
                drag.Move(new float3(1.1f, 0, 1.9f), 0.5f);
            }

            var edited = session.Timeline.Clips[clip];
            Assert.AreEqual(1, edited.Keys(TimelineProperty.PositionX).Single().Value, 1e-4f);
            Assert.AreEqual(2, edited.Keys(TimelineProperty.PositionZ).Single().Value, 1e-4f);
            Assert.IsEmpty(edited.Keys(TimelineProperty.PositionY));
            Assert.AreEqual(scene, session.Document.ToJson(), "the scene stays");
            session.Timeline.Undo();
            Assert.IsEmpty(session.Timeline.Clips[clip].Keys(TimelineProperty.PositionX));
        }

        [Test]
        public void Recording_TurnsAndSizes_FromTheValuesAtThePlayhead()
        {
            var session = Open();
            var clip = session.AddTimeline(session.Document.Entities[0].Id);
            session.Timeline.SetKey(clip, TimelineProperty.RotationY, 0, 10);
            session.Timeline.SetKey(clip, TimelineProperty.ScaleZ, 0, 2);

            using (var drag = new RecordSession3D(session.Timeline, clip, 0))
            {
                drag.Turn(math.radians(40), math.radians(15));
                drag.Scale(new float3(1, 1, 1.5f));
            }

            var edited = session.Timeline.Clips[clip];
            Assert.AreEqual(55, edited.Keys(TimelineProperty.RotationY).Single().Value, 1e-3f);
            Assert.AreEqual(3, edited.Keys(TimelineProperty.ScaleZ).Single().Value, 1e-4f);
            Assert.IsEmpty(edited.Keys(TimelineProperty.ScaleX));
        }

        [Test]
        public void AnEntityInSpace_PlacedFromItsPrefab_KeepsItsOwnPlaceOnly()
        {
            var session = Open();
            var original = session.Document.Entities[0].Id;
            var path = session.SavePrefab(original, Folder);
            Assert.IsTrue(session.IsSpacePrefab(path));

            session.AddPrefab(path, new float3(5, 0, -2));

            var copy = session.Selection.Single();
            Assert.IsTrue(SceneSpace.TryRead(session.Document, copy, out var placed));
            Near(new float3(5, 0, -2), placed.Position);
            Assert.IsNull(session.Document.Get(copy, "flint.position", "Value"), "nothing flat was added");
            Assert.IsFalse(session.Document.IsOverridden(copy, SceneSpace.PositionKey, "Value"));
            using (var drag = new SpaceTransform(session.Document, new[] { copy })) drag.Turn(1, 0);

            session.Document.Change("Revert", edit => edit.RevertToPrefab(copy));

            Assert.IsTrue(SceneSpace.TryRead(session.Document, copy, out var reverted));
            Near(new float3(5, 0, -2), reverted.Position);
        }

        [Test]
        public void ApplyingToTheSpacePrefab_LeavesThePlaceOfTheFileAlone()
        {
            var session = Open();
            var path = session.SavePrefab(session.Document.Entities[0].Id, Folder);
            session.AddPrefab(path, new float3(5, 0, -2));
            var copy = session.Selection.Single();
            using (var drag = new SpaceTransform(session.Document, new[] { copy })) drag.Scale(2);

            session.ApplyToPrefab(copy);

            var written = SceneDocument.Parse(File.ReadAllText(path), Schema);
            Assert.IsTrue(SceneSpace.TryRead(written, written.Entities[0].Id, out var kept));
            Near(new float3(1, 2, 3), kept.Position);
            Near(2, kept.Scale);
        }

        [Test]
        public void AFlatPrefab_IsNotOneOfSpace()
        {
            var session = Open(@"{ ""name"": ""coin"", ""components"": { ""flint.position"": { ""Value"": [0, 0] } } }");

            Assert.IsFalse(session.IsSpacePrefab(session.SavePrefab(session.Document.Entities[0].Id, Folder)));
        }
    }
}
