using System;

namespace Flint.Core
{
    /// <summary>What one frame cost, in milliseconds, and what it held.</summary>
    public struct FrameSample
    {
        /// <summary>Polling input.</summary>
        public float Input;
        /// <summary>All fixed steps of the frame together.</summary>
        public float Step;
        /// <summary>The app's rendering.</summary>
        public float Render;
        /// <summary>Handing out sounds and mixing.</summary>
        public float Audio;
        /// <summary>Handing the sprites to the platform; not the graphics card's work.</summary>
        public float Draw;
        /// <summary>The whole frame of the loop.</summary>
        public float Total;
        /// <summary>Fixed steps simulated.</summary>
        public int Steps;
        /// <summary>Entities alive at the end.</summary>
        public int Entities;
        /// <summary>Quads prepared for drawing.</summary>
        public int Quads;
        /// <summary>Draw batches they make.</summary>
        public int Batches;
    }

    /// <summary>The latest frames, for a profiler to read. Nothing is allocated after construction.</summary>
    public sealed class FrameProfile
    {
        private readonly FrameSample[] samples;
        private int next;

        /// <summary>Room for <paramref name="capacity"/> frames.</summary>
        public FrameProfile(int capacity)
        {
            if (capacity < 1) throw new ArgumentOutOfRangeException(nameof(capacity));
            samples = new FrameSample[capacity];
        }

        /// <summary>How many frames fit.</summary>
        public int Capacity => samples.Length;
        /// <summary>How many frames are held.</summary>
        public int Count { get; private set; }
        /// <summary>The newest frame; zeros when there is none.</summary>
        public FrameSample Last => Count == 0 ? default : this[Count - 1];

        /// <summary>A held frame; 0 is the oldest.</summary>
        public FrameSample this[int index]
        {
            get
            {
                if ((uint)index >= (uint)Count) throw new ArgumentOutOfRangeException(nameof(index));
                var at = next - Count + index;
                return samples[at < 0 ? at + samples.Length : at];
            }
        }

        /// <summary>Keeps a frame, dropping the oldest one when full.</summary>
        public void Add(in FrameSample sample)
        {
            samples[next] = sample;
            next = (next + 1) % samples.Length;
            if (Count < samples.Length) Count++;
        }

        /// <summary>Forgets every frame.</summary>
        public void Clear() => next = Count = 0;

        /// <summary>The mean of every field over the held frames; counts are rounded down.</summary>
        public FrameSample Average()
        {
            if (Count == 0) return default;
            var sum = default(FrameSample);
            long steps = 0, entities = 0, quads = 0, batches = 0;
            // Order does not matter, and the held frames are the first Count slots.
            for (var i = 0; i < Count; i++)
            {
                ref readonly var sample = ref samples[i];
                sum.Input += sample.Input;
                sum.Step += sample.Step;
                sum.Render += sample.Render;
                sum.Audio += sample.Audio;
                sum.Draw += sample.Draw;
                sum.Total += sample.Total;
                steps += sample.Steps;
                entities += sample.Entities;
                quads += sample.Quads;
                batches += sample.Batches;
            }

            var share = 1f / Count;
            sum.Input *= share;
            sum.Step *= share;
            sum.Render *= share;
            sum.Audio *= share;
            sum.Draw *= share;
            sum.Total *= share;
            sum.Steps = (int)(steps / Count);
            sum.Entities = (int)(entities / Count);
            sum.Quads = (int)(quads / Count);
            sum.Batches = (int)(batches / Count);
            return sum;
        }

        /// <summary>The largest value of every field over the held frames; they need not come from one frame.</summary>
        public FrameSample Worst()
        {
            var worst = default(FrameSample);
            for (var i = 0; i < Count; i++)
            {
                ref readonly var sample = ref samples[i];
                if (sample.Input > worst.Input) worst.Input = sample.Input;
                if (sample.Step > worst.Step) worst.Step = sample.Step;
                if (sample.Render > worst.Render) worst.Render = sample.Render;
                if (sample.Audio > worst.Audio) worst.Audio = sample.Audio;
                if (sample.Draw > worst.Draw) worst.Draw = sample.Draw;
                if (sample.Total > worst.Total) worst.Total = sample.Total;
                if (sample.Steps > worst.Steps) worst.Steps = sample.Steps;
                if (sample.Entities > worst.Entities) worst.Entities = sample.Entities;
                if (sample.Quads > worst.Quads) worst.Quads = sample.Quads;
                if (sample.Batches > worst.Batches) worst.Batches = sample.Batches;
            }

            return worst;
        }
    }
}
