using System;
using Unity.Mathematics;

namespace Flint.Core
{
    /// <summary>Text the player edits, kept in a buffer of fixed size so that typing allocates nothing.</summary>
    public sealed class TextBuffer
    {
        private readonly char[] characters;

        /// <summary>Creates an empty text of at most <paramref name="capacity"/> characters.</summary>
        public TextBuffer(int capacity)
        {
            if (capacity <= 0) throw new ArgumentOutOfRangeException(nameof(capacity));
            characters = new char[capacity];
        }

        /// <summary>The most characters it holds.</summary>
        public int Capacity => characters.Length;

        /// <summary>The number of characters.</summary>
        public int Length { get; private set; }

        /// <summary>The characters, without creating a string.</summary>
        public ReadOnlySpan<char> Text => new ReadOnlySpan<char>(characters, 0, Length);

        /// <summary>Replaces the text; what does not fit is left out.</summary>
        public void Set(ReadOnlySpan<char> text)
        {
            Length = 0;
            for (var i = 0; i < text.Length; i++) Append(text[i]);
        }

        /// <summary>Empties the text.</summary>
        public void Clear() => Length = 0;

        /// <summary>
        /// Adds a character at the end. False when the text is full or the character is not printable: control
        /// characters, and the halves of characters such as emoji, are refused.
        /// </summary>
        public bool Append(char character)
        {
            if (Length >= characters.Length || char.IsControl(character) || char.IsSurrogate(character)) return false;
            characters[Length++] = character;
            return true;
        }

        /// <summary>Deletes the last character; false when there is none.</summary>
        public bool RemoveLast()
        {
            if (Length == 0) return false;
            Length--;
            return true;
        }

        /// <summary>The text as a new string.</summary>
        public override string ToString() => new string(characters, 0, Length);
    }

    /// <content>Text fields.</content>
    public sealed partial class Ui
    {
        private TextBuffer editing;
        private int editingId;
        private bool editingSeen;
        private float caretTime;

        /// <summary>
        /// Whether a text field is taking the keys. Keys that are also letters then move no focus and press no widget; a
        /// game that reads them should check this.
        /// </summary>
        public bool IsEditingText => editing != null;

        /// <summary>The text of the field that takes the keys, or null.</summary>
        public TextBuffer EditedText => editing;

        /// <summary>Ends the editing of a text field.</summary>
        public void StopEditing()
        {
            editing = null;
            editingId = 0;
        }

        /// <summary>
        /// A field of one line the player types into, like Unity's <c>InputField</c>. Clicking it starts editing; a press
        /// elsewhere, Back or Enter ends it, and <paramref name="submitted"/> is true for Enter. Typing adds at the end and
        /// Backspace deletes from there. <paramref name="placeholder"/> shows while the field is empty and idle. Returns
        /// true when the text changed. <paramref name="id"/> must be unique among the widgets and not zero.
        /// </summary>
        public bool TextField(int id, in Rect2D rect, TextBuffer text, out bool submitted, ReadOnlySpan<char> placeholder = default,
            bool enabled = true)
        {
            if (text == null) throw new ArgumentNullException(nameof(text));
            var clicked = Widget(id, rect, enabled, out var color, out _);
            var mine = editing != null && editingId == id;
            var changed = false;
            submitted = false;
            if (mine)
            {
                editing = text;
                caretTime += DeltaTime;
                if (!enabled || input.WasPressed(InputButton.Back) || input.WasPressed(InputButton.Pointer) && !Track(rect))
                {
                    mine = false;
                }
                else
                {
                    for (var i = 0; i < input.Typed.Count && mine; i++)
                    {
                        var typed = input.Typed[i];
                        if (typed == '\r' || typed == '\n')
                        {
                            submitted = true;
                            mine = false;
                        }
                        else if (typed == '\b' ? text.RemoveLast() : text.Append(typed))
                        {
                            changed = true;
                            caretTime = 0;
                        }
                    }
                }

                if (!mine) StopEditing();
            }
            else if (clicked)
            {
                // What was typed in this frame belongs to whatever started the editing, such as Space.
                editing = text;
                editingId = id;
                caretTime = 0;
                mine = true;
            }

            editingSeen |= mine;
            DrawField(rect, text.Text, placeholder, mine, mine ? Colors.Button : color);
            return changed;
        }

        private void DrawField(in Rect2D rect, ReadOnlySpan<char> text, ReadOnlySpan<char> placeholder, bool mine, uint background)
        {
            Fill(rect, background);
            var line = (rect.Max.y - rect.Min.y) * 0.5f;
            // The field that takes the keys is marked along its lower edge, whatever it lies on.
            if (mine) Fill(new Rect2D(rect.Min, new float2(rect.Max.x, rect.Min.y + line * 0.12f)), Colors.Accent);
            var scale = line / font.LineHeight;
            var padding = line * 0.4f;
            var caret = line * 0.08f;
            var room = rect.Max.x - rect.Min.x - 2 * padding - caret;
            var color = Colors.Text;
            if (text.Length == 0 && !mine)
            {
                text = placeholder;
                color = color & 0x00FFFFFF | 0x80000000;
            }

            // Text too long for the field shows its end, where the typing happens.
            var width = font.Measure(text, scale).x;
            while (text.Length > 0 && width > room)
            {
                width -= font.Measure(text.Slice(0, 1), scale).x;
                text = text.Slice(1);
            }

            var origin = new float2(rect.Min.x + padding, (rect.Min.y + rect.Max.y - line) * 0.5f);
            if (text.Length > 0) font.Draw(stream, text, origin, Style(line, TextAlign.Left, color));
            if (!mine || caretTime % 1 >= 0.5f) return;
            var at = origin + new float2(text.Length > 0 ? width : 0, 0);
            Fill(new Rect2D(at, at + new float2(caret, line)), Colors.Text);
        }
    }
}
