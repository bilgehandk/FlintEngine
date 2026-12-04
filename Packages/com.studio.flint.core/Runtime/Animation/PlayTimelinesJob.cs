using Unity.Burst;
using Unity.Jobs;
using Unity.Mathematics;
using Unity.Profiling;

namespace Flint.Core
{
    /// <summary>
    /// Advances every <see cref="Timeline2D"/> by delta time and poses its entity. Run it in the fixed step. Timelines
    /// of unknown clips are left alone; a time or speed that is not finite restarts the clip. A delta time of zero poses
    /// without advancing.
    /// </summary>
    [BurstCompile(CompileSynchronously = true)]
    public unsafe struct PlayTimelinesJob : IJob
    {
        private static readonly ProfilerMarker Marker = new ProfilerMarker("Flint.PlayTimelines");

        /// <summary>Timelines to advance.</summary>
        public ComponentView<Timeline2D> Timelines;
        /// <summary>Positions to move.</summary>
        public ComponentView<Position2D> Positions;
        /// <summary>Sprites to turn, scale and fade.</summary>
        public ComponentView<Sprite2D> Sprites;
        /// <summary>Tilts for the x and y rotation tracks; entities without one do not tilt.</summary>
        public ComponentView<Tilt2D> Tilts;
        /// <summary>
        /// Children, whose position, turn and size tracks change their local values; default when there are none.
        /// </summary>
        public ComponentView<Child2D> Children;
        /// <summary>The clips.</summary>
        public TimelineView Clips;
        /// <summary>Where events go; default when the game does not listen.</summary>
        public TimelineEventView Events;
        /// <summary>Step length in seconds.</summary>
        public float DeltaTime;

        private const int Properties = (int)TimelineProperty.Alpha + 1;

        /// <inheritdoc />
        public void Execute()
        {
            Marker.Begin();
            Events.Clear();
            // The pose of the clip being played, then that of the one it fades from.
            var pose = stackalloc float[2 * Properties];
            for (var i = 0; i < Timelines.Count; i++)
            {
                ref var timeline = ref Timelines.Data[i];
                var id = timeline.Clip.Value - 1;
                if ((uint)id >= (uint)Clips.Count) continue;
                var clip = Clips.Clips[id];

                var entity = Timelines.Entities[i];
                var step = DeltaTime * timeline.Speed;
                if (clip.EventCount > 0 && step != 0) Report(clip, entity, timeline, step);
                if (step != 0) timeline.started = 1;
                var time = TimelineMath.Advance(clip.Length, clip.Loop, timeline.Time + step);
                var ended = clip.Loop == TimelineLoop.Once
                            && (timeline.Speed > 0 && time >= clip.Length || timeline.Speed < 0 && time <= 0);
                timeline.finished = ended ? 1 : 0;
                timeline.Time = time;

                var tracked = Pose(clip, TimelineMath.Local(clip.Length, clip.Loop, time), pose);
                if (timeline.from.Value != 0) tracked = Blend(ref timeline, step, tracked, pose);
                Write(entity, timeline, tracked, pose);
            }

            Marker.End();
        }

        // Fills in every property, untracked ones with what leaves the base as it is; returns which have a track.
        private int Pose(in TimelineRecord clip, float local, float* pose)
        {
            for (var p = 0; p < Properties; p++)
                pose[p] = p >= (int)TimelineProperty.ScaleX ? 1 : 0;
            var tracked = 0;
            for (var t = 0; t < clip.TrackCount; t++)
            {
                var track = Clips.Tracks[clip.FirstTrack + t];
                pose[(int)track.Property] = TimelineMath.Sample(Clips.Keys + track.FirstKey, track.KeyCount, local);
                tracked |= 1 << (int)track.Property;
            }

            return tracked;
        }

        // Moves the clip being left on and mixes its pose into the new one; returns what either of them tracks.
        private int Blend(ref Timeline2D timeline, float step, int tracked, float* pose)
        {
            var id = timeline.from.Value - 1;
            if ((uint)id >= (uint)Clips.Count)
            {
                timeline.from = default;
                return tracked;
            }

            var clip = Clips.Clips[id];
            timeline.fromTime = TimelineMath.Advance(clip.Length, clip.Loop, timeline.fromTime + step);
            timeline.faded += math.abs(DeltaTime);
            var share = math.saturate(timeline.faded / timeline.fade);
            var old = pose + Properties;
            tracked |= Pose(clip, TimelineMath.Local(clip.Length, clip.Loop, timeline.fromTime), old);
            for (var p = 0; p < Properties; p++) pose[p] = math.lerp(old[p], pose[p], share);
            if (share >= 1) timeline.from = default;
            return tracked;
        }

        private void Write(Entity entity, in Timeline2D timeline, int tracked, float* pose)
        {
            var position = Positions.IndexOf(entity);
            var sprite = Sprites.IndexOf(entity);
            var tilt = Tilts.IndexOf(entity);
            // A child is placed from its local values, so those are what move.
            var child = Children.IndexOf(entity);
            for (var p = 0; p < Properties; p++)
            {
                if ((tracked & 1 << p) == 0) continue;
                var value = pose[p];
                switch ((TimelineProperty)p)
                {
                    case TimelineProperty.PositionX:
                        if (child >= 0) Children.Data[child].Position.x = timeline.Position.x + value;
                        else if (position >= 0) Positions.Data[position].Value.x = timeline.Position.x + value;
                        break;
                    case TimelineProperty.PositionY:
                        if (child >= 0) Children.Data[child].Position.y = timeline.Position.y + value;
                        else if (position >= 0) Positions.Data[position].Value.y = timeline.Position.y + value;
                        break;
                    case TimelineProperty.RotationX:
                        if (tilt >= 0) Tilts.Data[tilt].Angles.x = timeline.Tilt.x + value;
                        break;
                    case TimelineProperty.RotationY:
                        if (tilt >= 0) Tilts.Data[tilt].Angles.y = timeline.Tilt.y + value;
                        break;
                    case TimelineProperty.RotationZ:
                        if (child >= 0) Children.Data[child].Rotation = timeline.Rotation + value;
                        else if (sprite >= 0) Sprites.Data[sprite].Rotation = timeline.Rotation + value;
                        break;
                    case TimelineProperty.ScaleX:
                        if (child >= 0) Children.Data[child].Scale.x = timeline.Scale.x * value;
                        else if (sprite >= 0) Sprites.Data[sprite].Scale.x = timeline.Scale.x * value;
                        break;
                    case TimelineProperty.ScaleY:
                        if (child >= 0) Children.Data[child].Scale.y = timeline.Scale.y * value;
                        else if (sprite >= 0) Sprites.Data[sprite].Scale.y = timeline.Scale.y * value;
                        break;
                    case TimelineProperty.Alpha:
                        if (sprite >= 0) Sprites.Data[sprite].Color = Faded(timeline.Color, value);
                        break;
                }
            }
        }

        // The events passed between the stored time and `step` seconds further, in the order they are passed. Times are
        // unrolled over the rounds of a looping clip; a step longer than a round reports one round. The moment playing
        // starts at counts as passed.
        private void Report(in TimelineRecord clip, Entity entity, in Timeline2D timeline, float step)
        {
            var once = clip.Loop == TimelineLoop.Once;
            var back = clip.Loop == TimelineLoop.PingPong;
            var round = back ? 2 * clip.Length : clip.Length;
            var from = timeline.Time;
            var to = once ? math.clamp(from + step, 0, clip.Length) : from + math.clamp(step, -round, round);
            var forward = step > 0;
            var last = once ? 0 : (int)math.floor(to / round);
            // A there and back clip passes every event twice a round, but those at its ends once.
            var moments = back ? 2 * clip.EventCount : clip.EventCount;
            for (var r = 0; forward ? r <= last : r >= last; r += forward ? 1 : -1)
            for (var m = 0; m < moments; m++)
            {
                var at = forward ? m : moments - 1 - m;
                var returning = at >= clip.EventCount;
                var marker = Clips.Events[clip.FirstEvent + (returning ? moments - 1 - at : at)];
                if (returning && (marker.Time <= 0 || marker.Time >= clip.Length)) continue;
                var when = r * round + (returning ? round - marker.Time : marker.Time);
                var passed = forward ? when > from && when <= to : when < from && when >= to;
                if (passed || timeline.started == 0 && when == from)
                    Events.Add(new TimelineEvent { Entity = entity, Clip = timeline.Clip, Name = marker.Name });
            }
        }

        // Alpha is the highest byte.
        private static uint Faded(uint color, float factor) =>
            color & 0x00FFFFFFu | (uint)math.clamp((color >> 24) * factor + 0.5f, 0, 255) << 24;
    }
}
