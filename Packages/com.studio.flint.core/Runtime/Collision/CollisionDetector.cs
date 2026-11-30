using System;
using Unity.Burst;
using Unity.Collections;
using Unity.Collections.LowLevel.Unsafe;
using Unity.Jobs;
using Unity.Profiling;

namespace Flint.Core
{
    /// <summary>
    /// Finds all overlapping pairs of the entities that have a <see cref="Collider2D"/> and a <see cref="Position2D"/>.
    /// A uniform grid, rebuilt on every call, selects the candidates. Preallocate for the largest expected step: buffers
    /// grow when needed and every growth is counted.
    /// </summary>
    public sealed unsafe class CollisionDetector : IDisposable
    {
        private static readonly ProfilerMarker Marker = new ProfilerMarker("Flint.Collision.Detect");

        private CollisionState* state;

        /// <summary>
        /// Creates the buffers for <paramref name="bodyCapacity"/> bodies and <paramref name="contactCapacity"/> contacts.
        /// A <paramref name="cellSize"/> of zero derives the grid cell from the bodies of each step.
        /// </summary>
        public CollisionDetector(int bodyCapacity, int contactCapacity, float cellSize = 0)
        {
            if (bodyCapacity < 0) throw new ArgumentOutOfRangeException(nameof(bodyCapacity));
            if (contactCapacity < 0) throw new ArgumentOutOfRangeException(nameof(contactCapacity));
            if (!(cellSize >= 0) || float.IsInfinity(cellSize)) throw new ArgumentOutOfRangeException(nameof(cellSize));

            state = (CollisionState*)UnsafeUtility.Malloc(sizeof(CollisionState), UnsafeUtility.AlignOf<CollisionState>(), Allocator.Persistent);
            *state = new CollisionState(bodyCapacity, contactCapacity, cellSize);
        }

        /// <summary>Number of contacts found by the latest detection.</summary>
        public int Count => state == null ? 0 : state->Contacts.Length;

        /// <summary>Grid cell size of the latest detection.</summary>
        public float CellSize => state == null ? 0 : state->CellSize;

        /// <summary>How many times a buffer had to grow beyond its preallocation.</summary>
        public int GrowthCount => state == null ? 0 : state->Growths;

        /// <summary>
        /// One contact. Contacts are ordered by the store position of <see cref="Contact2D.A"/>, and the same
        /// world gives the same order.
        /// </summary>
        public Contact2D this[int index] => Contacts[index];

        /// <summary>The contacts, for systems and jobs.</summary>
        public ContactList Contacts =>
            state == null ? default : new ContactList(state->Contacts.Ptr, state->Contacts.Length);

        /// <summary>Replaces the contacts with those of the current positions.</summary>
        public void Detect(ComponentView<Collider2D> colliders, ComponentView<Position2D> positions)
        {
            if (state == null) throw new ObjectDisposedException(nameof(CollisionDetector));
            using (Marker.Auto())
                new DetectCollisionsJob { Colliders = colliders, Positions = positions, State = state }.Run();
        }

        /// <inheritdoc />
        public void Dispose()
        {
            if (state == null) return;
            state->Dispose();
            UnsafeUtility.Free(state, Allocator.Persistent);
            state = null;
        }
    }
}
