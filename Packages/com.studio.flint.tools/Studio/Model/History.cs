using System;
using System.Collections.Generic;

namespace Flint.Studio
{
    /// <summary>
    /// Undo, redo, gestures and the saved mark of a document whose states are immutable values with a text form.
    /// </summary>
    internal sealed class History<TState> where TState : class
    {
        private readonly Stack<Step> undo = new Stack<Step>();
        private readonly Stack<Step> redo = new Stack<Step>();
        private readonly Action changed;
        private Step? gesture;
        private string saved;

        private readonly struct Step
        {
            public readonly string Name;
            public readonly TState State;
            public readonly string Text;

            public Step(string name, TState state, string text)
            {
                Name = name;
                State = state;
                Text = text;
            }
        }

        public History(TState state, string text, Action changed)
        {
            State = state;
            Text = saved = text;
            this.changed = changed;
        }

        public TState State { get; private set; }
        public string Text { get; private set; }
        /// <summary>Number of steps that can be undone.</summary>
        public int Depth => undo.Count;
        public bool CanRedo => redo.Count > 0;
        public string UndoName => undo.Count > 0 ? undo.Peek().Name : null;
        public string RedoName => redo.Count > 0 ? redo.Peek().Name : null;
        public bool IsDirty => Text != saved;

        /// <summary>Changes the state as part of the step made last: undoing takes both back.</summary>
        public void Amend(TState state, string text)
        {
            State = state;
            Text = text;
            redo.Clear();
            changed();
        }

        public void MarkSaved() => saved = Text;
        public void SetSaved(string text) => saved = text;

        /// <summary>Moves to a new state; the caller has made sure it differs.</summary>
        public void Apply(string name, TState state, string text)
        {
            if (gesture == null)
            {
                undo.Push(new Step(name, State, Text));
                redo.Clear();
            }

            State = state;
            Text = text;
            changed();
        }

        public IDisposable Gesture(string name)
        {
            if (gesture != null) throw new InvalidOperationException("A gesture is already in progress.");
            gesture = new Step(name, State, Text);
            return new End(this);
        }

        public void Undo() => Travel(undo, redo);
        public void Redo() => Travel(redo, undo);

        private void Travel(Stack<Step> from, Stack<Step> to)
        {
            if (gesture != null) throw new InvalidOperationException("Finish the gesture first.");
            if (from.Count == 0) return;
            var step = from.Pop();
            to.Push(new Step(step.Name, State, Text));
            State = step.State;
            Text = step.Text;
            changed();
        }

        private void EndGesture()
        {
            if (gesture == null) return;
            var start = gesture.Value;
            gesture = null;
            if (start.Text == Text) return;
            undo.Push(start);
            redo.Clear();
            changed();
        }

        private sealed class End : IDisposable
        {
            private History<TState> history;

            public End(History<TState> history) => this.history = history;

            public void Dispose()
            {
                history?.EndGesture();
                history = null;
            }
        }
    }
}
