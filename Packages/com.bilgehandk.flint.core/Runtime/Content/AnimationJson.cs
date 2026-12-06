using System;
using System.Collections.Generic;

namespace Flint.Core
{
    /// <summary>Compiles the human readable animation format to the binary one.</summary>
    /// <remarks>
    /// <c>{ "format": "flint.animations", "version": 1, "clips": [ { "name": "flame", "loop": true, "fps": 10,
    /// "frames": ["flame1", { "sprite": "flame2", "duration": 0.5 }] } ] }</c>.
    /// A frame is a sprite name, which lasts 1/fps seconds, or an object with its own duration.
    /// </remarks>
    public static class AnimationJson
    {
        /// <summary>Compiles a clip list. Errors name the line.</summary>
        public static byte[] Compile(string json)
        {
            var root = JsonDocument.Open(json, "flint.animations", "clips");
            var clips = new List<AnimationClipData>();
            var names = new HashSet<string>(StringComparer.Ordinal);
            foreach (var clip in JsonDocument.Require(root, "clips", JsonKind.Array).Items)
            {
                JsonDocument.RequireKeys(clip, "a clip", "name", "loop", "fps", "frames");
                var name = JsonDocument.Require(clip, "name", JsonKind.String).Text;
                if (name.Length == 0 || !names.Add(name))
                    throw new FlintAssetException($"Line {clip.Line}: the clip name '{name}' is empty or used twice.");
                var loop = clip.Member("loop") != null && JsonDocument.Require(clip, "loop", JsonKind.Boolean).Boolean;
                var fps = JsonDocument.Positive(clip, "fps", 0);

                var frames = new List<AnimationFrameData>();
                foreach (var frame in JsonDocument.Require(clip, "frames", JsonKind.Array).Items)
                {
                    var sprite = frame.Text;
                    var duration = fps > 0 ? 1 / fps : 0;
                    if (frame.Kind != JsonKind.String)
                    {
                        JsonDocument.RequireKeys(frame, "a frame", "sprite", "duration");
                        sprite = JsonDocument.Require(frame, "sprite", JsonKind.String).Text;
                        duration = JsonDocument.Positive(frame, "duration", duration);
                    }

                    if (!(duration > 0))
                        throw new FlintAssetException($"Line {frame.Line}: the frame needs a duration, or its clip an fps.");
                    if (sprite.Length == 0) throw new FlintAssetException($"Line {frame.Line}: the frame needs a sprite name.");
                    frames.Add(new AnimationFrameData(sprite, duration));
                }

                if (frames.Count == 0) throw new FlintAssetException($"Line {clip.Line}: clip '{name}' needs at least one frame.");
                clips.Add(new AnimationClipData(name, loop, frames));
            }

            return new AnimationAsset(clips).ToBytes();
        }
    }
}
