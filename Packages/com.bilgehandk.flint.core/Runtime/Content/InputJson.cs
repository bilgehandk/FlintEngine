using System;
using System.Collections.Generic;

namespace Flint.Core
{
    /// <summary>Compiles the human readable input map to the binary one.</summary>
    /// <remarks>
    /// <c>{ "format": "flint.input", "version": 1, "actions": [ { "name": "jump", "keys": ["Space", "JoystickButton0"] } ] }</c>.
    /// A name of an <see cref="InputButton"/> gives that button its keys; any other name is an action of the game's own.
    /// </remarks>
    public static class InputJson
    {
        /// <summary>Compiles a map. <paramref name="isKey"/> says which key names the platform knows.</summary>
        public static byte[] Compile(string json, Func<string, bool> isKey = null) => Parse(json, isKey).ToBytes();

        /// <summary>Reads the map of a text. Errors name the line.</summary>
        public static InputMap Parse(string json, Func<string, bool> isKey = null)
        {
            var root = JsonDocument.Open(json, "flint.input", "actions");
            var names = new List<string>();
            var keys = new List<IReadOnlyList<string>>();
            foreach (var item in JsonDocument.Require(root, "actions", JsonKind.Array).Items)
            {
                JsonDocument.RequireKeys(item, "an action", "name", "keys");
                names.Add(JsonDocument.Require(item, "name", JsonKind.String).Text);
                var list = new List<string>();
                foreach (var key in JsonDocument.Require(item, "keys", JsonKind.Array).Items)
                {
                    if (key.Kind != JsonKind.String) throw new FlintAssetException($"Line {key.Line}: a key is written as its name.");
                    if (isKey != null && !isKey(key.Text)) throw new FlintAssetException($"Line {key.Line}: there is no key '{key.Text}'.");
                    list.Add(key.Text);
                }

                keys.Add(list);
            }

            return new InputMap(names, keys);
        }
    }
}
