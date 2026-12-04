using System;
using System.Globalization;
using UnityEngine;
using UnityEngine.UIElements;

namespace Flint.Studio
{
    /// <summary>
    /// A colour as a swatch and its hexadecimal text, <c>#RRGGBB</c> or <c>#RRGGBBAA</c>: what the application shows
    /// where the Unity editor has its colour picker.
    /// </summary>
    internal class ColorInput : BaseField<Color>
    {
        private readonly VisualElement swatch;
        private readonly TextField text;
        private bool alpha = true;

        public ColorInput() : this(null) { }

        public ColorInput(string label) : base(label, new VisualElement())
        {
            var input = this.Q(className: inputUssClassName);
            input.style.flexDirection = FlexDirection.Row;
            swatch = new VisualElement { name = "swatch" };
            swatch.AddToClassList("color-swatch");
            text = new TextField { name = "hex", isDelayed = true };
            text.style.flexGrow = 1;
            text.RegisterValueChangedCallback(e =>
            {
                // The field inside must not look like a change of the colour.
                e.StopPropagation();
                if (TryParse(e.newValue, out var color)) value = color;
                else Draw();
            });
            input.Add(swatch);
            input.Add(text);
            SetValueWithoutNotify(Color.white);
        }

        /// <summary>Whether the opacity is written and read.</summary>
        public bool showAlpha
        {
            get => alpha;
            set
            {
                alpha = value;
                Draw();
            }
        }

        public override void SetValueWithoutNotify(Color newValue)
        {
            base.SetValueWithoutNotify(newValue);
            Draw();
        }

        protected override void UpdateMixedValueContent()
        {
            if (showMixedValue) text.SetValueWithoutNotify("—");
            else Draw();
        }

        public static string Format(Color color, bool withAlpha) =>
            "#" + (withAlpha ? ColorUtility.ToHtmlStringRGBA(color) : ColorUtility.ToHtmlStringRGB(color));

        public static bool TryParse(string written, out Color color)
        {
            color = default;
            var digits = (written ?? string.Empty).Trim().TrimStart('#');
            if (digits.Length != 6 && digits.Length != 8) return false;
            if (!uint.TryParse(digits, NumberStyles.AllowHexSpecifier, CultureInfo.InvariantCulture, out var number)) return false;
            if (digits.Length == 6) number = number << 8 | 0xFF;
            color = new Color32((byte)(number >> 24), (byte)(number >> 16), (byte)(number >> 8), (byte)number);
            return true;
        }

        private void Draw()
        {
            if (text == null) return;
            swatch.style.backgroundColor = value;
            text.SetValueWithoutNotify(Format(value, alpha));
        }
    }
}
