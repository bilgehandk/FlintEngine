using UnityEditor;
using UnityEngine;

namespace Flint.Studio.Tests
{
    /// <summary>The mouse state that window tests start from.</summary>
    internal static class TestPointer
    {
        // UI Toolkit keeps which buttons are down for the whole editor. A press whose release it never saw, from an
        // earlier window or from the machine's own mouse, turns the next synthetic press into a mere movement.
        public static void ReleaseButtons(EditorWindow window)
        {
            for (var button = 0; button < 3; button++)
                window.SendEvent(new Event { type = EventType.MouseUp, mousePosition = Vector2.one, button = button, clickCount = 1 });
        }
    }
}
