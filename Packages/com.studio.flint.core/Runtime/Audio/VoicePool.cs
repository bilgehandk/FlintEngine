using System;

namespace Flint.Core
{
    /// <summary>Decides which of a fixed number of voices plays a sound.</summary>
    public sealed class VoicePool
    {
        private readonly double[] ends;
        private readonly int[] priorities;
        private readonly long[] started;
        private long sequence;

        /// <summary>Creates a pool of <paramref name="count"/> voices.</summary>
        public VoicePool(int count)
        {
            if (count < 1) throw new ArgumentOutOfRangeException(nameof(count));
            ends = new double[count];
            priorities = new int[count];
            started = new long[count];
            Clear();
        }

        /// <summary>Number of voices.</summary>
        public int Count => ends.Length;
        /// <summary>Requests that got no voice since the pool was created.</summary>
        public int Dropped { get; private set; }

        /// <summary>Whether a voice is still playing at <paramref name="now"/>.</summary>
        public bool IsBusy(int voice, double now) =>
            (uint)voice < (uint)ends.Length ? now < ends[voice] : throw new ArgumentOutOfRangeException(nameof(voice));

        /// <summary>
        /// Returns the voice for a request, or -1. The first free voice is used; otherwise the least important and then
        /// oldest voice is taken over, but only from a request that is not more important than this one.
        /// <paramref name="length"/> is the sound's duration at pitch one.
        /// </summary>
        public int Acquire(in SoundRequest request, double now, float length)
        {
            var chosen = -1;
            for (var voice = 0; voice < ends.Length; voice++)
            {
                if (now >= ends[voice])
                {
                    chosen = voice;
                    break;
                }

                if (chosen < 0 || priorities[voice] < priorities[chosen]
                    || priorities[voice] == priorities[chosen] && started[voice] < started[chosen])
                    chosen = voice;
            }

            if (now < ends[chosen] && priorities[chosen] > request.Priority)
            {
                Dropped++;
                return -1;
            }

            ends[chosen] = now + length / (request.Pitch > 0 ? request.Pitch : 1);
            priorities[chosen] = request.Priority;
            started[chosen] = ++sequence;
            return chosen;
        }

        /// <summary>Marks every voice as free.</summary>
        public void Clear()
        {
            for (var voice = 0; voice < ends.Length; voice++) ends[voice] = double.NegativeInfinity;
        }
    }
}
