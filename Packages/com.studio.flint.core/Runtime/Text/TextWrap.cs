using System;

namespace Flint.Core
{
    /// <summary>Breaks text into lines of a number of characters, at spaces where it can, without allocating.</summary>
    public static class TextWrap
    {
        /// <summary>
        /// Gives the next line starting at <paramref name="position"/> and advances it; false when the text is used up.
        /// Newlines always break, trailing spaces are left out and a word longer than a line is cut.
        /// </summary>
        public static bool Next(ReadOnlySpan<char> text, ref int position, int width, out int start, out int length)
        {
            start = position;
            length = 0;
            if (position >= text.Length) return false;
            width = Math.Max(width, 1);

            var newline = position;
            while (newline < text.Length && text[newline] != '\n') newline++;
            int end, next;
            if (newline - position <= width)
            {
                end = newline;
                next = newline + 1;
            }
            else
            {
                end = position + width;
                while (end > position && text[end] != ' ') end--;
                if (end == position) end = position + width;
                next = end;
                while (next < text.Length && text[next] == ' ') next++;
                // The break already ends the line that this newline would end.
                if (next < text.Length && text[next] == '\n') next++;
            }

            while (end > position && text[end - 1] == ' ') end--;
            length = end - start;
            position = next;
            return true;
        }
    }
}
