using UnityEngine.UIElements;

namespace Flint.Studio
{
    /// <summary>Short notes of what just happened, which go away by themselves or with a click.</summary>
    internal sealed class ToastStack : VisualElement
    {
        private const int Most = 3;
        private const long Stay = 4000;
        // Something that went wrong takes longer to read.
        private const long ErrorStay = 9000;

        public ToastStack()
        {
            AddToClassList("toasts");
            pickingMode = PickingMode.Ignore;
        }

        public void Show(string message, bool error)
        {
            // The same news again takes the place of its older note.
            for (var i = childCount - 1; i >= 0; i--)
                if (((Button)ElementAt(i)).text == message)
                    RemoveAt(i);

            var note = new Button { text = message, tooltip = "Click to dismiss" };
            note.clicked += note.RemoveFromHierarchy;
            note.AddToClassList("toast");
            note.EnableInClassList("toast-error", error);
            Add(note);
            while (childCount > Most) RemoveAt(0);
            note.schedule.Execute(note.RemoveFromHierarchy).StartingIn(error ? ErrorStay : Stay);
        }
    }
}
