using System;
using System.Collections.Generic;

namespace Flint.Core
{
    /// <summary>The keys of one property inside a clip.</summary>
    public sealed class TimelineTrackData
    {
        private readonly TimelineKey[] keys;

        /// <summary>Creates a track. It needs at least one key; times ascend and values are finite.</summary>
        public TimelineTrackData(TimelineProperty property, IReadOnlyList<TimelineKey> keys)
        {
            if ((uint)property > (uint)TimelineProperty.Alpha) throw new ArgumentException($"Unknown property {(int)property}.");
            if (keys == null || keys.Count == 0) throw new ArgumentException($"The {property} track needs at least one key.");
            this.keys = new TimelineKey[keys.Count];
            var previous = float.NegativeInfinity;
            for (var i = 0; i < keys.Count; i++)
            {
                var key = keys[i];
                if (!(key.Time >= 0) || float.IsInfinity(key.Time) || !(key.Time > previous))
                    throw new ArgumentException($"{property}: every key must be later than the one before, from zero on.");
                if (float.IsNaN(key.Value) || float.IsInfinity(key.Value))
                    throw new ArgumentException($"{property}: key values must be finite.");
                if ((uint)key.Ease > (uint)Ease.Step) throw new ArgumentException($"{property}: unknown ease {(int)key.Ease}.");
                previous = key.Time;
                this.keys[i] = key;
            }

            Property = property;
        }

        /// <summary>What the track changes.</summary>
        public TimelineProperty Property { get; }
        /// <summary>Keys in ascending time.</summary>
        public IReadOnlyList<TimelineKey> Keys => keys;
        internal TimelineKey[] Array => keys;
    }

    /// <summary>One named keyframe clip of one entity.</summary>
    public sealed class TimelineClipData
    {
        private readonly TimelineTrackData[] tracks;

        /// <summary>Creates a clip. Each property has at most one track and no key lies past the length.</summary>
        public TimelineClipData(string entity, string name, float length, TimelineLoop loop, IReadOnlyList<TimelineTrackData> tracks)
        {
            if (string.IsNullOrEmpty(entity)) throw new ArgumentException("A timeline needs an entity.", nameof(entity));
            if (string.IsNullOrEmpty(name)) throw new ArgumentException("A timeline needs a name.", nameof(name));
            if (!(length > 0) || float.IsInfinity(length))
                throw new ArgumentException($"Timeline '{name}' needs a positive, finite length.", nameof(length));
            if ((uint)loop > (uint)TimelineLoop.PingPong) throw new ArgumentException($"Unknown loop mode {(int)loop}.", nameof(loop));
            if (tracks == null) throw new ArgumentNullException(nameof(tracks));
            this.tracks = new TimelineTrackData[tracks.Count];
            var seen = 0;
            for (var i = 0; i < tracks.Count; i++)
            {
                var track = tracks[i] ?? throw new ArgumentException($"Track {i} is null.", nameof(tracks));
                if ((seen & 1 << (int)track.Property) != 0)
                    throw new ArgumentException($"Timeline '{name}' has the {track.Property} track twice.", nameof(tracks));
                if (track.Keys[track.Keys.Count - 1].Time > length)
                    throw new ArgumentException($"Timeline '{name}' has a key past its length.", nameof(tracks));
                seen |= 1 << (int)track.Property;
                this.tracks[i] = track;
            }

            Entity = entity;
            Name = name;
            Length = length;
            Loop = loop;
        }

        /// <summary>Name of the entity in the scene.</summary>
        public string Entity { get; }
        /// <summary>Name the game looks the clip up by.</summary>
        public string Name { get; }
        /// <summary>Seconds from start to end.</summary>
        public float Length { get; }
        /// <summary>What happens at the end.</summary>
        public TimelineLoop Loop { get; }
        /// <summary>The tracks, at most one per property.</summary>
        public IReadOnlyList<TimelineTrackData> Tracks => tracks;

        /// <summary>
        /// The value of a property at <paramref name="time"/> seconds inside the clip; false when it has no track.
        /// </summary>
        public unsafe bool TrySample(TimelineProperty property, float time, out float value)
        {
            foreach (var track in tracks)
            {
                if (track.Property != property) continue;
                fixed (TimelineKey* keys = track.Array) value = TimelineMath.Sample(keys, track.Array.Length, time);
                return true;
            }

            value = 0;
            return false;
        }

        /// <summary>
        /// Where in a clip of <paramref name="length"/> seconds a playback that has run <paramref name="time"/> seconds
        /// is: clamped, wrapped or folded back, as the loop mode says.
        /// </summary>
        public static float LocalTime(float length, TimelineLoop loop, float time) =>
            TimelineMath.Local(length, loop, TimelineMath.Advance(length, loop, time));
    }

    /// <summary>A set of keyframe clips, stored in a binary content file. Add it to a <see cref="TimelineLibrary"/>.</summary>
    public sealed class TimelineAsset
    {
        private readonly TimelineClipData[] clips;

        /// <summary>Creates an asset from clips whose names are unique per entity.</summary>
        public TimelineAsset(IReadOnlyList<TimelineClipData> clips)
        {
            if (clips == null) throw new ArgumentNullException(nameof(clips));
            this.clips = new TimelineClipData[clips.Count];
            var names = new HashSet<(string, string)>();
            for (var i = 0; i < clips.Count; i++)
            {
                var clip = clips[i] ?? throw new ArgumentException($"Clip {i} is null.", nameof(clips));
                if (!names.Add((clip.Entity, clip.Name)))
                    throw new ArgumentException($"'{clip.Entity}' has the timeline '{clip.Name}' twice.", nameof(clips));
                this.clips[i] = clip;
            }
        }

        /// <summary>The clips in file order. The first clip of an entity is the one it plays from the start.</summary>
        public IReadOnlyList<TimelineClipData> Clips => clips;

        /// <summary>Serializes to the binary timeline format.</summary>
        public byte[] ToBytes() => ContentFormat.Pack(ContentFormat.TimelineKind, writer =>
        {
            writer.Int32(clips.Length);
            foreach (var clip in clips)
            {
                writer.String(clip.Entity);
                writer.String(clip.Name);
                writer.Single(clip.Length);
                writer.Int32((int)clip.Loop);
                writer.Int32(clip.Tracks.Count);
                foreach (var track in clip.Tracks)
                {
                    writer.Int32((int)track.Property);
                    writer.Int32(track.Keys.Count);
                    foreach (var key in track.Keys)
                    {
                        writer.Single(key.Time);
                        writer.Single(key.Value);
                        writer.Int32((int)key.Ease);
                    }
                }
            }
        });

        /// <summary>Reads the binary timeline format. Throws <see cref="FlintAssetException"/> for anything malformed.</summary>
        public static TimelineAsset Load(byte[] bytes)
        {
            if (bytes == null) throw new ArgumentNullException(nameof(bytes));
            var reader = ContentFormat.Open(bytes, ContentFormat.TimelineKind);
            try
            {
                var clips = new TimelineClipData[reader.Count("timeline", 2 * 2 + 3 * sizeof(int))];
                for (var c = 0; c < clips.Length; c++)
                {
                    var entity = reader.String();
                    var name = reader.String();
                    var length = reader.Single();
                    var loop = (TimelineLoop)reader.Int32();
                    var tracks = new TimelineTrackData[reader.Count("track", 5 * sizeof(int))];
                    for (var t = 0; t < tracks.Length; t++)
                    {
                        var property = (TimelineProperty)reader.Int32();
                        var keys = new TimelineKey[reader.Count("key", 3 * sizeof(int))];
                        for (var k = 0; k < keys.Length; k++)
                            keys[k] = new TimelineKey(reader.Single(), reader.Single(), (Ease)reader.Int32());
                        tracks[t] = new TimelineTrackData(property, keys);
                    }

                    clips[c] = new TimelineClipData(entity, name, length, loop, tracks);
                }

                reader.End();
                return new TimelineAsset(clips);
            }
            catch (ArgumentException exception)
            {
                throw new FlintAssetException(exception.Message, exception);
            }
        }
    }
}
