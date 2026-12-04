using Flint.Core;
using NUnit.Framework;
using Unity.Mathematics;

namespace Flint.Studio.Tests
{
    // Curves between keys and events on the way, as the editor changes them.
    public sealed class TimelineCurveTests
    {
        private TimelineDocument document;

        [SetUp]
        public void SetUp()
        {
            document = TimelineDocument.Empty();
            document.Add("hero");
            document.SetKey(0, TimelineProperty.RotationZ, 0, 0);
            document.SetKey(0, TimelineProperty.RotationZ, 1, 90);
        }

        private TimelineKey First => document.Clips[0].Keys(TimelineProperty.RotationZ)[0];

        [Test]
        public void ChoosingTheCurveEase_StartsWithASoftOne_AndItSurvivesEditing()
        {
            document.SetEase(0, TimelineProperty.RotationZ, 0, Ease.Curve);

            Assert.AreEqual(new float4(0.42f, 0, 0.58f, 1), First.Curve);
            document.SetCurve(0, TimelineProperty.RotationZ, 0, new float4(1.5f, -0.25f, -1, 2));
            Assert.AreEqual(new float4(1, -0.25f, 0, 2), First.Curve, "handle times stay inside the segment");
            document.SetKey(0, TimelineProperty.RotationZ, 0, 10);
            document.MoveKey(0, TimelineProperty.RotationZ, 0, 0.2f);
            Assert.AreEqual(Ease.Curve, First.Ease);
            Assert.AreEqual(new float4(1, -0.25f, 0, 2), First.Curve);

            var again = TimelineDocument.Parse(document.ToJson());

            Assert.AreEqual(document.ToJson(), again.ToJson());
            StringAssert.Contains(@"""ease"": ""curve"", ""curve"": [1, -0.25, 0, 2]", again.ToJson());
            Assert.AreEqual(new float4(1, -0.25f, 0, 2), again.Clips[0].Keys(TimelineProperty.RotationZ)[0].Curve);
        }

        [Test]
        public void SettingACurve_AlsoChoosesTheEase_AsOneStep()
        {
            document.SetCurve(0, TimelineProperty.RotationZ, 0, new float4(0, 0, 1, 1));

            Assert.AreEqual(Ease.Curve, First.Ease);
            document.Undo();
            Assert.AreEqual(Ease.Linear, First.Ease);
        }

        [Test]
        public void Trace_FollowsTheTrackAcrossTheClip()
        {
            var values = new float[5];

            document.Trace(0, TimelineProperty.RotationZ, values);

            CollectionAssert.AreEqual(new[] { 0f, 22.5f, 45f, 67.5f, 90f }, values);
        }

        [Test]
        public void Events_AreKeptInOrder_AndSaved()
        {
            Assert.AreEqual(0, document.AddEvent(0, 0.75f, "late"));
            Assert.AreEqual(0, document.AddEvent(0, 0.25f, "early"));

            Assert.AreEqual(1, document.MoveEvent(0, 0, 2));

            Assert.AreEqual("early", document.Clips[0].Events[1].Name);
            Assert.AreEqual(1, document.Clips[0].Events[1].Time, "kept inside the clip");
            document.RenameEvent(0, 0, "step");
            var again = TimelineDocument.Parse(document.ToJson());
            Assert.AreEqual(document.ToJson(), again.ToJson());
            Assert.AreEqual("step", again.Clips[0].Events[0].Name);
            again.RemoveEvent(0, 0);
            again.RemoveEvent(0, 0);
            StringAssert.DoesNotContain("events", again.ToJson());
        }

        [Test]
        public void AnEventWithoutAName_OrPastAShorterClip_IsRefused()
        {
            document.RemoveKey(0, TimelineProperty.RotationZ, 1);
            document.AddEvent(0, 0.75f, "late");
            var before = document.ToJson();

            Assert.Throws<FlintAssetException>(() => document.RenameEvent(0, 0, ""));
            Assert.Throws<FlintAssetException>(() => document.SetLength(0, 0.5f));

            Assert.AreEqual(before, document.ToJson());
        }

        [Test]
        public void ChangingTheClip_KeepsItsEvents()
        {
            document.AddEvent(0, 0.5f, "hit");

            document.Rename(0, "swing");
            document.SetKey(0, TimelineProperty.Alpha, 0, 1);
            document.RenameEntity("hero", "villain");

            Assert.AreEqual("hit", document.Clips[0].Events[0].Name);
        }
    }
}
