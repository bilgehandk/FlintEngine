using System;

namespace Flint.Core
{
    /// <summary>Compiles the human readable font format to the binary one.</summary>
    /// <remarks>
    /// <c>{ "format": "flint.font", "version": 1, "sheet": "digits", "characters": ["01234", "56789"],
    /// "advance": 0.8, "lineHeight": 1.2 }</c>.
    /// </remarks>
    public static class FontJson
    {
        /// <summary>Compiles a font description. Errors name the line.</summary>
        public static byte[] Compile(string json)
        {
            var root = JsonDocument.Open(json, "flint.font", "sheet", "characters", "advance", "lineHeight");
            var sheet = JsonDocument.Require(root, "sheet", JsonKind.String).Text;
            var items = JsonDocument.Require(root, "characters", JsonKind.Array).Items;
            var rows = new string[items.Count];
            for (var i = 0; i < rows.Length; i++)
                rows[i] = items[i].Kind == JsonKind.String
                    ? items[i].Text
                    : throw new FlintAssetException($"Line {items[i].Line}: \"characters\" must be a list of strings.");

            var advance = JsonDocument.Positive(root, "advance", 1);
            var lineHeight = JsonDocument.Positive(root, "lineHeight", 1);
            try
            {
                return new FontAsset(sheet, rows, advance, lineHeight).ToBytes();
            }
            catch (ArgumentException exception)
            {
                throw new FlintAssetException(exception.Message, exception);
            }
        }
    }
}
