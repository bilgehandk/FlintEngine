using System;
using Flint.Core;
using Flint.TestSupport;
using NUnit.Framework;
using Unity.Jobs;
using Unity.Mathematics;

namespace Flint.Core3D.Tests
{
    // Keyframe clips on entities in space: the same files and the same player, posed into 3D transforms.
    public sealed class Timeline3DTests
    {
        private const string Json = @"{ ""format"": ""flint.timeline"", ""version"": 1, ""clips"": [
  { ""entity"": ""gem"", ""name"": ""fly"", ""length"": 2, ""tracks"": [
    { ""property"": ""position.x"", ""keys"": [ { ""t"": 0, ""v"": 0 }, { ""t"": 2, ""v"": 2 } ] },
    { ""property"": ""position.z"", ""keys"": [ { ""t"": 0, ""v"": 0 }, { ""t"": 2, ""v"": -4 } ] },
    { ""property"": ""rotation.y"", ""keys"": [ { ""t"": 0, ""v"": 0 }, { ""t"": 2, ""v"": 180 } ] },
    { ""property"": ""scale.z"", ""keys"": [ { ""t"": 0, ""v"": 1 }, { ""t"": 2, ""v"": 3 } ] } ] },
  { ""entity"": ""gem"", ""name"": ""rest"", ""length"": 1, ""loop"": ""loop"", ""tracks"": [
    { ""property"": ""position.y"", ""keys"": [ { ""t"": 0, ""v"": 1 } ] } ] } ] }";

        private TimelineLibrary library;
        private World world;
        private ComponentStore<Timeline2D> timelines;
        private ComponentStore<TimelineBase3D> bases;
        private ComponentStore<Position3D> positions;
        private ComponentStore<Rotation3D> rotations;
        private ComponentStore<Scale3D> scales;
        private Entity gem;

        [SetUp]
        public void SetUp()
        {
            library = new TimelineLibrary();
            library.Add(TimelineAsset.Load(TimelineJson.Compile(Json)));
            world = new World(8);
            timelines = world.Register<Timeline2D>(8);
            bases = world.Register<TimelineBase3D>(8);
            positions = world.Register<Position3D>(8);
            rotations = world.Register<Rotation3D>(8);
            scales = world.Register<Scale3D>(8);
            gem = world.CreateEntity();
            var start = new TimelineBase3D { Position = new float3(10, 20, 30), Rotation = quaternion.RotateX(0.5f), Scale = new float3(2, 3, 4) };
            bases.Add(gem, start);
            positions.Add(gem, new Position3D { Value = start.Position });
            rotations.Add(gem, new Rotation3D { Value = start.Rotation });
            scales.Add(gem, new Scale3D { Value = start.Scale });
            timelines.Add(gem, Timeline2D.Play(library.Find("gem", "fly"), default, default, default));
        }

        [TearDown]
        public void TearDown()
        {
            world.Dispose();
            library.Dispose();
        }

        private void Step(float deltaTime)
        {
            new PlayTimelinesJob { Timelines = timelines.View(), Clips = library.View(), DeltaTime = deltaTime }.Run();
            Pose().Run();
        }

        private PoseTimelines3DJob Pose() => new PoseTimelines3DJob
        {
            Bases = bases.View(), Timelines = timelines.View(), Positions = positions.View(), Rotations = rotations.View(),
            Scales = scales.View(), Clips = library.View(),
        };

        private static void Near(float3 expected, float3 actual) =>
            Assert.Less(math.distance(expected, actual), 1e-4f, $"expected {expected}, got {actual}");

        private static void Near(quaternion expected, quaternion actual) =>
            Assert.Greater(math.abs(math.dot(expected, actual)), 0.99999f, $"expected {expected}, got {actual}");

        [Test]
        public void DepthTracks_HaveNames_AndKeepTheirNumbersInTheCompiledFile()
        {
            var asset = TimelineAsset.Load(TimelineJson.Compile(Json));

            Assert.AreEqual(TimelineProperty.PositionZ, asset.Clips[0].Tracks[1].Property);
            Assert.AreEqual(TimelineProperty.ScaleZ, asset.Clips[0].Tracks[3].Property);
            Assert.AreEqual("position.z", TimelineJson.NameOf(TimelineProperty.PositionZ));
            Assert.AreEqual("scale.z", TimelineJson.NameOf(TimelineProperty.ScaleZ));
            Assert.IsFalse(TimelineJson.IsAngle(TimelineProperty.PositionZ));
            Assert.IsFalse(TimelineJson.IsAngle(TimelineProperty.ScaleZ));
        }

        [Test]
        public void Tracks_AreAddedToTheBase_TurnedFurtherAndMultiplied()
        {
            Step(1);

            Near(new float3(11, 20, 28), positions.Get(gem).Value);
            Near(math.mul(quaternion.RotateY(math.PI / 2), quaternion.RotateX(0.5f)), rotations.Get(gem).Value);
            Near(new float3(2, 3, 8), scales.Get(gem).Value);
        }

        [Test]
        public void WhatHasNoTrack_StaysWithTheGame()
        {
            positions.Get(gem).Value.y = -7;
            scales.Get(gem).Value.x = 9;

            Step(1);

            Assert.AreEqual(-7, positions.Get(gem).Value.y);
            Assert.AreEqual(9, scales.Get(gem).Value.x);
        }

        [Test]
        public void ACrossFade_BlendsBothClips_AndLeavesTheOldOnesPropertiesAtTheBase()
        {
            Step(1);
            timelines.Get(gem).CrossFade(library.Find("gem", "rest"), 1);

            Step(0.5f);
            // Half of the old clip a half second further on, half of the new one.
            Near(new float3(10.75f, 20.5f, 28.5f), positions.Get(gem).Value);

            Step(0.5f);
            Assert.IsFalse(timelines.Get(gem).Fading);
            Near(new float3(10, 21, 30), positions.Get(gem).Value);
            Near(quaternion.RotateX(0.5f), rotations.Get(gem).Value);
            Near(new float3(2, 3, 4), scales.Get(gem).Value);
        }

        [Test]
        public void ThePose_IsWhatTheLastStepWrote_AndNothingBeforeIt()
        {
            Assert.IsFalse(library.View().TryPose(timelines.Get(gem), out _));

            Step(1);

            Assert.IsTrue(library.View().TryPose(timelines.Get(gem), out var pose));
            Assert.IsTrue(pose.Has(TimelineProperty.PositionZ));
            Assert.IsFalse(pose.Has(TimelineProperty.PositionY));
            Assert.AreEqual(-2, pose[TimelineProperty.PositionZ], 1e-5f);
            Assert.IsFalse(library.View().TryPose(default, out _));
        }

        [Test]
        public void EntitiesWithoutATimeline_OrWithoutAComponent_AreLeftAlone()
        {
            var bare = world.CreateEntity();
            bases.Add(bare, default);
            positions.Add(bare, new Position3D { Value = 5 });
            rotations.Remove(gem);
            scales.Remove(gem);

            Step(1);

            Near(5, positions.Get(bare).Value);
            Near(new float3(11, 20, 28), positions.Get(gem).Value);
        }

        [Test]
        public void Posing_DoesNotAllocate()
        {
            Step(0.01f);
            Action frame = () => Step(0.01f);
            AllocAssert.Zero(frame);
        }
    }
}
