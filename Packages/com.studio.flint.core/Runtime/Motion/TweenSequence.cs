using System;
using System.Collections.Generic;
using Unity.Burst;
using Unity.Collections;
using Unity.Collections.LowLevel.Unsafe;
using Unity.Jobs;
using Unity.Mathematics;

namespace Flint.Core
{
    /// <summary>Handle of a sequence of a <see cref="TweenSequences"/> table. The default value is "no sequence".</summary>
    public readonly struct SequenceId
    {
        /// <summary>Table index plus one.</summary>
        public readonly int Value;

        internal SequenceId(int value) => Value = value;
    }

    /// <summary>
    /// Plays a sequence on an entity: <see cref="TweenSequenceJob"/> puts one step after the other into the entity's
    /// <see cref="Tween2D"/>, which the entity must have.
    /// </summary>
    public struct TweenSequence2D
    {
        /// <summary>The sequence being played.</summary>
        public SequenceId Sequence;
        // Steps started so far.
        internal int started;
        internal int finished;

        /// <summary>Whether the last step of a sequence that does not loop has arrived.</summary>
        public bool Finished => finished != 0;

        /// <summary>A sequence from its first step.</summary>
        public static TweenSequence2D Play(SequenceId sequence) => new TweenSequence2D { Sequence = sequence };
    }

    internal struct SequenceRecord
    {
        public int First;
        public int Count;
        public int Loop;
    }

    /// <summary>Unmanaged, read only window onto <see cref="TweenSequences"/>. Valid until the next sequence is added.</summary>
    public readonly unsafe struct TweenSequenceView
    {
        [NativeDisableUnsafePtrRestriction] internal readonly SequenceRecord* Records;
        [NativeDisableUnsafePtrRestriction] internal readonly Tween2D* Steps;
        internal readonly int Count;

        internal TweenSequenceView(SequenceRecord* records, Tween2D* steps, int count)
        {
            Records = records;
            Steps = steps;
            Count = count;
        }
    }

    /// <summary>Owns the tween sequences that <see cref="TweenSequence2D"/> components refer to.</summary>
    public sealed unsafe class TweenSequences : IDisposable
    {
        private UnsafeList<SequenceRecord> records;
        private UnsafeList<Tween2D> steps;

        /// <summary>An empty table.</summary>
        public TweenSequences()
        {
            records = new UnsafeList<SequenceRecord>(8, Allocator.Persistent);
            steps = new UnsafeList<Tween2D>(32, Allocator.Persistent);
        }

        /// <summary>
        /// Adds tweens that play one after the other, all of them once and with a positive, finite duration. Use
        /// <see cref="Tween2D.Wait"/> for a pause.
        /// </summary>
        public SequenceId Add(IReadOnlyList<Tween2D> sequence, bool loop = false)
        {
            ThrowIfDisposed();
            if (sequence == null) throw new ArgumentNullException(nameof(sequence));
            if (sequence.Count == 0) throw new ArgumentException("A sequence needs a step.", nameof(sequence));
            for (var i = 0; i < sequence.Count; i++)
                if (sequence[i].Mode != TweenMode.Once || !(sequence[i].Duration > 0) || float.IsInfinity(sequence[i].Duration))
                    throw new ArgumentException($"Step {i} must play once and have a positive, finite duration.", nameof(sequence));
            records.Add(new SequenceRecord { First = steps.Length, Count = sequence.Count, Loop = loop ? 1 : 0 });
            for (var i = 0; i < sequence.Count; i++) steps.Add(sequence[i]);
            return new SequenceId(records.Length);
        }

        /// <summary>Unmanaged view for jobs.</summary>
        public TweenSequenceView View()
        {
            ThrowIfDisposed();
            return new TweenSequenceView(records.Ptr, steps.Ptr, records.Length);
        }

        /// <inheritdoc />
        public void Dispose()
        {
            if (!records.IsCreated) return;
            records.Dispose();
            steps.Dispose();
        }

        private void ThrowIfDisposed()
        {
            if (!records.IsCreated) throw new ObjectDisposedException(nameof(TweenSequences));
        }
    }

    /// <summary>Moves every playing sequence on. Run it in the fixed step, before <see cref="TweenJob"/>.</summary>
    [BurstCompile(CompileSynchronously = true)]
    public unsafe struct TweenSequenceJob : IJob
    {
        /// <summary>The playing sequences.</summary>
        public ComponentView<TweenSequence2D> Playing;
        /// <summary>The tweens they write into.</summary>
        public ComponentView<Tween2D> Tweens;
        /// <summary>The sequences.</summary>
        public TweenSequenceView Sequences;

        /// <inheritdoc />
        public void Execute()
        {
            for (var i = 0; i < Playing.Count; i++)
            {
                ref var playing = ref Playing.Data[i];
                var index = playing.Sequence.Value - 1;
                if ((uint)index >= (uint)Sequences.Count || playing.finished != 0) continue;
                var at = Tweens.IndexOf(Playing.Entities[i]);
                if (at < 0) continue;
                ref var tween = ref Tweens.Data[at];
                if (playing.started > 0 && !tween.Finished) continue;
                var record = Sequences.Records[index];
                var next = playing.started;
                // What the last step ran over its end is the beginning of the next one.
                // A tween that has arrived keeps counting, so its time says how far it overshot.
                var carry = next > 0 ? math.max(tween.Time - Sequences.Steps[record.First + next - 1].Duration, 0) : 0;
                if (next >= record.Count)
                {
                    if (record.Loop == 0)
                    {
                        playing.finished = 1;
                        continue;
                    }

                    next = 0;
                }

                tween = Sequences.Steps[record.First + next];
                tween.Time = math.min(carry, tween.Duration);
                playing.started = next + 1;
            }
        }
    }
}
