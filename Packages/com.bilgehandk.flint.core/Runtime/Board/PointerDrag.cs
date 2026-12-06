using System;
using Unity.Mathematics;

namespace Flint.Core
{
    /// <summary>How a hold on an item ended.</summary>
    public enum DragOutcome
    {
        /// <summary>Nothing ended in this step.</summary>
        None,
        /// <summary>The item was pressed and let go where it was.</summary>
        Tapped,
        /// <summary>The item was dragged and let go on a target.</summary>
        Dropped,
        /// <summary>The drag ended beside every target, or the item or the pointer went away.</summary>
        Cancelled,
    }

    /// <summary>What <see cref="PointerDrag.End"/> found.</summary>
    public struct DragResult
    {
        /// <summary>How a hold ended.</summary>
        public DragOutcome Outcome;
        /// <summary>The item whose hold ended, or -1.</summary>
        public int Item;
        /// <summary>The target it was dropped on, or -1.</summary>
        public int Target;
    }

    /// <summary>
    /// Picking things up with the pointer and dropping them on other things, in world units. Every step call
    /// <see cref="Begin"/>, declare with <see cref="Source"/> what can be picked up and with <see cref="Target"/> where
    /// it can go, and read <see cref="End"/>. What is declared later lies on top. Nothing is registered, so there is
    /// nothing to keep in step with the game.
    /// </summary>
    public sealed class PointerDrag
    {
        private readonly float threshold;
        private InputState input;
        private float2 pressedAt;
        // From the pointer to the middle of the item, as it was picked up.
        private float2 grip;
        private int picked;
        private float2 pickedCenter;
        private bool seen;
        private int under;

        /// <summary>A press that moves less than <paramref name="threshold"/> world units stays a tap.</summary>
        public PointerDrag(float threshold = 0.25f)
        {
            if (!(threshold >= 0)) throw new ArgumentOutOfRangeException(nameof(threshold));
            this.threshold = threshold;
            Cancel();
        }

        /// <summary>The item that is pressed or dragged, or -1.</summary>
        public int Item { get; private set; }
        /// <summary>Whether the item has moved far enough to be dragged.</summary>
        public bool IsDragging { get; private set; }
        /// <summary>The target under a dragged item's pointer, or -1.</summary>
        public int Over { get; private set; }
        /// <summary>Where the middle of the held item belongs: it follows the pointer as it was picked up.</summary>
        public float2 Center { get; private set; }

        /// <summary>Starts the declarations of a step with its input; a behaviour passes <c>Input.State</c>.</summary>
        public void Begin(in InputState state)
        {
            input = state;
            picked = -1;
            under = -1;
            seen = false;
        }

        /// <summary>Something that can be picked up, with an id of zero or more.</summary>
        public void Source(int id, in Rect2D rect)
        {
            if (id < 0) throw new ArgumentOutOfRangeException(nameof(id));
            if (id == Item) seen = true;
            if (!rect.Contains(input.PointerWorld)) return;
            picked = id;
            pickedCenter = (rect.Min + rect.Max) * 0.5f;
        }

        /// <summary>Somewhere an item can be dropped, with an id of zero or more.</summary>
        public void Target(int id, in Rect2D rect)
        {
            if (id < 0) throw new ArgumentOutOfRangeException(nameof(id));
            if (rect.Contains(input.PointerWorld)) under = id;
        }

        /// <summary>Moves the drag along and reports a hold that ended.</summary>
        public DragResult End()
        {
            var pointer = input.PointerWorld;
            var pressed = input.WasPressed(InputButton.Pointer);
            if (Item < 0)
            {
                if (!pressed || picked < 0) return Result(DragOutcome.None, -1, -1);
                Item = picked;
                pressedAt = pointer;
                grip = pickedCenter - pointer;
                seen = true;
            }

            if (!seen) return Finish(DragOutcome.Cancelled, -1);
            Center = pointer + grip;
            if (!IsDragging) IsDragging = math.distance(pointer, pressedAt) > threshold;
            Over = IsDragging ? under : -1;
            if (input.WasReleased(InputButton.Pointer))
            {
                if (!IsDragging) return Finish(DragOutcome.Tapped, -1);
                return Over >= 0 ? Finish(DragOutcome.Dropped, Over) : Finish(DragOutcome.Cancelled, -1);
            }

            // A release that never arrived, as when the game was paused in between.
            if (!pressed && !input.IsHeld(InputButton.Pointer)) return Finish(DragOutcome.Cancelled, -1);
            return Result(DragOutcome.None, -1, -1);
        }

        /// <summary>Lets go of the item without a result.</summary>
        public void Cancel()
        {
            Item = -1;
            Over = -1;
            IsDragging = false;
        }

        private DragResult Finish(DragOutcome outcome, int target)
        {
            var item = Item;
            Cancel();
            return Result(outcome, item, target);
        }

        private static DragResult Result(DragOutcome outcome, int item, int target) =>
            new DragResult { Outcome = outcome, Item = item, Target = target };
    }
}
