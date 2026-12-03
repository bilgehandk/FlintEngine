using System;

namespace Flint.Core
{
    /// <summary>
    /// A node of a <see cref="UiScreen"/> as game code holds it: ask whether it was clicked, change its text or hide it.
    /// Keep the value; finding it again by name every frame is wasted work.
    /// </summary>
    public readonly struct UiElementRef
    {
        private readonly UiScreen screen;
        private readonly int index;

        internal UiElementRef(UiScreen screen, int index)
        {
            this.screen = screen;
            this.index = index;
        }

        /// <summary>Its position in the screen.</summary>
        public int Index => index;
        /// <summary>Its name.</summary>
        public string Name => Screen.NodeAt(index).Name;
        /// <summary>Whether a button was clicked in the latest frame.</summary>
        public bool Clicked => Screen.State(index).Clicked;
        /// <summary>Whether the player changed a toggle or slider in the latest frame.</summary>
        public bool Changed => Screen.State(index).Changed;
        /// <summary>Where it was in the latest frame, in world units.</summary>
        public Rect2D Rect => Screen.State(index).Rect;

        /// <summary>The value of a toggle (0 or 1) or slider; set values are kept within the bounds.</summary>
        public float Value
        {
            get => Screen.State(index).Value;
            set => Screen.SetValue(index, value);
        }

        /// <summary>Whether it and its children are shown.</summary>
        public bool Active
        {
            get => Screen.State(index).Active;
            set => Screen.State(index).Active = value;
        }

        /// <summary>Whether a button, toggle or slider can be used.</summary>
        public bool Interactable
        {
            get => Screen.State(index).Interactable;
            set => Screen.State(index).Interactable = value;
        }

        /// <summary>Tint of its picture or color of its text.</summary>
        public uint Color
        {
            get => Screen.State(index).Color;
            set => Screen.State(index).Color = value;
        }

        /// <summary>The text of a text node. Assign strings made ahead of time; use <see cref="SetNumber"/> for counters.</summary>
        public string Text
        {
            get => Screen.State(index).Text;
            set
            {
                ref var state = ref Screen.State(index);
                state.Text = value ?? string.Empty;
                state.Numbered = false;
            }
        }

        /// <summary>Shows a whole number in a text node without creating a string.</summary>
        public void SetNumber(long value)
        {
            ref var state = ref Screen.State(index);
            state.Number = value;
            state.Numbered = true;
        }

        private UiScreen Screen => screen ?? throw new InvalidOperationException("This reference points at no element.");
    }
}
