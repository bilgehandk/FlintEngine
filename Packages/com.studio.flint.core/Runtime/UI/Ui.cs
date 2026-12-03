using System;
using Unity.Mathematics;

namespace Flint.Core
{
    /// <summary>The nine places of a rectangle that a widget can be attached to.</summary>
    public enum UiAnchor
    {
        /// <summary>Upper left corner.</summary>
        TopLeft,
        /// <summary>Middle of the upper edge.</summary>
        Top,
        /// <summary>Upper right corner.</summary>
        TopRight,
        /// <summary>Middle of the left edge.</summary>
        Left,
        /// <summary>The middle.</summary>
        Center,
        /// <summary>Middle of the right edge.</summary>
        Right,
        /// <summary>Lower left corner.</summary>
        BottomLeft,
        /// <summary>Middle of the lower edge.</summary>
        Bottom,
        /// <summary>Lower right corner.</summary>
        BottomRight,
    }

    /// <summary>Colors of the widgets as packed RGBA bytes, red in the lowest byte.</summary>
    public struct UiColors
    {
        /// <summary>Panels and the background of bars.</summary>
        public uint Panel;
        /// <summary>A button at rest.</summary>
        public uint Button;
        /// <summary>A button under the pointer or with the keyboard focus.</summary>
        public uint Hover;
        /// <summary>A button being pressed.</summary>
        public uint Pressed;
        /// <summary>A widget that cannot be used.</summary>
        public uint Disabled;
        /// <summary>Text.</summary>
        public uint Text;
        /// <summary>The filled part of sliders and switched on toggles.</summary>
        public uint Accent;

        /// <summary>The default colors: dark panels, ember accent.</summary>
        public static UiColors Default => new UiColors
        {
            Panel = 0xE6221C1A, Button = 0xFF4A3F3A, Hover = 0xFF245AD6, Pressed = 0xFF1A43A0, Disabled = 0x804A3F3A,
            Text = 0xFFFFFFFF, Accent = 0xFF2D8CFF,
        };
    }

    /// <summary>What the player does with an area, as <see cref="Ui.Interact"/> reports it.</summary>
    public readonly struct UiTouch
    {
        internal UiTouch(bool clicked, bool hovered, bool held, bool focused, bool dragged)
        {
            Clicked = clicked;
            Hovered = hovered;
            Held = held;
            Focused = focused;
            Dragged = dragged;
        }

        /// <summary>Pressed and released on it, or Primary was pressed while it had the keyboard focus.</summary>
        public bool Clicked { get; }
        /// <summary>The pointer or the keyboard focus is on it.</summary>
        public bool Hovered { get; }
        /// <summary>It is being pressed, with the pointer still on it.</summary>
        public bool Held { get; }
        /// <summary>It has the keyboard focus.</summary>
        public bool Focused { get; }
        /// <summary>A press that began on it is going on, wherever the pointer is now.</summary>
        public bool Dragged { get; }
    }

    /// <summary>
    /// Immediate mode user interface drawn as streamed sprites: between <see cref="Begin"/> and <see cref="End"/> each
    /// call draws a widget and reports what the player did with it, so there is no widget tree to keep in sync. Widgets
    /// are drawn in call order. Sizes are in units of a hundredth of the view height, so a layout looks alike on every
    /// screen. Call it from Render with the frame's input; nothing is allocated.
    /// </summary>
    public sealed partial class Ui : IDisposable
    {
        private const float SliderStep = 0.1f;

        private readonly BitmapFont font;
        private readonly SpriteLibrary library;
        private readonly SpriteId white;
        private readonly SpriteInfo whiteInfo;
        private SpriteStream stream;
        private Rect2D view;
        private Rect2D safe;
        private InputState input;
        private float2 pointer;
        private float unit;
        private bool open;
        private bool over;
        private int active;
        private bool focusVisible;
        private int focus;
        // The keys point at a position among the widgets; the focus then stays with the widget found there, even if
        // widgets before it appear or leave, as the rows of a scrolled list do.
        private int focusId;
        private bool focusByPosition;
        private bool focusSeen;
        private int focusables;
        private int previousFocusables;

        /// <summary>
        /// Draws with <paramref name="font"/> and the sprite <paramref name="white"/> of <paramref name="library"/>, a
        /// plain white picture that widgets stretch and tint.
        /// </summary>
        public Ui(BitmapFont font, SpriteLibrary library, string white, int capacity = 256)
        {
            this.font = font ?? throw new ArgumentNullException(nameof(font));
            this.library = library ?? throw new ArgumentNullException(nameof(library));
            this.white = library.Find(white);
            whiteInfo = library.Table.Info(this.white);
            stream = new SpriteStream(capacity);
            Colors = UiColors.Default;
        }

        /// <summary>The widget colors; may be changed between widgets.</summary>
        public UiColors Colors { get; set; }

        /// <summary>The size of the display in pixels, for designed screens; the host sets it every frame.</summary>
        public float2 ScreenPixels { get; set; }

        /// <summary>Seconds of this frame, for what glides; the host sets it every frame.</summary>
        public float DeltaTime { get; set; }

        /// <summary>The sprites of the frame; pass them to the render queue.</summary>
        public SpriteStream Stream => stream ?? throw new ObjectDisposedException(nameof(Ui));

        /// <summary>Whether the pointer was over a widget or panel in the latest frame: the game should ignore it then.</summary>
        public bool PointerOverUi { get; private set; }

        /// <summary>
        /// Starts a frame. <paramref name="visible"/> is the world rectangle on screen, <paramref name="safeArea"/> the part
        /// of it widgets are placed in, and <paramref name="frameInput"/> the input of this frame.
        /// </summary>
        public void Begin(in Rect2D visible, in Rect2D safeArea, in InputState frameInput)
        {
            if (stream == null) throw new ObjectDisposedException(nameof(Ui));
            if (open) throw new InvalidOperationException("The frame has already begun.");
            open = true;
            view = visible;
            safe = safeArea;
            input = frameInput;
            unit = (view.Max.y - view.Min.y) / 100;
            pointer = math.lerp(view.Min, view.Max, input.Pointer);
            over = false;
            previousFocusables = focusables;
            focusables = 0;
            stream.Clear();

            // The pointer takes over from the keys.
            if (input.WasPressed(InputButton.Pointer)) focusVisible = false;
            var move = (input.WasPressed(InputButton.Down) ? 1 : 0) - (input.WasPressed(InputButton.Up) ? 1 : 0);
            if (move != 0 && previousFocusables > 0 && editing == null)
            {
                focus = focusVisible ? (focus + move + previousFocusables) % previousFocusables : 0;
                focusVisible = true;
                focusByPosition = true;
            }

            focusSeen = false;
            editingSeen = false;
            Inert = 0;
        }

        /// <summary>Ends the frame.</summary>
        public void End()
        {
            RequireOpen();
            if (scrolling) throw new InvalidOperationException("A scrolled area is still open.");
            open = false;
            // A field that is no longer drawn cannot be typed into.
            if (!editingSeen) StopEditing();
            if (!input.IsHeld(InputButton.Pointer)) active = 0;
            // The focused widget is gone: whatever stands at its position takes over.
            focusByPosition = !focusSeen;
            PointerOverUi = over;
        }

        /// <summary>
        /// A rectangle of <paramref name="size"/> units attached to an anchor of the safe area, moved by
        /// <paramref name="offset"/> units to the right and up. The result is in world units.
        /// </summary>
        public Rect2D Place(UiAnchor anchor, float2 size, float2 offset = default)
        {
            RequireOpen();
            return Place(anchor, size, offset, safe, unit);
        }

        /// <summary>
        /// The same placement outside a frame, for tools: <paramref name="unit"/> is the world length of one hundredth of
        /// the view height.
        /// </summary>
        public static Rect2D Place(UiAnchor anchor, float2 size, float2 offset, in Rect2D safeArea, float unit)
        {
            var at = new float2((int)anchor % 3 * 0.5f, 1 - (int)anchor / 3 * 0.5f);
            var world = size * unit;
            var min = math.lerp(safeArea.Min, safeArea.Max - world, at) + offset * unit;
            return new Rect2D(min, min + world);
        }

        /// <summary>A filled rectangle that blocks the pointer from the game.</summary>
        public void Panel(in Rect2D rect, uint? color = null)
        {
            RequireOpen();
            Track(rect);
            Fill(rect, color ?? Colors.Panel);
        }

        /// <summary>Text of <paramref name="height"/> units, wrapped to the rectangle and centered vertically in it.</summary>
        public void Label(in Rect2D rect, ReadOnlySpan<char> text, float height, TextAlign align = TextAlign.Center, uint? color = null) =>
            Label(rect, text, height, align, 0.5f, color);

        /// <summary>Text wrapped to the rectangle and set against one of its nine places.</summary>
        public void Label(in Rect2D rect, ReadOnlySpan<char> text, float height, UiAnchor anchor, uint? color = null) =>
            Label(rect, text, height, (TextAlign)((int)anchor % 3), (int)anchor / 3 * 0.5f, color);

        // downwards is 0 for the top, 1 for the bottom.
        private void Label(in Rect2D rect, ReadOnlySpan<char> text, float height, TextAlign align, float downwards, uint? color)
        {
            RequireOpen();
            var line = height * unit;
            var width = rect.Max.x - rect.Min.x;
            var scale = line / font.LineHeight;
            var position = 0;
            if (!font.NextLine(text, ref position, width, scale, out var start, out var length)) return;
            var style = Style(line, align, color ?? Colors.Text);
            var x = AlignedX(rect, align);
            var top = rect.Max.y - (rect.Max.y - rect.Min.y - line) * downwards;
            // Most labels are one line and need no second pass.
            if (position >= text.Length)
            {
                font.Draw(stream, text.Slice(start, length), new float2(x, top - line), style);
                return;
            }

            var count = 1;
            for (var next = position; font.NextLine(text, ref next, width, scale, out _, out _);) count++;
            var y = rect.Max.y - (rect.Max.y - rect.Min.y - count * line) * downwards - line;
            do
            {
                font.Draw(stream, text.Slice(start, length), new float2(x, y), style);
                y -= line;
            } while (font.NextLine(text, ref position, width, scale, out start, out length));
        }

        /// <summary>A whole number on one line, without creating a string.</summary>
        public void Number(in Rect2D rect, long value, float height, TextAlign align = TextAlign.Center, uint? color = null)
        {
            RequireOpen();
            var line = height * unit;
            var y = (rect.Min.y + rect.Max.y - line) * 0.5f;
            font.DrawNumber(stream, value, new float2(AlignedX(rect, align), y), Style(line, align, color ?? Colors.Text));
        }

        /// <summary>A whole number set against one of the nine places of the rectangle, without creating a string.</summary>
        public void Number(in Rect2D rect, long value, float height, UiAnchor anchor, uint? color = null)
        {
            RequireOpen();
            var line = height * unit;
            var align = (TextAlign)((int)anchor % 3);
            var y = rect.Max.y - (rect.Max.y - rect.Min.y - line) * ((int)anchor / 3 * 0.5f) - line;
            font.DrawNumber(stream, value, new float2(AlignedX(rect, align), y), Style(line, align, color ?? Colors.Text));
        }

        /// <summary>
        /// The behaviour of a button over any rectangle, drawing nothing: for widgets of your own.
        /// <paramref name="id"/> must be unique among the widgets and not zero.
        /// </summary>
        public UiTouch Interact(int id, in Rect2D rect, bool enabled = true)
        {
            var clicked = Act(id, rect, enabled, out var inside, out var focused);
            if (!enabled || Inert > 0) return default;
            var mine = active == id;
            var down = input.IsHeld(InputButton.Pointer);
            return new UiTouch(clicked, focused || inside && (active == 0 || mine), mine && inside && down, focused,
                mine && (down || input.WasPressed(InputButton.Pointer)));
        }

        // Whether the widget was clicked; the rest of what happens to it is worked out only where it is needed.
        private bool Act(int id, in Rect2D rect, bool enabled, out bool inside, out bool focused)
        {
            RequireOpen();
            if (id == 0) throw new ArgumentOutOfRangeException(nameof(id), "Zero means no widget.");
            inside = Track(rect);
            focused = false;
            if (!enabled || Inert > 0) return false;
            focused = focusVisible && (focusByPosition ? focusables == focus : id == focusId);
            if (focused)
            {
                focus = focusables;
                focusId = id;
                focusSeen = true;
                Reveal(rect);
            }

            focusables++;
            if (inside && input.WasPressed(InputButton.Pointer) && !pressTaken) active = id;
            return inside && active == id && input.WasReleased(InputButton.Pointer) || focused && editing == null && input.WasPressed(InputButton.Primary);
        }

        /// <summary>
        /// A button. True when it was clicked: the pointer pressed and released on it, or Primary was pressed while it had
        /// the keyboard focus. <paramref name="id"/> must be unique among the widgets and not zero.
        /// </summary>
        public bool Button(int id, in Rect2D rect, ReadOnlySpan<char> label, bool enabled = true)
        {
            var clicked = Widget(id, rect, enabled, out var color, out _);
            Fill(rect, color);
            Label(rect, label, (rect.Max.y - rect.Min.y) / unit * 0.5f);
            return clicked;
        }

        /// <summary>A button that switches a value on and off. True when it changed.</summary>
        public bool Toggle(int id, in Rect2D rect, ReadOnlySpan<char> label, ref bool value)
        {
            var clicked = Widget(id, rect, true, out var color, out _);
            if (clicked) value = !value;
            Fill(rect, color);
            var side = (rect.Max.y - rect.Min.y) * 0.5f;
            var mark = new Rect2D(rect.Min + side * 0.5f, rect.Min + side * 1.5f);
            Fill(mark, value ? Colors.Accent : Colors.Panel);
            var rest = new Rect2D(new float2(mark.Max.x, rect.Min.y), rect.Max);
            Label(rest, label, side / unit);
            return clicked;
        }

        /// <summary>
        /// A value from 0 to 1 set by pressing and dragging, or with Left and Right while focused. True when it changed.
        /// </summary>
        public bool Slider(int id, in Rect2D rect, ref float value)
        {
            Widget(id, rect, true, out var color, out var focused);
            var next = value;
            if (active == id && (input.IsHeld(InputButton.Pointer) || input.WasPressed(InputButton.Pointer)))
                next = math.saturate((pointer.x - rect.Min.x) / math.max(rect.Max.x - rect.Min.x, 1e-6f));
            if (focused && editing == null)
            {
                if (input.WasPressed(InputButton.Right)) next = math.saturate(next + SliderStep);
                if (input.WasPressed(InputButton.Left)) next = math.saturate(next - SliderStep);
            }

            var changed = next != value;
            value = next;
            Fill(rect, color);
            Fill(new Rect2D(rect.Min, new float2(math.lerp(rect.Min.x, rect.Max.x, math.saturate(value)), rect.Max.y)), Colors.Accent);
            return changed;
        }

        /// <summary>A progress or health bar.</summary>
        public void Bar(in Rect2D rect, float fraction, uint color)
        {
            RequireOpen();
            Track(rect);
            Fill(rect, Colors.Panel);
            if (fraction > 0) Fill(new Rect2D(rect.Min, new float2(math.lerp(rect.Min.x, rect.Max.x, math.min(fraction, 1)), rect.Max.y)), color);
        }

        /// <summary>
        /// A picture stretched over a rectangle, tinted with <paramref name="color"/>; the default sprite is plain white.
        /// A picture does not keep the pointer from the game; draw it over a <see cref="Panel"/> for that.
        /// </summary>
        public void Image(in Rect2D rect, SpriteId sprite, uint color = uint.MaxValue)
        {
            RequireOpen();
            Stretch(rect, sprite.Value == 0 ? white : sprite, sprite.Value == 0 ? whiteInfo : library.Table.Info(sprite), color);
        }

        /// <summary>
        /// A sliced picture: a panel of any size whose frame keeps its shape. <paramref name="scale"/> is how many units
        /// a world unit of the sprite is drawn as.
        /// </summary>
        public void Image(in Rect2D rect, in NineSlice slice, float scale, uint color = uint.MaxValue)
        {
            RequireOpen();
            slice.Draw(stream, rect, scale * unit, color, short.MaxValue);
        }

        /// <inheritdoc />
        public void Dispose()
        {
            stream?.Dispose();
            stream = null;
        }

        // A widget with the colors of the theme.
        private bool Widget(int id, in Rect2D rect, bool enabled, out uint color, out bool focused)
        {
            var clicked = Act(id, rect, enabled, out var inside, out focused);
            color = !enabled ? Colors.Disabled
                : active == id && inside && input.IsHeld(InputButton.Pointer) ? Colors.Pressed
                : focused || inside && (active == 0 || active == id) ? Colors.Hover
                : Colors.Button;
            return clicked;
        }

        // Above zero, widgets block the pointer and do nothing, as what is coming or going does.
        internal int Inert { get; set; }
        internal SpriteLibrary Library => library;
        internal Rect2D View => view;
        internal Rect2D SafeArea => safe;
        internal float Unit => unit;
        internal float2 Pointer => pointer;
        internal bool Pressed(InputButton button) => input.WasPressed(button);
        internal void Block(in Rect2D rect) => Track(rect);

        private bool Track(in Rect2D rect)
        {
            var inside = math.all(pointer >= rect.Min & pointer < rect.Max);
            // What is scrolled out of sight cannot be pointed at.
            if (scrolling) inside &= math.all(pointer >= scrollRect.Min & pointer < scrollRect.Max);
            over |= inside;
            return inside;
        }

        private void Fill(in Rect2D rect, uint color) => Stretch(rect, white, whiteInfo, color);

        private void Stretch(in Rect2D rect, SpriteId sprite, in SpriteInfo info, uint color)
        {
            var size = rect.Max - rect.Min;
            if (!math.all(size > 0)) return;
            var scale = math.select(1, size / info.Size, info.Size != 0);
            stream.Add(new Sprite2D { Sprite = sprite, Color = color, Scale = scale, Layer = short.MaxValue },
                rect.Min + info.Pivot * size);
        }

        private TextStyle Style(float lineHeight, TextAlign align, uint color) =>
            TextStyle.Create(short.MaxValue, lineHeight / font.LineHeight, color, align);

        private static float AlignedX(in Rect2D rect, TextAlign align) =>
            align == TextAlign.Left ? rect.Min.x : align == TextAlign.Right ? rect.Max.x : (rect.Min.x + rect.Max.x) * 0.5f;

        private void RequireOpen()
        {
            if (stream == null) throw new ObjectDisposedException(nameof(Ui));
            if (!open) throw new InvalidOperationException("Widgets are drawn between Begin and End.");
        }
    }
}
