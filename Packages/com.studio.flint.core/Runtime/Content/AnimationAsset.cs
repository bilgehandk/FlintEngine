using System;
using System.Collections.Generic;

namespace Flint.Core
{
    /// <summary>One frame of a clip as content describes it: by sprite name.</summary>
    public readonly struct AnimationFrameData
    {
        /// <summary>Name of the sprite.</summary>
        public readonly string Sprite;
        /// <summary>Seconds the frame lasts.</summary>
        public readonly float Duration;

        /// <summary>Creates a frame.</summary>
        public AnimationFrameData(string sprite, float duration)
        {
            Sprite = sprite;
            Duration = duration;
        }
    }

    /// <summary>One named clip of an <see cref="AnimationAsset"/>.</summary>
    public sealed class AnimationClipData
    {
        private readonly AnimationFrameData[] frames;

        /// <summary>Creates a clip. It needs a name and frames with a sprite and a positive, finite duration.</summary>
        public AnimationClipData(string name, bool loop, IReadOnlyList<AnimationFrameData> frames)
        {
            if (string.IsNullOrEmpty(name)) throw new ArgumentException("A clip needs a name.", nameof(name));
            if (frames == null || frames.Count == 0) throw new ArgumentException($"Clip '{name}' needs at least one frame.", nameof(frames));
            this.frames = new AnimationFrameData[frames.Count];
            for (var i = 0; i < frames.Count; i++)
            {
                var frame = frames[i];
                if (string.IsNullOrEmpty(frame.Sprite)) throw new ArgumentException($"Clip '{name}', frame {i} has no sprite.");
                if (!(frame.Duration > 0) || float.IsInfinity(frame.Duration))
                    throw new ArgumentException($"Clip '{name}', frame {i} needs a positive, finite duration.");
                this.frames[i] = frame;
            }

            Name = name;
            Loop = loop;
        }

        /// <summary>Name the game looks the clip up by.</summary>
        public string Name { get; }
        /// <summary>Whether it starts over at its end.</summary>
        public bool Loop { get; }
        /// <summary>Frames in playing order.</summary>
        public IReadOnlyList<AnimationFrameData> Frames => frames;
    }

    /// <summary>A set of clips, stored in a binary content file. Add it to an <see cref="AnimationLibrary"/>.</summary>
    public sealed class AnimationAsset
    {
        private readonly AnimationClipData[] clips;

        /// <summary>Creates an asset from clips with unique names.</summary>
        public AnimationAsset(IReadOnlyList<AnimationClipData> clips)
        {
            if (clips == null) throw new ArgumentNullException(nameof(clips));
            this.clips = new AnimationClipData[clips.Count];
            var names = new HashSet<string>(StringComparer.Ordinal);
            for (var i = 0; i < clips.Count; i++)
            {
                var clip = clips[i] ?? throw new ArgumentException($"Clip {i} is null.", nameof(clips));
                if (!names.Add(clip.Name)) throw new ArgumentException($"Clip name '{clip.Name}' appears twice.", nameof(clips));
                this.clips[i] = clip;
            }
        }

        /// <summary>The clips in file order.</summary>
        public IReadOnlyList<AnimationClipData> Clips => clips;

        /// <summary>Serializes to the binary animation format.</summary>
        public byte[] ToBytes() => ContentFormat.Pack(ContentFormat.AnimationKind, writer =>
        {
            writer.Int32(clips.Length);
            foreach (var clip in clips)
            {
                writer.String(clip.Name);
                writer.Int32(clip.Loop ? 1 : 0);
                writer.Int32(clip.Frames.Count);
                foreach (var frame in clip.Frames)
                {
                    writer.String(frame.Sprite);
                    writer.Single(frame.Duration);
                }
            }
        });

        /// <summary>Reads the binary animation format. Throws <see cref="FlintAssetException"/> for anything malformed.</summary>
        public static AnimationAsset Load(byte[] bytes)
        {
            if (bytes == null) throw new ArgumentNullException(nameof(bytes));
            var reader = ContentFormat.Open(bytes, ContentFormat.AnimationKind);
            try
            {
                var clips = new AnimationClipData[reader.Count("clip", 2 + 2 * sizeof(int))];
                for (var c = 0; c < clips.Length; c++)
                {
                    var name = reader.String();
                    var loop = reader.Int32();
                    if (loop != 0 && loop != 1) throw new FlintAssetException($"Clip '{name}' has an unknown loop mode {loop}.");
                    var frames = new AnimationFrameData[reader.Count("frame", 2 + sizeof(float))];
                    for (var f = 0; f < frames.Length; f++) frames[f] = new AnimationFrameData(reader.String(), reader.Single());
                    clips[c] = new AnimationClipData(name, loop == 1, frames);
                }

                reader.End();
                return new AnimationAsset(clips);
            }
            catch (ArgumentException exception)
            {
                throw new FlintAssetException(exception.Message, exception);
            }
        }
    }
}
