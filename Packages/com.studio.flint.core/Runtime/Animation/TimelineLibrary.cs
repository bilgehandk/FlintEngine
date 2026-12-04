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
        internal readonly int Count;

        internal TimelineView(TimelineRecord* clips, TrackRecord* tracks, TimelineKey* keys, int count)
        {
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
                };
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

        /// <summary>The clips for <see cref="PlayTimelinesJob"/>.</summary>
        public TimelineView View() => new TimelineView(clips.GetUnsafeReadOnlyPtr(), tracks.GetUnsafeReadOnlyPtr(),
            keys.GetUnsafeReadOnlyPtr(), clips.Length);

        /// <inheritdoc />
        public void Dispose()
        {
            if (!clips.IsCreated) return;
            clips.Dispose();
            tracks.Dispose();
            keys.Dispose();
        }
    }
}
