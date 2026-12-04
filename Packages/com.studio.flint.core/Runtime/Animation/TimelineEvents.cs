using System;
using Unity.Collections;
using Unity.Collections.LowLevel.Unsafe;

namespace Flint.Core
{
    /// <summary>A moment a timeline passed.</summary>
    public struct TimelineEvent
    {
        /// <summary>Whose timeline.</summary>
        public Entity Entity;
        /// <summary>The clip that has the event.</summary>
        public TimelineId Clip;
        /// <summary>Which event, see <see cref="TimelineLibrary.EventId"/>.</summary>
        public int Name;
    }

    /// <summary>Unmanaged window onto a <see cref="TimelineEvents"/>; the default one takes nothing.</summary>
    public readonly unsafe struct TimelineEventView
    {
        [NativeDisableUnsafePtrRestriction] private readonly TimelineEvent* items;
        // Held, then lost.
        [NativeDisableUnsafePtrRestriction] private readonly int* counts;
        private readonly int capacity;

        internal TimelineEventView(TimelineEvent* items, int* counts, int capacity)
        {
            this.items = items;
            this.counts = counts;
            this.capacity = capacity;
        }

        internal bool IsCreated => counts != null;

        internal void Clear()
        {
            if (!IsCreated) return;
            counts[0] = 0;
            counts[1] = 0;
        }

        internal void Add(in TimelineEvent item)
        {
            if (!IsCreated) return;
            if (counts[0] < capacity) items[counts[0]++] = item;
            else counts[1]++;
        }
    }

    /// <summary>
    /// The events of the last <see cref="PlayTimelinesJob"/>, in a queue of fixed size. Read it after the job; the next
    /// run empties it.
    /// </summary>
    public sealed unsafe class TimelineEvents : IDisposable
    {
        private NativeArray<TimelineEvent> items;
        private NativeArray<int> counts;

        /// <summary>Room for <paramref name="capacity"/> events per step.</summary>
        public TimelineEvents(int capacity)
        {
            if (capacity < 1) throw new ArgumentOutOfRangeException(nameof(capacity));
            items = new NativeArray<TimelineEvent>(capacity, Allocator.Persistent);
            counts = new NativeArray<int>(2, Allocator.Persistent);
        }

        /// <summary>Events held.</summary>
        public int Count => counts.IsCreated ? counts[0] : 0;

        /// <summary>Events of the last step that found no room.</summary>
        public int Dropped => counts.IsCreated ? counts[1] : 0;

        /// <summary>An event, in the order they happened for each entity.</summary>
        public TimelineEvent this[int index] =>
            (uint)index < (uint)Count ? items[index] : throw new ArgumentOutOfRangeException(nameof(index));

        /// <summary>The queue for the job.</summary>
        public TimelineEventView View() => new TimelineEventView((TimelineEvent*)items.GetUnsafePtr(), (int*)counts.GetUnsafePtr(), items.Length);

        /// <inheritdoc />
        public void Dispose()
        {
            if (!counts.IsCreated) return;
            items.Dispose();
            counts.Dispose();
        }
    }
}
