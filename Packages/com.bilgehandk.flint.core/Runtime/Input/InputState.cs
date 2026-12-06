using System;
using Unity.Mathematics;

namespace Flint.Core
{
    /// <summary>Logical buttons. The platform layer decides which physical keys, pads or touches press them.</summary>
    public enum InputButton
    {
        /// <summary>Move up.</summary>
        Up,
        /// <summary>Move down.</summary>
        Down,
        /// <summary>Move left.</summary>
        Left,
        /// <summary>Move right.</summary>
        Right,
        /// <summary>Main action.</summary>
        Primary,
        /// <summary>Second action.</summary>
        Secondary,
        /// <summary>Third action.</summary>
        Tertiary,
        /// <summary>Fourth action.</summary>
        Quaternary,
        /// <summary>Start or pause.</summary>
        Start,
        /// <summary>Back or cancel.</summary>
        Back,
        /// <summary>Primary pointer: left mouse button or first finger.</summary>
        Pointer,
    }

    /// <summary>
    /// What an input source observed during one frame. Masks hold one bit per <see cref="InputButton"/>.
    /// </summary>
    public struct RawInput
    {
        /// <summary>Buttons down at the time of the poll.</summary>
        public ulong Held;
        /// <summary>Buttons the platform saw go down since the last poll, even if they are up again.</summary>
        public ulong Pressed;
        /// <summary>Buttons the platform saw go up since the last poll.</summary>
        public ulong Released;
        /// <summary>Analog movement, each axis nominally in [-1, 1].</summary>
        public float2 Axis;
        /// <summary>Pointer position in normalized screen space: (0,0) bottom left, (1,1) top right.</summary>
        public float2 Pointer;
        /// <summary>How far the mouse wheel or trackpad scrolled since the last poll, in notches; y is positive upwards.</summary>
        public float2 Scroll;
        /// <summary>What was typed since the last poll; sources only report it while an app edits text.</summary>
        public TypedText Typed;

        /// <summary>The mask bit of a button.</summary>
        public static ulong Bit(InputButton button) => 1UL << (int)button;
    }

    /// <summary>
    /// The input one consumer sees: either one fixed step or one rendered frame.
    /// It is plain data, so recording it per step is enough to replay a simulation.
    /// </summary>
    public struct InputState
    {
        /// <summary>Buttons currently down.</summary>
        public ulong Held;
        /// <summary>Buttons that went down since the previous consumer saw input.</summary>
        public ulong Pressed;
        /// <summary>Buttons that went up since the previous consumer saw input.</summary>
        public ulong Released;
        /// <summary>Movement from buttons and analog axes, length at most one.</summary>
        public float2 Move;
        /// <summary>Pointer in normalized screen space.</summary>
        public float2 Pointer;
        /// <summary>Pointer in world space, as seen through the camera of the last rendered frame.</summary>
        public float2 PointerWorld;
        /// <summary>How far the wheel scrolled since the previous consumer saw input, in notches; y is positive upwards.</summary>
        public float2 Scroll;
        /// <summary>What was typed since the previous consumer saw input.</summary>
        public TypedText Typed;

        /// <summary>Whether the button is down.</summary>
        public bool IsHeld(InputButton button) => (Held & RawInput.Bit(button)) != 0;
        /// <summary>Whether the button went down.</summary>
        public bool WasPressed(InputButton button) => (Pressed & RawInput.Bit(button)) != 0;
        /// <summary>Whether the button went up.</summary>
        public bool WasReleased(InputButton button) => (Released & RawInput.Bit(button)) != 0;
        /// <summary>Whether the action of an <see cref="InputMap"/> is down.</summary>
        public bool IsHeld(InputActionId action) => (Held & action.Mask) != 0;
        /// <summary>Whether the action went down.</summary>
        public bool WasPressed(InputActionId action) => (Pressed & action.Mask) != 0;
        /// <summary>Whether the action went up.</summary>
        public bool WasReleased(InputActionId action) => (Released & action.Mask) != 0;
    }
}
