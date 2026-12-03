using Unity.Mathematics;
using UnityEngine;

namespace Flint.Host
{
    /// <summary>What a phone's keyboard is doing.</summary>
    public enum ScreenKeyboardState
    {
        /// <summary>The player is typing.</summary>
        Open,
        /// <summary>The player confirmed, or the keyboard went away.</summary>
        Done,
        /// <summary>The player gave up.</summary>
        Canceled,
    }

    /// <summary>The few platform input calls <see cref="UnityInputSource"/> needs; a seam for tests.</summary>
    public interface IInputBackend
    {
        /// <summary>Whether the application has input focus.</summary>
        bool HasFocus { get; }
        /// <summary>Screen size in pixels.</summary>
        int2 ScreenSize { get; }
        /// <summary>Whether a key or pad button is down.</summary>
        bool GetKey(KeyCode key);
        /// <summary>Whether it went down this frame.</summary>
        bool GetKeyDown(KeyCode key);
        /// <summary>Whether it went up this frame.</summary>
        bool GetKeyUp(KeyCode key);
        /// <summary>Unsmoothed value of a named axis.</summary>
        float GetAxis(string name);
        /// <summary>Number of touches this frame.</summary>
        int TouchCount { get; }
        /// <summary>One touch.</summary>
        Touch GetTouch(int index);
        /// <summary>Whether there is a mouse.</summary>
        bool HasMouse { get; }
        /// <summary>Mouse position in screen pixels.</summary>
        float2 MousePosition { get; }
        /// <summary>Whether the left mouse button is down.</summary>
        bool MouseHeld { get; }
        /// <summary>Whether it went down this frame.</summary>
        bool MouseDown { get; }
        /// <summary>Whether it went up this frame.</summary>
        bool MouseUp { get; }
        /// <summary>How far the wheel scrolled this frame, in notches; y is positive upwards.</summary>
        float2 MouseScroll { get; }
        /// <summary>The characters typed this frame on a physical keyboard, '\b' for Backspace included.</summary>
        string TypedCharacters { get; }
        /// <summary>Whether text is typed on a keyboard the platform shows on screen.</summary>
        bool HasScreenKeyboard { get; }
        /// <summary>Shows the screen keyboard, starting from a text of at most <paramref name="limit"/> characters.</summary>
        void OpenScreenKeyboard(string text, int limit);
        /// <summary>Takes the screen keyboard away.</summary>
        void CloseScreenKeyboard();
        /// <summary>The state of the open screen keyboard and the whole text in it.</summary>
        ScreenKeyboardState ReadScreenKeyboard(out string text);
    }
}
