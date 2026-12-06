using System;
using Unity.Mathematics;

namespace Flint.Core
{
    /// <summary>The direction a scrolled area moves in.</summary>
    public enum UiAxis
    {
        /// <summary>Up and down.</summary>
        Vertical,
        /// <summary>Left and right.</summary>
        Horizontal,
    }

    /// <summary>
    /// How far a scrolled area has moved, and how it is still moving. Keep one per area and pass it every frame.
    /// </summary>
    public struct ScrollState
    {
        /// <summary>How far the content has moved from its start, in interface units. May be set to jump.</summary>
        public float Offset;

        internal float Velocity;
        internal float Grab;
        internal float Last;
        internal bool Held;
        internal bool Dragging;
    }

    /// <summary>The rows of a list that are in view.</summary>
    public readonly struct ListRows
    {
        /// <summary>Creates the range.</summary>
        public ListRows(int first, int end)
        {
            First = first;
            End = end;
        }

        /// <summary>The first row in view.</summary>
        public int First { get; }
        /// <summary>One past the last row in view.</summary>
        public int End { get; }
    }

    /// <content>Scrolled areas and lists.</content>
    public sealed partial class Ui
    {
        // How far a finger travels before it scrolls instead of pressing, in interface units.
        private const float DragThreshold = 2;
        // Units a second below which a gliding area stands still, and the speed it keeps after one second.
        private const float RestSpeed = 2;
        private const float Glide = 0.135f;
        // Interface units one notch of the mouse wheel moves an area.
        private const float WheelStep = 6;

        private bool scrolling;
        private bool pressTaken;
        private int scrollId;
        private int scrollStart;
        private UiAxis scrollAxis;
        private Rect2D scrollRect;
        private Rect2D scrollContent;
        private float rowLength;
        private int revealId;
        private float revealBy;

        /// <summary>
        /// Starts an area whose content of <paramref name="length"/> units is moved through <paramref name="rect"/> by
        /// dragging, with a glide after a flick, or the mouse wheel; what is drawn until <see cref="EndScroll"/> is cut to the rectangle.
        /// Returns the rectangle of the whole content, in world units: place the widgets in it. <paramref name="step"/> is
        /// the seconds of this frame. Areas do not nest.
        /// </summary>
        public Rect2D BeginScroll(int id, in Rect2D rect, float length, ref ScrollState state, float step, UiAxis axis = UiAxis.Vertical)
        {
            RequireOpen();
            if (id == 0) throw new ArgumentOutOfRangeException(nameof(id), "Zero means no widget.");
            if (scrolling) throw new InvalidOperationException("Scrolled areas do not nest.");
            var inside = Track(rect);
            var vertical = axis == UiAxis.Vertical;
            var window = unit > 0 ? (vertical ? rect.Max.y - rect.Min.y : rect.Max.x - rect.Min.x) / unit : 0;
            var most = math.max(length - window, 0);
            if (revealId == id)
            {
                state.Offset += revealBy;
                state.Velocity = 0;
                revealId = 0;
            }

            // A sideways area follows a sideways wheel, and the ordinary one too, since most mice have no other.
            var notches = vertical || input.Scroll.x == 0 ? -input.Scroll.y : input.Scroll.x;
            if (inside && notches != 0)
            {
                state.Offset += notches * WheelStep;
                state.Velocity = 0;
            }

            // Pulling the content up or to the left moves further into it.
            var at = unit > 0 ? (vertical ? pointer.y : -pointer.x) / unit : 0;
            if (inside && input.WasPressed(InputButton.Pointer))
            {
                // A finger that catches a gliding area only stops it.
                pressTaken = state.Velocity != 0;
                if (pressTaken) active = id;
                state.Held = true;
                state.Dragging = pressTaken;
                state.Grab = state.Last = at;
                state.Velocity = 0;
            }

            var down = input.IsHeld(InputButton.Pointer);
            var released = input.WasReleased(InputButton.Pointer);
            if (state.Held && (down || released))
            {
                var moved = at - state.Last;
                if (!state.Dragging && math.abs(at - state.Grab) > DragThreshold)
                {
                    state.Dragging = true;
                    moved = at - state.Grab;
                }

                state.Last = at;
                if (state.Dragging && most > 0)
                {
                    active = id;
                    state.Offset += moved;
                    if (!released && step > 0) state.Velocity = math.lerp(state.Velocity, moved / step, 0.5f);
                }

                if (released) state.Held = state.Dragging = false;
            }
            else
            {
                state.Held = state.Dragging = false;
                state.Offset += state.Velocity * step;
                state.Velocity *= math.pow(Glide, step);
                if (math.abs(state.Velocity) < RestSpeed) state.Velocity = 0;
            }

            var clamped = math.clamp(state.Offset, 0, most);
            if (clamped != state.Offset) state.Velocity = 0;
            state.Offset = clamped;

            scrolling = true;
            scrollId = id;
            scrollAxis = axis;
            scrollRect = rect;
            scrollStart = stream.Count;
            var along = length * unit;
            var shift = state.Offset * unit;
            if (vertical)
            {
                var top = rect.Max.y + shift;
                scrollContent = new Rect2D(new float2(rect.Min.x, top - along), new float2(rect.Max.x, top));
            }
            else
            {
                var left = rect.Min.x - shift;
                scrollContent = new Rect2D(new float2(left, rect.Min.y), new float2(left + along, rect.Max.y));
            }

            return scrollContent;
        }

        /// <summary>Ends a scrolled area and cuts what was drawn in it to its rectangle.</summary>
        public void EndScroll()
        {
            RequireOpen();
            if (!scrolling) throw new InvalidOperationException("No scrolled area has begun.");
            stream.Clip(scrollStart, scrollRect, library.Table);
            scrolling = false;
            pressTaken = false;
        }

        /// <summary>
        /// A scrolled list of <paramref name="count"/> rows of the same height. Draw only the rows it returns, each in
        /// <see cref="Row"/>, then call <see cref="EndList"/>: a list of thousands costs what is in view.
        /// </summary>
        public ListRows BeginList(int id, in Rect2D rect, int count, float rowHeight, ref ScrollState state, float step)
        {
            if (count < 0) throw new ArgumentOutOfRangeException(nameof(count));
            if (!(rowHeight > 0)) throw new ArgumentOutOfRangeException(nameof(rowHeight));
            BeginScroll(id, rect, count * rowHeight, ref state, step);
            rowLength = rowHeight;
            var window = unit > 0 ? (rect.Max.y - rect.Min.y) / unit : 0;
            var first = (int)math.floor(state.Offset / rowHeight);
            var end = (int)math.ceil((state.Offset + window) / rowHeight - 1e-4f);
            // While the keys are in use one row beyond each edge is drawn too, unseen, so that they can step onto it.
            if (focusVisible)
            {
                first--;
                end++;
            }

            return new ListRows(math.clamp(first, 0, count), math.clamp(end, 0, count));
        }

        /// <summary>The rectangle of a row of the open list.</summary>
        public Rect2D Row(int index)
        {
            RequireOpen();
            if (!scrolling) throw new InvalidOperationException("No list has begun.");
            var top = scrollContent.Max.y - index * rowLength * unit;
            return new Rect2D(new float2(scrollContent.Min.x, top - rowLength * unit), new float2(scrollContent.Max.x, top));
        }

        /// <summary>Ends a list.</summary>
        public void EndList() => EndScroll();

        // A widget the keys have reached is brought into view on the next frame.
        private void Reveal(in Rect2D rect)
        {
            if (!scrolling || !(unit > 0)) return;
            float past;
            if (scrollAxis == UiAxis.Vertical)
                past = rect.Min.y < scrollRect.Min.y ? scrollRect.Min.y - rect.Min.y
                    : rect.Max.y > scrollRect.Max.y ? scrollRect.Max.y - rect.Max.y : 0;
            else
                past = rect.Max.x > scrollRect.Max.x ? rect.Max.x - scrollRect.Max.x
                    : rect.Min.x < scrollRect.Min.x ? rect.Min.x - scrollRect.Min.x : 0;
            if (past == 0) return;
            revealId = scrollId;
            revealBy = past / unit;
        }
    }
}
