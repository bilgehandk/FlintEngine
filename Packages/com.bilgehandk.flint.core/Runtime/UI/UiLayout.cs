using System;
using System.Collections.Generic;
using Unity.Mathematics;

namespace Flint.Core
{
    /// <summary>What an element of an interface layout is drawn as.</summary>
    public enum UiElementKind
    {
        /// <summary>A filled rectangle that blocks the pointer.</summary>
        Panel,
        /// <summary>Text.</summary>
        Label,
        /// <summary>Its value as a whole number.</summary>
        Number,
        /// <summary>A button with a text.</summary>
        Button,
        /// <summary>A switch with a text; its value is 0 or 1.</summary>
        Toggle,
        /// <summary>A value from 0 to 1 that the player drags.</summary>
        Slider,
        /// <summary>A bar filled by its value from 0 to 1.</summary>
        Bar,
    }

    /// <summary>One element of an interface layout. Sizes are in hundredths of the view height, as in <see cref="Ui"/>.</summary>
    public struct UiElement
    {
        /// <summary>Text height of an element that names none.</summary>
        public const float DefaultTextHeight = 5;

        /// <summary>Unique name, for game code to find it.</summary>
        public string Name;
        /// <summary>What it is.</summary>
        public UiElementKind Kind;
        /// <summary>The place of the safe area it is attached to.</summary>
        public UiAnchor Anchor;
        /// <summary>Width and height.</summary>
        public float2 Size;
        /// <summary>Movement from the anchor, to the right and up.</summary>
        public float2 Offset;
        /// <summary>The text of labels, buttons and toggles.</summary>
        public string Text;
        /// <summary>Line height of labels and numbers.</summary>
        public float TextHeight;
        /// <summary>Color of a panel, of text or of the filled part of a bar; null takes the widget colors.</summary>
        public uint? Color;
        /// <summary>The value it starts with.</summary>
        public float Value;
    }

    /// <summary>
    /// A screen of interface designed ahead of time: a list of widgets that <see cref="Draw"/> hands to a
    /// <see cref="Ui"/> in order. The layout never changes; the values the player changes live in an array of the caller.
    /// </summary>
    public sealed class UiLayout
    {
        // Two string lengths, four integers and six numbers.
        private const int SmallestElement = 2 * sizeof(ushort) + 4 * sizeof(int) + 6 * sizeof(float);

        private readonly UiElement[] elements;

        /// <summary>Creates a layout. Names must be unique, sizes and text heights positive, all numbers finite.</summary>
        public UiLayout(IReadOnlyList<UiElement> elements)
        {
            if (elements == null) throw new ArgumentNullException(nameof(elements));
            this.elements = new UiElement[elements.Count];
            var names = new HashSet<string>(StringComparer.Ordinal);
            for (var i = 0; i < elements.Count; i++)
            {
                var element = elements[i];
                if (string.IsNullOrEmpty(element.Name)) throw new ArgumentException($"Element {i} has no name.");
                if (!names.Add(element.Name)) throw new ArgumentException($"Element name '{element.Name}' appears twice.");
                if ((uint)element.Kind > (uint)UiElementKind.Bar) throw new ArgumentException($"'{element.Name}' has an unknown kind.");
                if ((uint)element.Anchor > (uint)UiAnchor.BottomRight) throw new ArgumentException($"'{element.Name}' has an unknown anchor.");
                if (!math.all(math.isfinite(element.Size) & element.Size > 0))
                    throw new ArgumentException($"'{element.Name}' needs a positive size.");
                if (!(element.TextHeight > 0) || float.IsInfinity(element.TextHeight))
                    throw new ArgumentException($"'{element.Name}' needs a positive text height.");
                if (!math.all(math.isfinite(element.Offset)) || !math.isfinite(element.Value))
                    throw new ArgumentException($"'{element.Name}' has an offset or value that is not finite.");
                element.Text ??= string.Empty;
                this.elements[i] = element;
            }

            Elements = Array.AsReadOnly(this.elements);
        }

        /// <summary>The elements in drawing order.</summary>
        public IReadOnlyList<UiElement> Elements { get; }
        /// <summary>Number of elements.</summary>
        public int Count => elements.Length;

        /// <summary>The position of the element with this name, or -1.</summary>
        public int IndexOf(string name)
        {
            for (var i = 0; i < elements.Length; i++)
                if (elements[i].Name == name) return i;
            return -1;
        }

        /// <summary>A new array holding the starting value of every element.</summary>
        public float[] CreateValues()
        {
            var values = new float[elements.Length];
            for (var i = 0; i < values.Length; i++) values[i] = elements[i].Value;
            return values;
        }

        /// <summary>
        /// Draws every element between <see cref="Ui.Begin"/> and <see cref="Ui.End"/>. <paramref name="values"/> has one
        /// entry per element and receives what the player changes. Returns the position of the button that was clicked or
        /// of the toggle or slider that changed, or -1. The widgets use the ids <paramref name="firstId"/> and following.
        /// Nothing is allocated.
        /// </summary>
        public int Draw(Ui ui, Span<float> values, int firstId = 1)
        {
            if (ui == null) throw new ArgumentNullException(nameof(ui));
            if (values.Length < elements.Length)
                throw new ArgumentException($"The layout needs {elements.Length} values, not {values.Length}.", nameof(values));
            var acted = -1;
            var theme = ui.Colors;
            for (var i = 0; i < elements.Length; i++)
            {
                ref readonly var element = ref elements[i];
                var rect = ui.Place(element.Anchor, element.Size, element.Offset);
                var id = firstId + i;
                switch (element.Kind)
                {
                    case UiElementKind.Panel:
                        ui.Panel(rect, element.Color);
                        break;
                    case UiElementKind.Label:
                        ui.Label(rect, element.Text.AsSpan(), element.TextHeight, TextAlign.Center, element.Color ?? theme.Text);
                        break;
                    case UiElementKind.Number:
                        ui.Number(rect, (long)math.round(values[i]), element.TextHeight, TextAlign.Center, element.Color ?? theme.Text);
                        break;
                    case UiElementKind.Button:
                        if (ui.Button(id, rect, element.Text.AsSpan())) acted = i;
                        break;
                    case UiElementKind.Toggle:
                        var on = values[i] > 0.5f;
                        if (ui.Toggle(id, rect, element.Text.AsSpan(), ref on))
                        {
                            values[i] = on ? 1 : 0;
                            acted = i;
                        }

                        break;
                    case UiElementKind.Slider:
                        if (ui.Slider(id, rect, ref values[i])) acted = i;
                        break;
                    default:
                        ui.Bar(rect, values[i], element.Color ?? theme.Accent);
                        break;
                }
            }

            return acted;
        }

        /// <summary>Serializes to the binary layout format.</summary>
        public byte[] ToBytes() => ContentFormat.Pack(ContentFormat.UiKind, writer =>
        {
            writer.Int32(elements.Length);
            foreach (var element in elements)
            {
                writer.String(element.Name);
                writer.Int32((int)element.Kind);
                writer.Int32((int)element.Anchor);
                writer.Single(element.Size.x);
                writer.Single(element.Size.y);
                writer.Single(element.Offset.x);
                writer.Single(element.Offset.y);
                writer.String(element.Text);
                writer.Single(element.TextHeight);
                writer.Int32(element.Color.HasValue ? 1 : 0);
                writer.Int32(unchecked((int)(element.Color ?? 0)));
                writer.Single(element.Value);
            }
        });

        /// <summary>Reads the binary layout format. Throws <see cref="FlintAssetException"/> for anything malformed.</summary>
        public static UiLayout Load(byte[] bytes)
        {
            if (bytes == null) throw new ArgumentNullException(nameof(bytes));
            var reader = ContentFormat.Open(bytes, ContentFormat.UiKind);
            var elements = new UiElement[reader.Count("element", SmallestElement)];
            for (var i = 0; i < elements.Length; i++)
            {
                var element = new UiElement
                {
                    Name = reader.String(),
                    Kind = (UiElementKind)reader.Int32(),
                    Anchor = (UiAnchor)reader.Int32(),
                    Size = new float2(reader.Single(), reader.Single()),
                    Offset = new float2(reader.Single(), reader.Single()),
                    Text = reader.String(),
                    TextHeight = reader.Single(),
                };
                var colored = reader.Int32() != 0;
                var color = unchecked((uint)reader.Int32());
                if (colored) element.Color = color;
                element.Value = reader.Single();
                elements[i] = element;
            }

            reader.End();
            try
            {
                return new UiLayout(elements);
            }
            catch (ArgumentException exception)
            {
                throw new FlintAssetException(exception.Message, exception);
            }
        }
    }
}
