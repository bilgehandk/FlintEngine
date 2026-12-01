using System;
using Unity.Burst;
using Unity.Collections;
using Unity.Collections.LowLevel.Unsafe;
using Unity.Jobs;
using Unity.Profiling;

namespace Flint.Core
{
    /// <summary>Two entities that touch, the one with the lower slot first.</summary>
    public readonly struct ContactPair : IComparable<ContactPair>, IEquatable<ContactPair>
    {
        /// <summary>The entity with the lower slot.</summary>
        public readonly Entity A;
        /// <summary>The other one.</summary>
        public readonly Entity B;

        /// <summary>The pair of two entities, given in either order.</summary>
        public ContactPair(Entity first, Entity second)
        {
            var swap = first.Index > second.Index || first.Index == second.Index && first.Generation > second.Generation;
            A = swap ? second : first;
            B = swap ? first : second;
        }

        /// <inheritdoc />
        public int CompareTo(ContactPair other)
        {
            if (A.Index != other.A.Index) return A.Index < other.A.Index ? -1 : 1;
            if (B.Index != other.B.Index) return B.Index < other.B.Index ? -1 : 1;
            if (A.Generation != other.A.Generation) return A.Generation < other.A.Generation ? -1 : 1;
            if (B.Generation != other.B.Generation) return B.Generation < other.B.Generation ? -1 : 1;
            return 0;
        }

        /// <inheritdoc />
        public bool Equals(ContactPair other) => CompareTo(other) == 0;

        /// <inheritdoc />
        public override bool Equals(object obj) => obj is ContactPair other && Equals(other);

        /// <inheritdoc />
        public override int GetHashCode() => (A.Index * 397) ^ B.Index;
    }

    /// <summary>
    /// Compares the contacts of each step with those of the step before and tells which pairs began to touch and which
    /// stopped, also because an entity was destroyed. Preallocate for the most contacts of a step.
    /// </summary>
    public sealed class ContactTracker : IDisposable
    {
        private static readonly ProfilerMarker Marker = new ProfilerMarker("Flint.Collision.Track");

        private NativeList<ContactPair> now;
        private NativeList<ContactPair> before;
        private NativeList<ContactPair> began;
        private NativeList<ContactPair> ended;
        private readonly int capacity;
        private int largest;

        /// <summary>Room for <paramref name="contactCapacity"/> contacts per step.</summary>
        public ContactTracker(int contactCapacity)
        {
            if (contactCapacity < 0) throw new ArgumentOutOfRangeException(nameof(contactCapacity));
            capacity = Math.Max(contactCapacity, 1);
            now = new NativeList<ContactPair>(capacity, Allocator.Persistent);
            before = new NativeList<ContactPair>(capacity, Allocator.Persistent);
            began = new NativeList<ContactPair>(capacity, Allocator.Persistent);
            ended = new NativeList<ContactPair>(capacity, Allocator.Persistent);
        }

        /// <summary>Pairs that began to touch in the latest update.</summary>
        public int BeganCount => began.IsCreated ? began.Length : 0;
        /// <summary>Pairs that stopped touching in the latest update.</summary>
        public int EndedCount => ended.IsCreated ? ended.Length : 0;
        /// <summary>Whether a step ever had more contacts than were preallocated for: one if so.</summary>
        public int GrowthCount => largest > capacity ? 1 : 0;

        /// <summary>A pair that began to touch, ordered by entity slots.</summary>
        public ContactPair Began(int index) => At(began, index);

        /// <summary>A pair that stopped touching.</summary>
        public ContactPair Ended(int index) => At(ended, index);

        /// <summary>Whether two entities touched in the latest update.</summary>
        public bool Touching(Entity a, Entity b)
        {
            if (!now.IsCreated) return false;
            var wanted = new ContactPair(a, b);
            int low = 0, high = now.Length - 1;
            while (low <= high)
            {
                var middle = (low + high) / 2;
                var order = now[middle].CompareTo(wanted);
                if (order == 0) return true;
                if (order < 0) low = middle + 1;
                else high = middle - 1;
            }

            return false;
        }

        /// <summary>Takes the contacts of a detection.</summary>
        public void Update(ContactList contacts)
        {
            if (!now.IsCreated) throw new ObjectDisposedException(nameof(ContactTracker));
            using (Marker.Auto())
            {
                (before, now) = (now, before);
                new TrackJob { Contacts = contacts, Now = now, Before = before, Began = began, Ended = ended }.Run();
                largest = Math.Max(largest, now.Length);
            }
        }

        /// <summary>Forgets every contact without reporting it as ended, as after a scene change.</summary>
        public void Clear()
        {
            if (!now.IsCreated) return;
            now.Clear();
            before.Clear();
            began.Clear();
            ended.Clear();
        }

        /// <inheritdoc />
        public void Dispose()
        {
            if (!now.IsCreated) return;
            now.Dispose();
            before.Dispose();
            began.Dispose();
            ended.Dispose();
        }

        private static ContactPair At(in NativeList<ContactPair> list, int index) =>
            list.IsCreated && (uint)index < (uint)list.Length ? list[index] : throw new ArgumentOutOfRangeException(nameof(index));

        [BurstCompile(CompileSynchronously = true)]
        private struct TrackJob : IJob
        {
            [NativeDisableContainerSafetyRestriction] public ContactList Contacts;
            public NativeList<ContactPair> Now;
            [ReadOnly] public NativeList<ContactPair> Before;
            public NativeList<ContactPair> Began;
            public NativeList<ContactPair> Ended;

            public void Execute()
            {
                Now.Clear();
                for (var i = 0; i < Contacts.Length; i++)
                {
                    var contact = Contacts[i];
                    Now.Add(new ContactPair(contact.A, contact.B));
                }

                Now.Sort();
                Began.Clear();
                Ended.Clear();
                // Both lists are sorted, so one pass finds what only one of them has.
                int n = 0, b = 0;
                while (n < Now.Length || b < Before.Length)
                {
                    var order = n == Now.Length ? 1 : b == Before.Length ? -1 : Now[n].CompareTo(Before[b]);
                    if (order < 0) Began.Add(Now[n++]);
                    else if (order > 0) Ended.Add(Before[b++]);
                    else
                    {
                        n++;
                        b++;
                    }
                }
            }
        }
    }
}
