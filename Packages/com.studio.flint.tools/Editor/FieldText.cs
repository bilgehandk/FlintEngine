#if UNITY_EDITOR || FLINT_STUDIO_APP
using System;
using System.Globalization;
using Unity.Mathematics;

namespace Flint.Tools
{
    /// <summary>The text a debugger shows for a field's value, and the way back. Numbers use a point in every language.</summary>
    public static class FieldText
    {
        /// <summary>Whether <see cref="TryParse"/> knows the type.</summary>
        public static bool CanEdit(Type type) => type.IsEnum || type == typeof(string) || type == typeof(bool) || IsNumber(type)
            || type == typeof(float2) || type == typeof(float3) || type == typeof(float4) || type == typeof(int2);

        /// <summary>A value as text; vectors as their parts with commas.</summary>
        public static string Format(object value) => value switch
        {
            null => "null",
            float2 v => Join(v.x, v.y),
            float3 v => Join(v.x, v.y, v.z),
            float4 v => Join(v.x, v.y, v.z, v.w),
            int2 v => Join(v.x, v.y),
            IFormattable number => number.ToString(null, CultureInfo.InvariantCulture),
            _ => value.ToString(),
        };

        /// <summary>Reads a value of a type from its text; false when the text does not fit.</summary>
        public static bool TryParse(Type type, string text, out object value)
        {
            value = null;
            if (text == null || !CanEdit(type)) return false;
            if (type == typeof(string)) value = text;
            else if (type.IsEnum)
            {
                if (!Enum.IsDefined(type, text)) return false;
                value = Enum.Parse(type, text);
            }
            else if (type == typeof(bool))
            {
                if (!bool.TryParse(text, out var flag)) return false;
                value = flag;
            }
            else if (IsNumber(type)) return TryNumber(type, text, out value);
            else
            {
                var whole = type == typeof(int2);
                var count = type == typeof(float3) ? 3 : type == typeof(float4) ? 4 : 2;
                var parts = text.Split(',');
                if (parts.Length != count) return false;
                var v = new float4();
                var i2 = new int2();
                for (var i = 0; i < count; i++)
                {
                    if (!TryNumber(whole ? typeof(int) : typeof(float), parts[i], out var part)) return false;
                    if (whole) i2[i] = (int)part;
                    else v[i] = (float)part;
                }

                value = whole ? i2 : count == 2 ? v.xy : count == 3 ? v.xyz : (object)v;
            }

            return true;
        }

        private static bool IsNumber(Type type) => type == typeof(int) || type == typeof(uint) || type == typeof(short)
            || type == typeof(ushort) || type == typeof(byte) || type == typeof(long) || type == typeof(float) || type == typeof(double);

        private static bool TryNumber(Type type, string text, out object value)
        {
            try
            {
                value = Convert.ChangeType(text.Trim(), type, CultureInfo.InvariantCulture);
                return true;
            }
            catch (Exception exception) when (exception is FormatException || exception is OverflowException)
            {
                value = null;
                return false;
            }
        }

        private static string Join(params float[] parts) =>
            string.Join(", ", Array.ConvertAll(parts, p => p.ToString(CultureInfo.InvariantCulture)));

        private static string Join(params int[] parts) =>
            string.Join(", ", Array.ConvertAll(parts, p => p.ToString(CultureInfo.InvariantCulture)));
    }
}
#endif
