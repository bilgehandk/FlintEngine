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
            Caret = Length;
        }

        /// <summary>Empties the text.</summary>
        public void Clear()
        {
            Length = 0;
            Caret = 0;
        }

        /// <summary>Where typing goes: 0 is before the first character, <see cref="Length"/> after the last.</summary>
        public int Caret { get; private set; }

        /// <summary>Puts the caret between two characters; an index outside the text is moved to its nearest end.</summary>
        public void MoveCaret(int index) => Caret = Math.Max(0, Math.Min(Length, index));

        private bool Printable(char character) =>
            Length < characters.Length && !char.IsControl(character) && !char.IsSurrogate(character);

        /// <summary>Adds a character at the caret, with the same refusals as <see cref="Append"/>, and moves the caret behind it.</summary>
        public bool Insert(char character)
        {
            if (!Printable(character)) return false;
            Array.Copy(characters, Caret, characters, Caret + 1, Length - Caret);
            characters[Caret++] = character;
            Length++;
            return true;
        }

        /// <summary>Deletes the character before the caret (Backspace); false at the start.</summary>
        public bool RemoveBefore()
        {
            if (Caret == 0) return false;
            Array.Copy(characters, Caret, characters, Caret - 1, Length - Caret);
            Caret--;
            Length--;
            return true;
        }

        /// <summary>Deletes the character after the caret (Delete); false at the end.</summary>
        public bool RemoveAfter()
        {
            if (Caret >= Length) return false;
            Array.Copy(characters, Caret + 1, characters, Caret, Length - Caret - 1);
            Length--;
            return true;
        }

        /// <summary>
        /// Adds a character at the end. False when the text is full or the character is not printable: control
        /// characters, and the halves of characters such as emoji, are refused.
        /// </summary>
        public bool Append(char character)
        {
            if (!Printable(character)) return false;
            characters[Length++] = character;
            Caret = Length;
            return true;
        }

        /// <summary>Deletes the last character; false when there is none.</summary>
        public bool RemoveLast()
        {
            if (Length == 0) return false;
            Length--;
            Caret = Math.Min(Caret, Length);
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
        /// elsewhere, Back or Enter ends it, and <paramref name="submitted"/> is true for Enter. Typing adds at the caret, which a press inside
        /// the field moves; Backspace deletes before it and Delete after it. <paramref name="placeholder"/> shows while the field is empty and idle. Returns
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
                var pressed = input.WasPressed(InputButton.Pointer);
                if (!enabled || input.WasPressed(InputButton.Back) || pressed && !Track(rect))
                {
                    mine = false;
                }
                else
                {
                    // A press inside the field puts the caret between the letters it landed on.
                    if (pressed) text.MoveCaret(CaretAt(text.Text, pointer.x - rect.Min.x));
                    for (var i = 0; i < input.Typed.Count && mine; i++)
                    {
                        var typed = input.Typed[i];
                        if (typed == '\r' || typed == '\n')
                        {
                            submitted = true;
                            mine = false;
                        }
                        else if (typed == '\b' ? text.RemoveBefore() : typed == DeleteKey ? text.RemoveAfter() : text.Insert(typed))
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
            DrawField(rect, text, placeholder, mine, mine ? Colors.Button : color);
            return changed;
        }

        // What Unity reports for the Delete key.
        private const char DeleteKey = '\u007f';
        // The first character of the text the field shows, and the size it was drawn at.
        private int fieldStart;
        private float fieldScale;

        // The caret that a press at this distance from the left edge of the field means.
        private int CaretAt(ReadOnlySpan<char> text, float x)
        {
            var from = x - fieldPadding;
            var at = fieldStart;
            while (at < text.Length)
            {
                var half = font.Measure(text.Slice(at, 1), fieldScale).x * 0.5f;
                if (from < half) break;
                from -= half * 2;
                at++;
            }

            return at;
        }

        private float fieldPadding;

        private void DrawField(in Rect2D rect, TextBuffer buffer, ReadOnlySpan<char> placeholder, bool mine, uint background)
        {
            var text = buffer.Text;
            Fill(rect, background);
            var line = (rect.Max.y - rect.Min.y) * 0.5f;
            // The field that takes the keys is marked along its lower edge, whatever it lies on.
            if (mine) Fill(new Rect2D(rect.Min, new float2(rect.Max.x, rect.Min.y + line * 0.12f)), Colors.Accent);
            var scale = line / font.LineHeight;
            var padding = line * 0.4f;
            var caret = line * 0.08f;
            var room = rect.Max.x - rect.Min.x - 2 * padding - caret;
            fieldScale = scale;
            fieldPadding = padding;
            var color = Colors.Text;
            if (text.Length == 0 && !mine)
            {
                text = placeholder;
                color = color & 0x00FFFFFF | 0x80000000;
            }

            // Text too long for the field shows the part up to the caret, which is the end when nothing is being edited.
            var at = mine ? buffer.Caret : text.Length;
            var start = 0;
            while (start < at && font.Measure(text.Slice(start, at - start), scale).x > room) start++;
            var width = font.Measure(text.Slice(start, at - start), scale).x;
            if (mine) fieldStart = start;
            text = text.Slice(start);
            at -= start;
            // What lies behind the caret is shown as far as there is room.
            var shown = text.Length;
            while (shown > at && font.Measure(text.Slice(0, shown), scale).x > room) shown--;
            text = text.Slice(0, shown);

            var origin = new float2(rect.Min.x + padding, (rect.Min.y + rect.Max.y - line) * 0.5f);
            if (text.Length > 0) font.Draw(stream, text, origin, Style(line, TextAlign.Left, color));
            if (!mine || caretTime % 1 >= 0.5f) return;
            var place = origin + new float2(width, 0);
            Fill(new Rect2D(place, place + new float2(caret, line)), Colors.Text);
        }
    }
}
