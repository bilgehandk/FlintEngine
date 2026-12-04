using System;
using System.Collections.Generic;
using Unity.Collections;
using Unity.Collections.LowLevel.Unsafe;

namespace Flint.Core
{
    internal struct TimelineRecord
    {
        public float Length;
        public TimelineLoop Loop;
        public int FirstTrack;
        public int TrackCount;
        public int FirstEvent;
        public int EventCount;
    }

    internal struct MarkerRecord
    {
        public float Time;
        public int Name;
    }

    internal struct TrackRecord
    {
        public TimelineProperty Property;
        public int FirstKey;
        public int KeyCount;
    }

    /// <summary>Unmanaged, read only window onto a <see cref="TimelineLibrary"/>. Valid until the next asset is added.</summary>
    public readonly unsafe struct TimelineView
    {
        [NativeDisableUnsafePtrRestriction] internal readonly TimelineRecord* Clips;
        [NativeDisableUnsafePtrRestriction] internal readonly TrackRecord* Tracks;
        [NativeDisableUnsafePtrRestriction] internal readonly TimelineKey* Keys;
        [NativeDisableUnsafePtrRestriction] internal readonly MarkerRecord* Events;
        internal readonly int Count;

        internal TimelineView(TimelineRecord* clips, TrackRecord* tracks, TimelineKey* keys, MarkerRecord* events, int count)
        {
            Events = events;
            Clips = clips;
            Tracks = tracks;
            Keys = keys;
            Count = count;
        }
    }

    /// <summary>Keyframe clips in native memory, found by entity and clip name, filled from timeline assets.</summary>
    public sealed unsafe class TimelineLibrary : IDisposable
    {
        private readonly Dictionary<(string, string), TimelineId> byName = new Dictionary<(string, string), TimelineId>();
        private NativeList<TimelineRecord> clips = new NativeList<TimelineRecord>(8, Allocator.Persistent);
        private NativeList<TrackRecord> tracks = new NativeList<TrackRecord>(32, Allocator.Persistent);
        private NativeList<TimelineKey> keys = new NativeList<TimelineKey>(128, Allocator.Persistent);
        private NativeList<MarkerRecord> events = new NativeList<MarkerRecord>(32, Allocator.Persistent);
        private readonly List<string> eventNames = new List<string>();

        /// <summary>
        /// Adds every clip of an asset. Throws <see cref="FlintAssetException"/> before adding anything when an entity
        /// already has a clip of that name.
        /// </summary>
        public void Add(TimelineAsset asset)
        {
            if (asset == null) throw new ArgumentNullException(nameof(asset));
            foreach (var clip in asset.Clips)
                if (byName.ContainsKey((clip.Entity, clip.Name)))
                    throw new FlintAssetException($"Timeline '{clip.Name}' of '{clip.Entity}' already exists.");

            foreach (var clip in asset.Clips)
            {
                var record = new TimelineRecord
                {
                    Length = clip.Length, Loop = clip.Loop, FirstTrack = tracks.Length, TrackCount = clip.Tracks.Count,
                    FirstEvent = events.Length, EventCount = clip.Events.Count,
                };
                foreach (var marker in clip.Events) events.Add(new MarkerRecord { Time = marker.Time, Name = EventId(marker.Name) });
                foreach (var track in clip.Tracks)
                {
                    tracks.Add(new TrackRecord { Property = track.Property, FirstKey = keys.Length, KeyCount = track.Keys.Count });
                    foreach (var key in track.Keys) keys.Add(key);
                }

                clips.Add(record);
                byName.Add((clip.Entity, clip.Name), new TimelineId(clips.Length));
            }
        }

        /// <summary>Looks up a clip of an entity.</summary>
        public bool TryFind(string entity, string name, out TimelineId clip)
        {
            clip = default;
            return entity != null && name != null && byName.TryGetValue((entity, name), out clip);
        }

        /// <summary>Looks up a clip of an entity and throws when it is missing.</summary>
        public TimelineId Find(string entity, string name) =>
            TryFind(entity, name, out var clip) ? clip : throw new FlintAssetException($"'{entity}' has no timeline called '{name}'.");

        /// <summary>Whether a clip has a track for a property.</summary>
        public bool Has(TimelineId clip, TimelineProperty property)
        {
            if (clip.Value <= 0 || clip.Value > clips.Length) return false;
            var record = clips[clip.Value - 1];
            for (var i = 0; i < record.TrackCount; i++)
                if (tracks[record.FirstTrack + i].Property == property)
                    return true;
            return false;
        }

        /// <summary>
        /// The number a <see cref="TimelineEvent"/> carries for an event name; the same for every clip. Ask once and
        /// compare numbers.
        /// </summary>
        public int EventId(string name)
        {
            if (string.IsNullOrEmpty(name)) throw new ArgumentException("An event needs a name.", nameof(name));
            var at = eventNames.IndexOf(name);
            if (at >= 0) return at + 1;
            eventNames.Add(name);
            return eventNames.Count;
        }

        /// <summary>The name behind a number from <see cref="EventId"/>.</summary>
        public string NameOfEvent(int id) =>
            (uint)(id - 1) < (uint)eventNames.Count ? eventNames[id - 1] : throw new ArgumentOutOfRangeException(nameof(id));

        /// <summary>The clips for <see cref="PlayTimelinesJob"/>.</summary>
        public TimelineView View() => new TimelineView(clips.GetUnsafeReadOnlyPtr(), tracks.GetUnsafeReadOnlyPtr(),
            keys.GetUnsafeReadOnlyPtr(), events.GetUnsafeReadOnlyPtr(), clips.Length);

        /// <inheritdoc />
        public void Dispose()
        {
            if (!clips.IsCreated) return;
            clips.Dispose();
            tracks.Dispose();
            keys.Dispose();
            events.Dispose();
        }
    }
}
