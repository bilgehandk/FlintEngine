using Unity.Mathematics;
using UnityEngine;

namespace Flint.Host
{
    /// <summary>Unity's built-in Input Manager. None of these calls allocates; <c>Input.touches</c> would.</summary>
    public sealed class UnityInputBackend : IInputBackend
    {
        /// <summary>What to do in a project that has the Input Manager switched off.</summary>
        public const string Switched = "Flint reads Unity's Input Manager, which this project has switched off: set "
            + "Edit > Project Settings > Player > Active Input Handling to Both, and let the editor restart.";

        /// <inheritdoc />
        public bool HasFocus => Application.isFocused;
        /// <inheritdoc />
        public int2 ScreenSize => new int2(Screen.width, Screen.height);
        /// <inheritdoc />
        public bool GetKey(KeyCode key) => Input.GetKey(key);
        /// <inheritdoc />
        public bool GetKeyDown(KeyCode key) => Input.GetKeyDown(key);
        /// <inheritdoc />
        public bool GetKeyUp(KeyCode key) => Input.GetKeyUp(key);
        /// <inheritdoc />
        public float GetAxis(string name) => Input.GetAxisRaw(name);
        /// <inheritdoc />
        public int TouchCount => Input.touchCount;
        /// <inheritdoc />
        public Touch GetTouch(int index) => Input.GetTouch(index);
        /// <inheritdoc />
        public bool HasMouse => Input.mousePresent;
        /// <inheritdoc />
        public float2 MousePosition => new float2(Input.mousePosition.x, Input.mousePosition.y);
        /// <inheritdoc />
        public bool MouseHeld => Input.GetMouseButton(0);
        /// <inheritdoc />
        public bool MouseDown => Input.GetMouseButtonDown(0);
        /// <inheritdoc />
        public bool MouseUp => Input.GetMouseButtonUp(0);
        /// <inheritdoc />
        public float2 MouseScroll => new float2(Input.mouseScrollDelta.x, Input.mouseScrollDelta.y);
        /// <inheritdoc />
        public string TypedCharacters => Input.inputString;
        /// <inheritdoc />
        public bool HasScreenKeyboard => TouchScreenKeyboard.isSupported;

        private TouchScreenKeyboard keyboard;

        /// <inheritdoc />
        public void OpenScreenKeyboard(string text, int limit)
        {
            keyboard = TouchScreenKeyboard.Open(text, TouchScreenKeyboardType.Default, false, false, false, false, string.Empty, limit);
        }

        /// <inheritdoc />
        public void CloseScreenKeyboard()
        {
            if (keyboard != null) keyboard.active = false;
            keyboard = null;
        }

        /// <inheritdoc />
        public ScreenKeyboardState ReadScreenKeyboard(out string text)
        {
            text = keyboard?.text;
            if (keyboard == null) return ScreenKeyboardState.Done;
            switch (keyboard.status)
            {
                case TouchScreenKeyboard.Status.Visible: return ScreenKeyboardState.Open;
                case TouchScreenKeyboard.Status.Canceled: return ScreenKeyboardState.Canceled;
                default: return ScreenKeyboardState.Done;
            }
        }
    }
}
