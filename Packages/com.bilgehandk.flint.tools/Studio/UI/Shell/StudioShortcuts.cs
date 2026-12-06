using UnityEngine;

namespace Flint.Studio
{
    /// <summary>
    /// The keys of the commands that the Unity editor binds through its shortcut manager, for where there is none.
    /// </summary>
    internal static class StudioShortcuts
    {
        /// <summary>The command of a key pressed with ⌘ (Ctrl on Windows), or null.</summary>
        public static string Command(KeyCode key, bool action, bool shift, bool alt)
        {
            if (!action) return null;
            if (alt) return shift ? null : key == KeyCode.P ? "Play" : key == KeyCode.S ? "Save all" : null;
            switch (key)
            {
                case KeyCode.S: return shift ? null : "Save";
                case KeyCode.F: return shift ? "Distraction free" : null;
                case KeyCode.W: return shift ? null : "Close scene";
                case KeyCode.Z: return shift ? "Redo" : "Undo";
                case KeyCode.Y: return shift ? null : "Redo";
                case KeyCode.N: return shift ? "Add entity" : null;
                case KeyCode.D: return shift ? null : "Duplicate";
                case KeyCode.C: return shift ? null : "Copy";
                case KeyCode.X: return shift ? null : "Cut";
                case KeyCode.V: return shift ? null : "Paste";
                case KeyCode.A: return shift ? null : "Select all entities";
                case KeyCode.K: return shift ? null : "Command palette";
                case KeyCode.Backspace: return shift ? null : "Delete";
                default: return null;
            }
        }
    }
}
