using Unity.Mathematics;

namespace Flint.Core
{
    /// <summary>What a finger or the mouse did.</summary>
    public enum GestureKind
    {
        /// <summary>A short touch without movement.</summary>
        Tap,
        /// <summary>A touch held still.</summary>
        LongPress,
        /// <summary>Movement while touching.</summary>
        Drag,
        /// <summary>A quick movement ending in a release.</summary>
        Swipe,
    }

    /// <summary>The main direction of a swipe.</summary>
    public enum SwipeDirection
    {
        /// <summary>Not a swipe.</summary>
        None,
        /// <summary>Upwards.</summary>
        Up,
        /// <summary>Downwards.</summary>
        Down,
        /// <summary>To the left.</summary>
        Left,
        /// <summary>To the right.</summary>
        Right,
    }

    /// <summary>One recognized gesture. Distances are in screen heights.</summary>
    public struct Gesture
    {
        /// <summary>What it was.</summary>
        public GestureKind Kind;
        /// <summary>Where the pointer is, with x also in screen heights.</summary>
        public float2 Position;
        /// <summary>For a drag the movement since the last report, for a swipe the whole movement.</summary>
        public float2 Delta;
        /// <summary>Direction of a swipe.</summary>
        public SwipeDirection Swipe;
    }

    /// <summary>
    /// Recognizes taps, long presses, drags and swipes from the pointer. Feed it every fixed step: it depends only on
    /// the input, so replays recognize the same gestures. Keep one instance and pass it by reference.
    /// </summary>
    public struct GestureRecognizer
    {
        private const float StillDistance = 0.03f;
        private const float SwipeDistance = 0.08f;
        private const float TapSeconds = 0.3f;
        private const float SwipeSeconds = 0.6f;
        private const float LongPressSeconds = 0.5f;

        private bool touching;
        private bool moved;
        private bool held;
        private float2 start;
        private float2 last;
        private float seconds;

        /// <summary>
        /// Looks at one step of input; <paramref name="aspect"/> is the screen's width divided by its height. At most one
        /// gesture is reported per step.
        /// </summary>
        public bool Update(in InputState input, float deltaTime, float aspect, out Gesture gesture)
        {
            var position = input.Pointer * new float2(aspect, 1);
            gesture = new Gesture { Position = position };
            if (input.WasPressed(InputButton.Pointer))
            {
                touching = true;
                moved = held = false;
                start = last = position;
                seconds = 0;
            }

            if (!touching) return false;
            if (input.WasReleased(InputButton.Pointer)) return Release(position, ref gesture);
            if (!input.IsHeld(InputButton.Pointer))
            {
                touching = false;
                return false;
            }

            seconds += deltaTime;
            if (!moved && math.distance(position, start) > StillDistance)
            {
                moved = true;
                return Report(ref gesture, GestureKind.Drag, position - start, position);
            }

            if (moved) return math.any(position != last) && Report(ref gesture, GestureKind.Drag, position - last, position);
            if (held || seconds < LongPressSeconds) return false;
            held = true;
            gesture.Kind = GestureKind.LongPress;
            return true;
        }

        private bool Release(float2 position, ref Gesture gesture)
        {
            touching = false;
            if (held) return false;
            var delta = position - start;
            var distance = math.length(delta);
            if (!moved && distance <= StillDistance && seconds <= TapSeconds)
            {
                gesture.Kind = GestureKind.Tap;
                return true;
            }

            if (distance < SwipeDistance || seconds > SwipeSeconds) return false;
            gesture.Kind = GestureKind.Swipe;
            gesture.Delta = delta;
            gesture.Swipe = math.abs(delta.x) >= math.abs(delta.y)
                ? delta.x > 0 ? SwipeDirection.Right : SwipeDirection.Left
                : delta.y > 0 ? SwipeDirection.Up : SwipeDirection.Down;
            return true;
        }

        private bool Report(ref Gesture gesture, GestureKind kind, float2 delta, float2 position)
        {
            last = position;
            gesture.Kind = kind;
            gesture.Delta = delta;
            return true;
        }
    }
}
