using System;
using System.Collections.Generic;
using UnityEngine.UIElements;

namespace Flint.Studio
{
    /// <summary>
    /// The fields of a properties panel, kept while the same thing stays selected: an edit updates the values in
    /// place instead of building new fields, so the player does not lose the field being typed in.
    /// </summary>
    internal sealed class PropertySheet
    {
        private readonly List<Action> readers = new List<Action>();
        private string key;

        /// <summary>Whether the fields shown belong to this key.</summary>
        public bool Shows(string wanted) => key != null && key == wanted;

        /// <summary>Starts a new set of fields for a key.</summary>
        public void Reset(string wanted)
        {
            key = wanted;
            readers.Clear();
        }

        /// <summary>Forgets the fields, so that the next request builds them again.</summary>
        public void Invalidate() => key = null;

        /// <summary>Shows what <paramref name="read"/> gives now and again after every <see cref="Refresh"/>.</summary>
        public TField Track<TField, TValue>(TField field, Func<TValue> read) where TField : BaseField<TValue>
        {
            field.SetValueWithoutNotify(read());
            readers.Add(() => field.SetValueWithoutNotify(read()));
            return field;
        }

        /// <summary>Runs something again after every <see cref="Refresh"/>, for what is not a field.</summary>
        public void Watch(Action update)
        {
            update();
            readers.Add(update);
        }

        /// <summary>Puts the current values into the fields, without announcing a change.</summary>
        public void Refresh()
        {
            foreach (var reader in readers) reader();
        }

        /// <summary>Makes the parts of a composite field take a value when it is entered, not at every key.</summary>
        public static void CommitOnEnter(VisualElement field)
        {
            field.Query<FloatField>().ForEach(part => part.isDelayed = true);
            field.Query<IntegerField>().ForEach(part => part.isDelayed = true);
        }
    }
}
