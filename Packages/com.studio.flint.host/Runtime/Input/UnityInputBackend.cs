using Unity.Mathematics;
using UnityEngine;

namespace Flint.Host
{
    /// <summary>Unity's built-in Input Manager. None of these calls allocates; <c>Input.touches</c> would.</summary>
    public sealed class UnityInputBackend : IInputBackend
    {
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
    }
}
