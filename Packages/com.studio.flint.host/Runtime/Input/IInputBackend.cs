using Unity.Mathematics;
using UnityEngine;

namespace Flint.Host
{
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
    }
}
