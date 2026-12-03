using Unity.Mathematics;

namespace Flint.Core
{
    /// <summary>
    /// Bridges frame-rate input polling and the fixed timestep: button edges, wheel movement and typing are kept until a step consumes them,
    /// so a tap is never lost in a frame without steps and never repeated in a frame with several.
    /// A mutable value type: keep one instance in a field.
    /// </summary>
    public struct InputLatch
    {
        private InputState latest;
        private ulong pendingPressed;
        private ulong pendingReleased;
        private float2 pendingScroll;
        private TypedText pendingTyped;

        /// <summary>
        /// Adds the observations of one frame and returns the state that frame sees.
        /// A press only counts while the button was up, a release only when it ends up, so several keys on one button
        /// behave like one. Non-finite analog values are ignored.
        /// </summary>
        public InputState Sample(in RawInput raw)
        {
            var before = latest.Held;
            latest.Pressed = (raw.Held | raw.Pressed) & ~before;
            latest.Released = (before | raw.Released) & ~raw.Held;
            latest.Held = raw.Held;
            latest.Scroll = math.all(math.isfinite(raw.Scroll)) ? raw.Scroll : float2.zero;
            pendingScroll += latest.Scroll;
            latest.Typed = raw.Typed;
            pendingTyped.Append(raw.Typed);
            pendingPressed |= latest.Pressed;
            pendingReleased |= latest.Released;

            var buttons = new float2(
                Axis(raw.Held, InputButton.Right, InputButton.Left),
                Axis(raw.Held, InputButton.Up, InputButton.Down));
            var move = buttons + (math.all(math.isfinite(raw.Axis)) ? raw.Axis : float2.zero);
            var length = math.length(move);
            latest.Move = length > 1 ? move / length : move;

            if (math.all(math.isfinite(raw.Pointer))) latest.Pointer = raw.Pointer;
            return latest;
        }

        /// <summary>Returns the state one fixed step sees and clears the pending edges.</summary>
        public InputState Consume()
        {
            var step = latest;
            step.Pressed = pendingPressed;
            step.Released = pendingReleased;
            step.Scroll = pendingScroll;
            step.Typed = pendingTyped;
            DiscardEdges();
            return step;
        }

        /// <summary>Drops pending edges, wheel movement and typing, for example while the simulation is paused. Held buttons stay held.</summary>
        public void DiscardEdges()
        {
            pendingPressed = 0;
            pendingReleased = 0;
            pendingScroll = 0;
            pendingTyped = default;
        }

        private static float Axis(ulong held, InputButton positive, InputButton negative) =>
            ((held & RawInput.Bit(positive)) != 0 ? 1f : 0f) - ((held & RawInput.Bit(negative)) != 0 ? 1f : 0f);
    }
}
