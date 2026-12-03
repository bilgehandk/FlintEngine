using System;

namespace Flint.Core
{
    /// <summary>
    /// The states a turn based game went through, to take moves back. A state is plain data, so a copy of it is the
    /// whole position and nothing the game does later can change what was stored.
    /// </summary>
    public sealed class UndoHistory<T> where T : unmanaged
    {
        private readonly T[] states;
        private int newest;

        /// <summary>Remembers up to <paramref name="capacity"/> states; after that the oldest are forgotten.</summary>
        public UndoHistory(int capacity)
        {
            if (capacity < 1) throw new ArgumentOutOfRangeException(nameof(capacity));
            states = new T[capacity];
        }

        /// <summary>How many moves can be taken back.</summary>
        public int Count { get; private set; }

        /// <summary>Remembers the state as it is before a move.</summary>
        public void Push(in T state)
        {
            newest = (newest + 1) % states.Length;
            states[newest] = state;
            if (Count < states.Length) Count++;
        }

        /// <summary>Puts the newest remembered state into <paramref name="state"/>; false when there is none.</summary>
        public bool TryUndo(ref T state)
        {
            if (Count == 0) return false;
            state = states[newest];
            newest = (newest + states.Length - 1) % states.Length;
            Count--;
            return true;
        }

        /// <summary>Forgets everything, as when a turn is over for good.</summary>
        public void Clear() => Count = 0;
    }
}
