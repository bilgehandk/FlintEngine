using System;
using System.Collections.Generic;
using Unity.Mathematics;

namespace Flint.Core
{
    /// <summary>Compiles the human readable timeline format to the binary one.</summary>
    /// <remarks>
    /// <c>{ "format": "flint.timeline", "version": 1, "clips": [ { "entity": "hero", "name": "idle", "length": 1,
    /// "loop": "pingpong", "tracks": [ { "property": "rotation.z", "keys": [ { "t": 0, "v": 0, "ease": "quadInOut" },
    /// { "t": 1, "v": 30 } ] } ] } ] }</c>. Rotations are in degrees in the file and in radians in the asset.
    /// </remarks>
    public static class TimelineJson
    {
        private static readonly string[] Properties =
            { "position.x", "position.y", "rotation.x", "rotation.y", "rotation.z", "scale.x", "scale.y", "alpha" };

        private static readonly string[] Loops = { "once", "loop", "pingpong" };

        private static readonly string[] Eases =
            { "linear", "quadIn", "quadOut", "quadInOut", "cubicOut", "sineInOut", "backOut", "step" };

        /// <summary>The name a property has in the file.</summary>
        public static string NameOf(TimelineProperty property) => Properties[(int)property];

        /// <summary>The name a loop mode has in the file.</summary>
        public static string NameOf(TimelineLoop loop) => Loops[(int)loop];

        /// <summary>The name an easing has in the file.</summary>
        public static string NameOf(Ease ease) => Eases[(int)ease];

        /// <summary>Whether a property is a rotation, written in degrees in the file.</summary>
        public static bool IsAngle(TimelineProperty property) =>
            property >= TimelineProperty.RotationX && property <= TimelineProperty.RotationZ;

        /// <summary>Compiles a timeline file. Errors name the line.</summary>
        public static byte[] Compile(string json) => Parse(json).ToBytes();

        /// <summary>Reads a timeline file. Errors name the line.</summary>
        public static TimelineAsset Parse(string json)
        {
            var root = JsonDocument.Open(json, "flint.timeline", "clips");
            var clips = new List<TimelineClipData>();
            var names = new HashSet<(string, string)>();
            foreach (var clip in JsonDocument.Require(root, "clips", JsonKind.Array).Items)
            {
                JsonDocument.RequireKeys(clip, "a timeline", "entity", "name", "length", "loop", "tracks");
                var entity = JsonDocument.Require(clip, "entity", JsonKind.String).Text;
                var name = JsonDocument.Require(clip, "name", JsonKind.String).Text;
                if (entity.Length == 0) throw new FlintAssetException($"Line {clip.Line}: the entity name is empty.");
                if (name.Length == 0 || !names.Add((entity, name)))
                    throw new FlintAssetException($"Line {clip.Line}: the timeline name '{name}' is empty or used twice for '{entity}'.");
                JsonDocument.Require(clip, "length", JsonKind.Number);
                var length = JsonDocument.Positive(clip, "length", 0);
                var loop = clip.Member("loop") == null ? 0 : Choose(JsonDocument.Require(clip, "loop", JsonKind.String), "loop", Loops);

                var tracks = new List<TimelineTrackData>();
                var seen = 0;
                foreach (var track in JsonDocument.Require(clip, "tracks", JsonKind.Array).Items)
                {
                    JsonDocument.RequireKeys(track, "a track", "property", "keys");
                    var property = (TimelineProperty)Choose(JsonDocument.Require(track, "property", JsonKind.String), "property", Properties);
                    if ((seen & 1 << (int)property) != 0)
                        throw new FlintAssetException($"Line {track.Line}: the track '{NameOf(property)}' appears twice.");
                    seen |= 1 << (int)property;

                    var keys = new List<TimelineKey>();
                    foreach (var key in JsonDocument.Require(track, "keys", JsonKind.Array).Items)
                    {
                        JsonDocument.RequireKeys(key, "a key", "t", "v", "ease");
                        var time = JsonDocument.Number(JsonDocument.Require(key, "t", JsonKind.Number), "t");
                        if (time < 0 || time > length)
                            throw new FlintAssetException($"Line {key.Line}: \"t\" must lie between 0 and the length.");
                        if (keys.Count > 0 && !(time > keys[keys.Count - 1].Time))
                            throw new FlintAssetException($"Line {key.Line}: every key must be later than the one before.");
                        var value = JsonDocument.Number(JsonDocument.Require(key, "v", JsonKind.Number), "v");
                        if (IsAngle(property)) value = math.radians(value);
                        var ease = key.Member("ease") == null ? 0 : Choose(JsonDocument.Require(key, "ease", JsonKind.String), "ease", Eases);
                        keys.Add(new TimelineKey(time, value, (Ease)ease));
                    }

                    if (keys.Count == 0) throw new FlintAssetException($"Line {track.Line}: a track needs at least one key.");
                    tracks.Add(new TimelineTrackData(property, keys));
                }

                clips.Add(new TimelineClipData(entity, name, length, (TimelineLoop)loop, tracks));
            }

            return new TimelineAsset(clips);
        }

        private static int Choose(JsonValue value, string key, string[] names)
        {
            var index = Array.IndexOf(names, value.Text);
            return index >= 0
                ? index
                : throw new FlintAssetException($"Line {value.Line}: \"{key}\" must be one of {string.Join(", ", names)}, not '{value.Text}'.");
        }
    }
}
