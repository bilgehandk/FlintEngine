using System;
using System.Collections.Generic;
using Unity.Collections;
using Unity.Collections.LowLevel.Unsafe;
using Unity.Mathematics;

namespace Flint.Core
{
    /// <summary>Handle of a clip in an <see cref="AnimationTable"/>. The default value is "no clip".</summary>
    public readonly struct AnimationId
    {
        /// <summary>Table index plus one.</summary>
        public readonly int Value;

        internal AnimationId(int value) => Value = value;
    }

    /// <summary>One frame of a clip.</summary>
    public readonly struct AnimationFrame
    {
        /// <summary>Sprite shown by the frame.</summary>
        public readonly SpriteId Sprite;
        /// <summary>Seconds the frame lasts.</summary>
        public readonly float Duration;

        /// <summary>Creates a frame.</summary>
        public AnimationFrame(SpriteId sprite, float duration)
        {
            Sprite = sprite;
            Duration = duration;
        }
    }

    internal struct ClipRecord
    {
        public int First;
        public int Count;
        public float Length;
        public bool Loop;
    }

    internal struct FrameRecord
    {
        public SpriteId Sprite;
        /// <summary>Clip time at which the frame ends.</summary>
        public float End;
    }

    /// <summary>Unmanaged, read only window onto an <see cref="AnimationTable"/>. Valid until the next clip is added.</summary>
    public readonly unsafe struct AnimationView
    {
        private const int LinearFrames = 16;

        [NativeDisableUnsafePtrRestriction] private readonly ClipRecord* clips;
        [NativeDisableUnsafePtrRestriction] private readonly FrameRecord* frames;
        private readonly int clipCount;

        internal AnimationView(ClipRecord* clips, FrameRecord* frames, int clipCount)
        {
            this.clips = clips;
            this.frames = frames;
            this.clipCount = clipCount;
        }

        /// <summary>
        /// The sprite a clip shows at <paramref name="time"/> seconds; times outside the clip show its first or last
        /// frame. False for a clip this table does not have.
        /// </summary>
        public bool TrySample(AnimationId clip, float time, out SpriteId sprite)
        {
            if (!TryGet(clip, out var record))
            {
                sprite = default;
                return false;
            }

            sprite = Sample(record, time);
            return true;
        }

        // The first frame that ends after the time, or else the last. Short clips are counted through: the loads are
        // independent of each other, unlike the steps of a binary search. Long clips are searched.
        internal SpriteId Sample(in ClipRecord clip, float time)
        {
            var first = clip.First;
            var count = clip.Count;
            while (count > LinearFrames)
            {
                var half = count >> 1;
                first = math.select(first, first + half, frames[first + half - 1].End <= time);
                count -= half;
            }

            var found = first;
            for (var i = first; i < first + count - 1; i++) found += math.select(0, 1, frames[i].End <= time);
            return frames[found].Sprite;
        }

        internal bool TryGet(AnimationId clip, out ClipRecord record)
        {
            var index = clip.Value - 1;
            var found = (uint)index < (uint)clipCount;
            record = found ? clips[index] : default;
            return found;
        }
    }

    /// <summary>Owns the clips that <see cref="SpriteAnimation2D"/> components refer to by <see cref="AnimationId"/>.</summary>
    public sealed unsafe class AnimationTable : IDisposable
    {
        private UnsafeList<ClipRecord> clips;
        private UnsafeList<FrameRecord> frames;

        /// <summary>Preallocates room for <paramref name="clipCapacity"/> clips.</summary>
        public AnimationTable(int clipCapacity = 16)
        {
            clips = new UnsafeList<ClipRecord>(clipCapacity, Allocator.Persistent);
            frames = new UnsafeList<FrameRecord>(clipCapacity * 4, Allocator.Persistent);
        }

        /// <summary>Number of clips.</summary>
        public int Count => clips.IsCreated ? clips.Length : 0;

        /// <summary>
        /// Adds a clip. A looping clip starts over at its end; another one stays on its last frame.
        /// Every frame needs a sprite and a positive, finite duration.
        /// </summary>
        public AnimationId Add(IReadOnlyList<AnimationFrame> clip, bool loop)
        {
            ThrowIfDisposed();
            if (clip == null) throw new ArgumentNullException(nameof(clip));
            if (clip.Count == 0) throw new ArgumentException("A clip needs at least one frame.", nameof(clip));
            var length = 0f;
            for (var i = 0; i < clip.Count; i++)
            {
                if (clip[i].Sprite.Value <= 0) throw new ArgumentException($"Frame {i} has no sprite.", nameof(clip));
                if (!(clip[i].Duration > 0) || float.IsInfinity(clip[i].Duration))
                    throw new ArgumentException($"Frame {i} needs a positive, finite duration.", nameof(clip));
                length += clip[i].Duration;
            }

            if (float.IsInfinity(length)) throw new ArgumentException("The clip is too long.", nameof(clip));

            var record = new ClipRecord { First = frames.Length, Count = clip.Count, Length = length, Loop = loop };
            var end = 0f;
            for (var i = 0; i < clip.Count; i++)
            {
                end += clip[i].Duration;
                frames.Add(new FrameRecord { Sprite = clip[i].Sprite, End = end });
            }

            clips.Add(record);
            return new AnimationId(clips.Length);
        }

        /// <summary>Duration of a clip in seconds.</summary>
        public float Length(AnimationId clip) => View().TryGet(clip, out var record)
            ? record.Length
            : throw new ArgumentException("This table has no such clip.", nameof(clip));

        /// <summary>Unmanaged view for systems and jobs.</summary>
        public AnimationView View()
        {
            ThrowIfDisposed();
            return new AnimationView(clips.Ptr, frames.Ptr, clips.Length);
        }

        /// <inheritdoc />
        public void Dispose()
        {
            if (!clips.IsCreated) return;
            clips.Dispose();
            frames.Dispose();
        }

        private void ThrowIfDisposed()
        {
            if (!clips.IsCreated) throw new ObjectDisposedException(nameof(AnimationTable));
        }
    }
}
