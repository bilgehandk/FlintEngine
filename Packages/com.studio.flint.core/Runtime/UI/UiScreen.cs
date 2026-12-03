using System;
using System.Collections.Generic;
using Unity.Mathematics;

namespace Flint.Core
{
    /// <summary>
    /// A screen of interface designed ahead of time as a tree, with the rectangles, layout groups and widgets of Unity's
    /// UI; usually baked from a Canvas in the editor. <see cref="Draw"/> places and draws it through a <see cref="Ui"/>
    /// every frame; game code talks to its nodes through <see cref="UiElementRef"/>. Drawing allocates nothing.
    /// </summary>
    public sealed partial class UiScreen
    {
        internal struct NodeState
        {
            public bool Active;
            public bool Interactable;
            public bool Clicked;
            public bool Changed;
            public bool Numbered;
            public float Value;
            public long Number;
            public uint Color;
            public uint Tint;
            public string Text;
            public Rect2D Rect;
            public ScrollState Scroll;
            // A transition runs while Rate is not zero; Visible goes from 0, gone, to 1, there.
            public UiTransition Transition;
            public float Visible;
            public float Rate;
            // The game assigned the text, so translating leaves it alone.
            public bool Written;
        }

        private readonly UiNode[] nodes;
        private readonly NodeState[] states;
        private readonly UiElementRef[] elements;
        // One past the last descendant of every node.
        private readonly int[] ends;
        private readonly SpriteId[] sprites;
        private readonly NineSlice[] slices;
        // The scroll area whose content a node is, or -1.
        private readonly int[] scrolledBy;
        private SpriteLibrary bound;

        /// <summary>
        /// Creates a screen. Nodes are in tree order: every node comes after its parent and before its parent's next
        /// sibling. Throws <see cref="ArgumentException"/> for a screen that cannot be drawn.
        /// </summary>
        public UiScreen(IReadOnlyList<UiNode> nodes, UiScaler scaler)
        {
            if (nodes == null) throw new ArgumentNullException(nameof(nodes));
            if (!(scaler.Mode == UiScaleMode.ConstantPixelSize ? scaler.ConstantFactor > 0 : math.all(scaler.Reference > 0)))
                throw new ArgumentException("The scaler needs a positive factor or reference resolution.");
            Scaler = scaler;
            this.nodes = new UiNode[nodes.Count];
            states = new NodeState[nodes.Count];
            elements = new UiElementRef[nodes.Count];
            for (var i = 0; i < nodes.Count; i++) elements[i] = new UiElementRef(this, i);
            ends = new int[nodes.Count];
            sprites = new SpriteId[nodes.Count];
            slices = new NineSlice[nodes.Count];
            scrolledBy = new int[nodes.Count];
            var open = new List<int>();
            for (var i = 0; i < nodes.Count; i++)
            {
                var node = nodes[i];
                Check(node, i, nodes.Count);
                node.Text ??= string.Empty;
                this.nodes[i] = node;
                scrolledBy[i] = -1;
                // Whatever is not an ancestor of this node has all its descendants already.
                while (open.Count > 0 && open[open.Count - 1] != node.Parent)
                {
                    ends[open[open.Count - 1]] = i;
                    open.RemoveAt(open.Count - 1);
                }

                if (node.Parent >= 0 && open.Count == 0)
                    throw new ArgumentException($"'{node.Name}' does not follow its parent: nodes must be in tree order.");
                open.Add(i);
            }

            foreach (var i in open) ends[i] = nodes.Count;
            for (var i = 0; i < nodes.Count; i++)
            {
                var node = this.nodes[i];
                if (node.Kind != UiNodeKind.Scroll) continue;
                if (node.Mark <= i || node.Mark >= ends[i])
                    throw new ArgumentException($"The content of the scroll area '{node.Name}' must be one of its descendants.");
                for (var inner = node.Mark; inner < ends[node.Mark]; inner++)
                    if (this.nodes[inner].Kind == UiNodeKind.Scroll)
                        throw new ArgumentException($"'{this.nodes[inner].Name}': scroll areas do not nest.");
                scrolledBy[node.Mark] = i;
            }

            totals = new Totals[nodes.Count];
            moving = new Moving[nodes.Count];
            textKeys = new string[nodes.Count];
            for (var i = 0; i < nodes.Count; i++)
            {
                var text = this.nodes[i].Text;
                if (text.Length > 1 && text[0] == '@') textKeys[i] = text.Substring(1);
            }

            Reset();
        }

        /// <summary>How the screen grows with the display.</summary>
        public UiScaler Scaler { get; }

        /// <summary>Number of nodes.</summary>
        public int Count => nodes.Length;

        /// <summary>The nodes as designed.</summary>
        public UiNode NodeAt(int index) => nodes[index];

        /// <summary>
        /// The position of a node: a path of names from a root, such as <c>Menu/Play</c>, or a name alone, which finds the
        /// first node of that name. -1 when there is none.
        /// </summary>
        public int IndexOf(string path)
        {
            if (path == null) throw new ArgumentNullException(nameof(path));
            if (path.IndexOf('/') < 0)
            {
                for (var i = 0; i < nodes.Length; i++)
                    if (nodes[i].Name == path) return i;
                return -1;
            }

            var parts = path.Split('/');
            var parent = -1;
            foreach (var part in parts)
            {
                var found = -1;
                for (var i = parent + 1; i < nodes.Length && found < 0; i++)
                    if (nodes[i].Parent == parent && nodes[i].Name == part) found = i;
                if (found < 0) return -1;
                parent = found;
            }

            return parent;
        }

        /// <summary>The node found by <see cref="IndexOf"/>; throws when there is none.</summary>
        public UiElementRef Element(string path)
        {
            var index = IndexOf(path);
            if (index < 0) throw new ArgumentException($"The screen has no element '{path}'.", nameof(path));
            return elements[index];
        }

        /// <summary>The node at a position.</summary>
        public UiElementRef Element(int index)
        {
            if ((uint)index >= (uint)nodes.Length) throw new ArgumentOutOfRangeException(nameof(index));
            return elements[index];
        }

        /// <summary>Puts every node back to its designed state.</summary>
        public void Reset()
        {
            for (var i = 0; i < nodes.Length; i++)
            {
                ref readonly var node = ref nodes[i];
                states[i] = new NodeState
                {
                    Active = !node.Hidden,
                    Interactable = !node.Inactive,
                    Color = node.Color,
                    Tint = uint.MaxValue,
                    Text = node.Text,
                    Rect = states[i].Rect,
                };
                SetValue(i, node.Value);
            }

            if (translation != null) Retranslate();
        }

        /// <summary>
        /// Places and draws the screen between <see cref="Ui.Begin"/> and <see cref="Ui.End"/>.
        /// <paramref name="screenPixels"/> is the size of the display, <paramref name="step"/> the seconds of this frame.
        /// Buttons, toggles, sliders and scroll areas use the widget ids from <paramref name="firstId"/> on.
        /// </summary>
        public void Draw(Ui ui, float2 screenPixels, float step, int firstId = 1000)
        {
            if (ui == null) throw new ArgumentNullException(nameof(ui));
            if (firstId <= 0) throw new ArgumentOutOfRangeException(nameof(firstId));
            Bind(ui.Library);
            if (translation != null && translated != translation.Version) Retranslate();
            var view = ui.View;
            var unit = Scaler.Unit(screenPixels, view.Max.y - view.Min.y);
            for (var i = 0; i < nodes.Length; i++)
            {
                states[i].Clicked = states[i].Changed = false;
                states[i].Tint = uint.MaxValue;
            }

            if (!(unit > 0)) return;
            MeasureAll();
            measuredUnit = unit;
            var scrollEnd = -1;
            var scrollContent = -1;
            movingCount = 0;
            for (var i = 0; i < nodes.Length;)
            {
                // Inner things end first: what moves inside a scrolled area is cut by it, an area inside what moves
                // moves with it.
                while (movingCount > 0 && i >= ends[moving[movingCount - 1].Node]
                       && (scrollEnd != i || moving[movingCount - 1].Node >= scrollContent))
                    Settle(ui);
                if (i == scrollEnd)
                {
                    ui.EndScroll();
                    scrollEnd = -1;
                    while (movingCount > 0 && i >= ends[moving[movingCount - 1].Node]) Settle(ui);
                }

                ref readonly var node = ref nodes[i];
                if (!states[i].Active)
                {
                    i = ends[i];
                    continue;
                }

                var parent = node.Parent < 0 ? node.CoversScreen ? view : ui.SafeArea : states[node.Parent].Rect;
                if (!Arranged(i)) states[i].Rect = Fit(i, node.Rect.Resolve(parent, unit), unit);
                if (scrolledBy[i] >= 0)
                {
                    Scroll(ui, i, parent, unit, step, firstId + scrolledBy[i]);
                    scrollEnd = ends[i];
                    scrollContent = i;
                }

                if (states[i].Rate != 0 && !Advance(ui, i, step))
                {
                    i = ends[i];
                    continue;
                }

                Widget(ui, i, unit, firstId + i);
                Paint(ui, i, unit);
                if (node.Group.Kind != UiGroupKind.None) Arrange(i, unit);
                var mark = node.Mark;
                if (node.Kind == UiNodeKind.Toggle && mark > i && mark < ends[i]) states[mark].Active = states[i].Value > 0.5f;
                i++;
            }

            while (movingCount > 0 && (scrollEnd < 0 || moving[movingCount - 1].Node >= scrollContent)) Settle(ui);
            if (scrollEnd >= 0) ui.EndScroll();
            while (movingCount > 0) Settle(ui);
        }

        /// <summary>
        /// Draws with the screen size and frame time of <paramref name="ui"/>, which <c>FlintGame</c> sets.
        /// </summary>
        public void Draw(Ui ui, int firstId = 1000)
        {
            if (ui == null) throw new ArgumentNullException(nameof(ui));
            if (!math.all(ui.ScreenPixels > 0))
                throw new InvalidOperationException("Set Ui.ScreenPixels, or pass the size of the screen.");
            Draw(ui, ui.ScreenPixels, ui.DeltaTime, firstId);
        }

        internal ref NodeState State(int index) => ref states[index];

        internal void SetValue(int index, float value)
        {
            ref readonly var node = ref nodes[index];
            if (float.IsNaN(value)) throw new ArgumentOutOfRangeException(nameof(value));
            if (node.Kind == UiNodeKind.Toggle) value = value > 0.5f ? 1 : 0;
            else if (node.Kind == UiNodeKind.Slider)
            {
                value = math.clamp(value, node.Minimum, node.Maximum);
                if (node.Whole) value = math.round(value);
            }

            states[index].Value = value;
        }

        // Moves the content of a scroll area; its window is the content's parent.
        private void Scroll(Ui ui, int content, in Rect2D window, float unit, float step, int id)
        {
            ref readonly var area = ref nodes[scrolledBy[content]];
            var rect = states[content].Rect;
            var vertical = area.Axis == UiAxis.Vertical;
            // The content as designed lies at the start; the offset moves it from there.
            var length = vertical ? rect.Max.y - rect.Min.y : rect.Max.x - rect.Min.x;
            var moved = ui.BeginScroll(id, window, length / ui.Unit, ref states[scrolledBy[content]].Scroll, step, area.Axis);
            var shift = vertical ? new float2(0, moved.Max.y - window.Max.y) : new float2(moved.Min.x - window.Min.x, 0);
            states[content].Rect = new Rect2D(rect.Min + shift, rect.Max + shift);
        }

        private void Widget(Ui ui, int index, float unit, int id)
        {
            ref readonly var node = ref nodes[index];
            ref var state = ref states[index];
            if (node.Kind != UiNodeKind.Button && node.Kind != UiNodeKind.Toggle && node.Kind != UiNodeKind.Slider) return;
            var area = node.Kind == UiNodeKind.Slider ? Track(index, unit) : state.Rect;
            var touch = ui.Interact(id, state.Rect, state.Interactable);
            var target = node.Target >= 0 ? node.Target : index;
            states[target].Tint = !state.Interactable ? node.Disabled
                : touch.Held ? node.Pressed
                : touch.Hovered ? node.Hover
                : node.Normal;
            if (node.Kind == UiNodeKind.Button) state.Clicked = touch.Clicked;
            else if (node.Kind == UiNodeKind.Toggle)
            {
                if (!touch.Clicked) return;
                state.Value = 1 - state.Value;
                state.Changed = true;
            }
            else if (state.Interactable)
            {
                var before = state.Value;
                Slide(ui, index, area, touch);
                state.Changed = state.Value != before;
                Place(index);
            }
        }

        // The rectangle a slider's value runs along: the parent of its handle or fill.
        private Rect2D Track(int index, float unit)
        {
            ref readonly var node = ref nodes[index];
            var part = node.Handle >= 0 ? node.Handle : node.Mark;
            if (part < 0) return states[index].Rect;
            var chain = nodes[part].Parent;
            if (chain == index || chain < index) return states[index].Rect;
            // The parts come later in the tree, so their rectangles are worked out here.
            return Resolve(chain, index, unit);
        }

        private Rect2D Resolve(int node, int root, float unit)
        {
            if (node == root) return states[root].Rect;
            return nodes[node].Rect.Resolve(Resolve(nodes[node].Parent, root, unit), unit);
        }

        private void Slide(Ui ui, int index, in Rect2D area, in UiTouch touch)
        {
            ref readonly var node = ref nodes[index];
            var vertical = node.Axis == UiAxis.Vertical;
            var range = node.Maximum - node.Minimum;
            if (touch.Dragged)
            {
                var size = area.Max - area.Min;
                var at = math.saturate((ui.Pointer - area.Min) / math.max(size, 1e-6f));
                var share = vertical ? at.y : at.x;
                SetValue(index, node.Minimum + (node.Reversed ? 1 - share : share) * range);
            }

            if (!touch.Focused) return;
            var step = node.Whole ? 1 : range * 0.1f;
            var forward = ui.Pressed(vertical ? InputButton.Up : InputButton.Right) ? 1 : 0;
            var back = ui.Pressed(vertical ? InputButton.Down : InputButton.Left) ? 1 : 0;
            if (forward != back) SetValue(index, states[index].Value + (forward - back) * (node.Reversed ? -step : step));
        }

        // Moves the anchors of the fill and the handle to the value, as Unity's Slider does.
        private void Place(int index)
        {
            ref readonly var node = ref nodes[index];
            var range = node.Maximum - node.Minimum;
            var share = range > 0 ? (states[index].Value - node.Minimum) / range : 0;
            var axis = node.Axis == UiAxis.Vertical ? 1 : 0;
            if (node.Mark >= 0)
            {
                ref var rect = ref nodes[node.Mark].Rect;
                float2 low = 0, high = 1;
                if (node.Reversed) low[axis] = 1 - share;
                else high[axis] = share;
                rect.AnchorMin = low;
                rect.AnchorMax = high;
            }

            if (node.Handle >= 0)
            {
                ref var rect = ref nodes[node.Handle].Rect;
                float2 low = 0, high = 1;
                low[axis] = high[axis] = node.Reversed ? 1 - share : share;
                rect.AnchorMin = low;
                rect.AnchorMax = high;
            }
        }

        private void Paint(Ui ui, int index, float unit)
        {
            ref readonly var node = ref nodes[index];
            ref var state = ref states[index];
            if (node.Kind == UiNodeKind.Slider) Place(index);
            if (node.Blocks) ui.Block(state.Rect);
            var color = Multiply(state.Color, state.Tint);
            if (node.Sprite != null)
            {
                if (math.any(node.Border != 0)) ui.Image(state.Rect, slices[index], node.SliceScale * unit / ui.Unit, color);
                else ui.Image(node.KeepAspect ? Proportional(ui, index) : state.Rect, sprites[index], color);
            }

            if (node.Kind != UiNodeKind.Text) return;
            var height = node.TextHeight * unit / ui.Unit;
            if (state.Numbered) ui.Number(state.Rect, state.Number, height, node.TextAnchor, color);
            else ui.Label(state.Rect, state.Text.AsSpan(), height, node.TextAnchor, color);
        }

        // The largest rectangle with the proportions of the picture, in the middle of the node.
        private Rect2D Proportional(Ui ui, int index)
        {
            var rect = states[index].Rect;
            var picture = ui.Library.Table.Info(sprites[index]).Size;
            var size = rect.Max - rect.Min;
            if (!math.all(picture > 0) || !math.all(size > 0)) return rect;
            var fitted = picture * math.cmin(size / picture);
            var pivot = nodes[index].Rect.Pivot;
            var min = rect.Min + (size - fitted) * pivot;
            return new Rect2D(min, min + fitted);
        }

        private void Bind(SpriteLibrary library)
        {
            if (bound == library) return;
            for (var i = 0; i < nodes.Length; i++)
            {
                ref readonly var node = ref nodes[i];
                if (node.Sprite == null) continue;
                if (node.Sprite.Length == 0) sprites[i] = default;
                else if (math.any(node.Border != 0)) slices[i] = NineSlice.Create(library, node.Sprite, node.Border);
                else sprites[i] = library.Find(node.Sprite);
            }

            bound = library;
        }

        private static uint Multiply(uint a, uint b)
        {
            if (b == uint.MaxValue) return a;
            uint result = 0;
            for (var shift = 0; shift < 32; shift += 8)
                result |= ((a >> shift & 255) * (b >> shift & 255) + 127) / 255 << shift;
            return result;
        }

        private static void Check(in UiNode node, int index, int count)
        {
            if (string.IsNullOrEmpty(node.Name)) throw new ArgumentException($"Node {index} has no name.");
            if (node.Parent < -1 || node.Parent >= index) throw new ArgumentException($"'{node.Name}' must come after its parent.");
            if ((uint)node.Kind > (uint)UiNodeKind.Scroll || (uint)node.Group.Kind > (uint)UiGroupKind.Grid
                || (uint)node.Group.Constraint > (uint)UiGridConstraint.Rows || (uint)node.Axis > (uint)UiAxis.Horizontal
                || (uint)node.TextAnchor > (uint)UiAnchor.BottomRight || (uint)node.Group.Alignment > (uint)UiAnchor.BottomRight)
                throw new ArgumentException($"'{node.Name}' has an unknown kind, direction or alignment.");
            foreach (var part in new[] { node.Target, node.Mark, node.Handle })
                if (part < -1 || part >= count) throw new ArgumentException($"'{node.Name}' points at a node that is not there.");
            var rect = node.Rect;
            if (!Finite(rect.AnchorMin) || !Finite(rect.AnchorMax) || !Finite(rect.Pivot) || !Finite(rect.Position) || !Finite(rect.Size)
                || !math.all(math.isfinite(node.Border) & node.Border >= 0) || !math.isfinite(node.Value)
                || !math.isfinite(node.Minimum) || !math.isfinite(node.Maximum) || !Finite(node.Group.Cell)
                || !Finite(node.Group.Spacing) || !math.all(math.isfinite(node.Group.Padding)) || !Finite(node.Size.Min)
                || !Finite(node.Size.Preferred) || !Finite(node.Size.Flexible) || !Finite(node.Size.Natural))
                throw new ArgumentException($"'{node.Name}' has a number that is not finite.");
            if (node.Kind == UiNodeKind.Text && !(node.TextHeight > 0 && math.isfinite(node.TextHeight)))
                throw new ArgumentException($"'{node.Name}' needs a positive text height.");
            if (math.any(node.Border != 0) && !(node.SliceScale > 0 && math.isfinite(node.SliceScale) && !string.IsNullOrEmpty(node.Sprite)))
                throw new ArgumentException($"'{node.Name}' is sliced: it needs a sprite and a positive slice scale.");
            if (node.Maximum < node.Minimum) throw new ArgumentException($"'{node.Name}' has its bounds the wrong way round.");
            if (node.Group.Kind == UiGroupKind.Grid && node.Group.Constraint != UiGridConstraint.Flexible && node.Group.Count < 1)
                throw new ArgumentException($"'{node.Name}' needs a positive number of columns or rows.");
        }

        private static bool Finite(float2 value) => math.all(math.isfinite(value));
    }
}
