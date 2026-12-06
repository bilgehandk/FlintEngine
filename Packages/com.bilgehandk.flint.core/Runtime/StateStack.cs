using System;

namespace Flint.Core
{
    /// <summary>How a state change came about.</summary>
    public enum StateChangeKind
    {
        /// <summary>A state was put on top.</summary>
        Push,
        /// <summary>The top state was taken off.</summary>
        Pop,
        /// <summary>The top state was exchanged.</summary>
        Replace,
        /// <summary>The whole stack was replaced by one state.</summary>
        Reset,
    }

    /// <summary>One applied change of a <see cref="StateStack"/>.</summary>
    public readonly struct StateChange
    {
        /// <summary>What happened.</summary>
        public readonly StateChangeKind Kind;
        /// <summary>The state on top before, or zero.</summary>
        public readonly int From;
        /// <summary>The state on top now, or zero.</summary>
        public readonly int To;

        internal StateChange(StateChangeKind kind, int from, int to)
        {
            Kind = kind;
            From = from;
            To = to;
        }
    }

    /// <summary>
    /// The states a game is in, such as menu, playing and paused, as a small stack of positive numbers (an enum starting
    /// at one). Changes are asked for at any time and take effect when the game calls <see cref="Apply"/>, at one place
    /// of its step, so that a state never changes under the code that runs for it. Nothing is allocated after
    /// construction.
    /// </summary>
    public sealed class StateStack
    {
        private struct Request
        {
            public StateChangeKind Kind;
            public int State;
        }

        private readonly int[] states;
        private readonly Request[] requests;
        private int first;
        private int waiting;

        /// <summary>A stack of up to <paramref name="depth"/> states.</summary>
        public StateStack(int depth = 8)
        {
            if (depth < 1) throw new ArgumentOutOfRangeException(nameof(depth));
            states = new int[depth];
            requests = new Request[depth * 4];
        }

        /// <summary>Number of states on the stack.</summary>
        public int Depth { get; private set; }
        /// <summary>The state on top, or zero when there is none.</summary>
        public int Current => Depth > 0 ? states[Depth - 1] : 0;
        /// <summary>Requests that found no room: a full stack or too many waiting. A pop with nothing to pop is skipped, not counted.</summary>
        public int Dropped { get; private set; }

        /// <summary>Whether a state is anywhere on the stack.</summary>
        public bool Contains(int state)
        {
            for (var i = 0; i < Depth; i++)
                if (states[i] == state) return true;
            return false;
        }

        /// <summary>Asks to put a state on top of the current one.</summary>
        public void Push(int state) => Ask(StateChangeKind.Push, Valid(state));

        /// <summary>Asks to return to the state below.</summary>
        public void Pop() => Ask(StateChangeKind.Pop, 0);

        /// <summary>Asks to exchange the top state.</summary>
        public void Replace(int state) => Ask(StateChangeKind.Replace, Valid(state));

        /// <summary>Asks to leave every state and enter this one.</summary>
        public void Reset(int state) => Ask(StateChangeKind.Reset, Valid(state));

        /// <summary>
        /// Does the oldest waiting request and describes it. False when nothing is waiting. Call it in a loop and react to
        /// each change: leaving <see cref="StateChange.From"/>, entering <see cref="StateChange.To"/>.
        /// </summary>
        public bool Apply(out StateChange change)
        {
            while (waiting > 0)
            {
                var request = requests[first];
                first = (first + 1) % requests.Length;
                waiting--;
                var from = Current;
                if (request.Kind == StateChangeKind.Pop)
                {
                    if (Depth == 0) continue;
                    Depth--;
                }
                else if (request.Kind == StateChangeKind.Push)
                {
                    if (Depth == states.Length)
                    {
                        Dropped++;
                        continue;
                    }

                    states[Depth++] = request.State;
                }
                else
                {
                    if (request.Kind == StateChangeKind.Reset || Depth == 0) Depth = 1;
                    states[Depth - 1] = request.State;
                }

                change = new StateChange(request.Kind, from, Current);
                return true;
            }

            change = default;
            return false;
        }

        private static int Valid(int state) =>
            state > 0 ? state : throw new ArgumentOutOfRangeException(nameof(state), "States are positive numbers.");

        private void Ask(StateChangeKind kind, int state)
        {
            if (waiting == requests.Length)
            {
                Dropped++;
                return;
            }

            requests[(first + waiting) % requests.Length] = new Request { Kind = kind, State = state };
            waiting++;
        }
    }
}
