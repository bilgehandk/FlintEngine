using System;
using Unity.Mathematics;

namespace Flint.Core
{
    /// <summary>How an element of a <see cref="UiScreen"/> comes and goes.</summary>
    public enum UiTransition
    {
        /// <summary>Fades.</summary>
        Fade,
        /// <summary>Grows from a little smaller while fading in.</summary>
        Pop,
        /// <summary>Slides in from beyond the left edge of the screen, and leaves that way.</summary>
        SlideFromLeft,
        /// <summary>The same on the right.</summary>
        SlideFromRight,
        /// <summary>The same at the top.</summary>
        SlideFromTop,
        /// <summary>The same at the bottom.</summary>
        SlideFromBottom,
    }

    /// <content>Elements coming and going: what they and their children draw is moved after it is laid out.</content>
    public sealed partial class UiScreen
    {
        // How small a popping element starts.
        private const float PopStart = 0.6f;

        private struct Moving
        {
            public int Node;
            public int FirstSprite;
        }

        // The transitions of the nodes being drawn, outermost first.
        private readonly Moving[] moving;
        private int movingCount;

        internal void Transit(int index, bool show, UiTransition how, float seconds)
        {
            if ((uint)how > (uint)UiTransition.SlideFromBottom) throw new ArgumentOutOfRangeException(nameof(how));
            if (!(seconds >= 0)) throw new ArgumentOutOfRangeException(nameof(seconds));
            ref var state = ref states[index];
            var running = state.Rate != 0;
            // Already there.
            if (!running && state.Active == show) return;
            if (seconds == 0)
            {
                state.Active = show;
                state.Rate = 0;
                return;
            }

            if (!running) state.Visible = show ? 0 : 1;
            state.Active = true;
            state.Transition = how;
            state.Rate = (show ? 1 : -1) / seconds;
        }

        // False when the node has just gone.
        private bool Advance(Ui ui, int index, float step)
        {
            ref var state = ref states[index];
            state.Visible = math.saturate(state.Visible + state.Rate * math.max(step, 0));
            if (state.Rate > 0 ? state.Visible >= 1 : state.Visible <= 0)
            {
                var shown = state.Rate > 0;
                state.Rate = 0;
                state.Active = shown;
                return shown;
            }

            moving[movingCount++] = new Moving { Node = index, FirstSprite = ui.Stream.Count };
            ui.Inert++;
            return true;
        }

        // Moves what the innermost transition drew; its subtree is complete.
        private void Settle(Ui ui)
        {
            var entry = moving[--movingCount];
            ui.Inert--;
            ref readonly var state = ref states[entry.Node];
            var rect = state.Rect;
            var view = ui.View;
            // Fast at first and gentle on arrival; leaving, the other way round.
            var away = 1 - state.Visible;
            var shown = 1 - away * away;
            var scale = 1f;
            var alpha = 1f;
            var offset = float2.zero;
            switch (state.Transition)
            {
                case UiTransition.Fade:
                    alpha = shown;
                    break;
                case UiTransition.Pop:
                    alpha = shown;
                    scale = math.lerp(PopStart, 1, shown);
                    break;
                case UiTransition.SlideFromLeft:
                    offset.x = (view.Min.x - rect.Max.x) * (1 - shown);
                    break;
                case UiTransition.SlideFromRight:
                    offset.x = (view.Max.x - rect.Min.x) * (1 - shown);
                    break;
                case UiTransition.SlideFromTop:
                    offset.y = (view.Max.y - rect.Min.y) * (1 - shown);
                    break;
                default:
                    offset.y = (view.Min.y - rect.Max.y) * (1 - shown);
                    break;
            }

            ui.Stream.Move(entry.FirstSprite, (rect.Min + rect.Max) * 0.5f, scale, offset, alpha);
        }
    }
}
