using System;
using System.Collections.Generic;
using System.Text;

namespace Flint.Core
{
    /// <summary>
    /// What a game saves: values by name, and a version of the game's own to tell old saves apart. It turns into a
    /// checked binary file that is the same for the same values, so damage is noticed instead of loaded.
    /// </summary>
    public sealed class SaveData
    {
        private static readonly UTF8Encoding StrictUtf8 = new UTF8Encoding(false, true);
        private readonly Dictionary<string, Value> values = new Dictionary<string, Value>(StringComparer.Ordinal);

        /// <summary>The version of the game's save, for the game to read and migrate.</summary>
        public int Version { get; set; }

        /// <summary>Number of values.</summary>
        public int Count => values.Count;

        /// <summary>Whether there is a value under the key.</summary>
        public bool Has(string key) => values.ContainsKey(Require(key));

        /// <summary>Forgets a value. False when there was none.</summary>
        public bool Remove(string key) => values.Remove(Require(key));

        /// <summary>Forgets every value.</summary>
        public void Clear() => values.Clear();

        /// <summary>Stores a whole number.</summary>
        public void SetInt(string key, int value) => values[Require(key)] = new Value { Kind = Kind.Int, Number = value };

        /// <summary>Stores a number.</summary>
        public void SetFloat(string key, float value) => values[Require(key)] = new Value { Kind = Kind.Float, Single = value };

        /// <summary>Stores a switch.</summary>
        public void SetBool(string key, bool value) => values[Require(key)] = new Value { Kind = Kind.Bool, Number = value ? 1 : 0 };

        /// <summary>Stores text.</summary>
        public void SetString(string key, string value) =>
            values[Require(key)] = new Value { Kind = Kind.Text, Object = value ?? throw new ArgumentNullException(nameof(value)) };

        /// <summary>Stores a copy of a list of whole numbers.</summary>
        public void SetInts(string key, int[] value) => values[Require(key)] = new Value
        {
            Kind = Kind.Ints, Object = (value ?? throw new ArgumentNullException(nameof(value))).Clone(),
        };

        /// <summary>The whole number under the key, or <paramref name="fallback"/> when there is none.</summary>
        public int GetInt(string key, int fallback = 0) => TryGet(key, Kind.Int, out var value) ? value.Number : fallback;

        /// <summary>The number under the key, or <paramref name="fallback"/> when there is none.</summary>
        public float GetFloat(string key, float fallback = 0) => TryGet(key, Kind.Float, out var value) ? value.Single : fallback;

        /// <summary>The switch under the key, or <paramref name="fallback"/> when there is none.</summary>
        public bool GetBool(string key, bool fallback = false) => TryGet(key, Kind.Bool, out var value) ? value.Number != 0 : fallback;

        /// <summary>The text under the key, or <paramref name="fallback"/> when there is none.</summary>
        public string GetString(string key, string fallback = "") => TryGet(key, Kind.Text, out var value) ? (string)value.Object : fallback;

        /// <summary>A copy of the list under the key; empty when there is none.</summary>
        public int[] GetInts(string key) => TryGet(key, Kind.Ints, out var value) ? (int[])((int[])value.Object).Clone() : Array.Empty<int>();

        /// <summary>Serializes to the binary save format.</summary>
        public byte[] ToBytes() => ContentFormat.Pack(ContentFormat.SaveKind, writer =>
        {
            var keys = new string[values.Count];
            values.Keys.CopyTo(keys, 0);
            Array.Sort(keys, StringComparer.Ordinal);
            writer.Int32(Version);
            writer.Int32(keys.Length);
            foreach (var key in keys)
            {
                var value = values[key];
                writer.String(key);
                writer.Int32((int)value.Kind);
                switch (value.Kind)
                {
                    case Kind.Float:
                        writer.Single(value.Single);
                        break;
                    case Kind.Text:
                        var text = Encoding.UTF8.GetBytes((string)value.Object);
                        writer.Int32(text.Length);
                        writer.Bytes(text);
                        break;
                    case Kind.Ints:
                        var numbers = (int[])value.Object;
                        writer.Int32(numbers.Length);
                        foreach (var number in numbers) writer.Int32(number);
                        break;
                    default:
                        writer.Int32(value.Number);
                        break;
                }
            }
        });

        /// <summary>Reads the binary save format. Throws <see cref="FlintAssetException"/> for anything malformed.</summary>
        public static SaveData Load(byte[] bytes)
        {
            if (bytes == null) throw new ArgumentNullException(nameof(bytes));
            var reader = ContentFormat.Open(bytes, ContentFormat.SaveKind);
            var data = new SaveData { Version = reader.Int32() };
            // A key of one byte, a kind and at least an empty value.
            var count = reader.Count("value", 11);
            for (var i = 0; i < count; i++)
            {
                var key = reader.String();
                if (key.Length == 0 || data.values.ContainsKey(key))
                    throw new FlintAssetException($"Value {i} has no key of its own.");
                var value = new Value { Kind = (Kind)reader.Int32() };
                switch (value.Kind)
                {
                    case Kind.Int:
                    case Kind.Bool:
                        value.Number = reader.Int32();
                        break;
                    case Kind.Float:
                        value.Single = reader.Single();
                        break;
                    case Kind.Text:
                        try
                        {
                            value.Object = StrictUtf8.GetString(reader.Bytes(reader.Count("text byte", 1)));
                        }
                        catch (ArgumentException exception)
                        {
                            throw new FlintAssetException($"The text of '{key}' is not valid UTF-8.", exception);
                        }

                        break;
                    case Kind.Ints:
                        var numbers = new int[reader.Count("number", 4)];
                        for (var n = 0; n < numbers.Length; n++) numbers[n] = reader.Int32();
                        value.Object = numbers;
                        break;
                    default:
                        throw new FlintAssetException($"'{key}' is of unknown kind {(int)value.Kind}.");
                }

                data.values.Add(key, value);
            }

            reader.End();
            return data;
        }

        private bool TryGet(string key, Kind kind, out Value value) => values.TryGetValue(Require(key), out value) && value.Kind == kind;

        private static string Require(string key) =>
            string.IsNullOrEmpty(key) ? throw new ArgumentException("A saved value needs a key.", nameof(key)) : key;

        private enum Kind
        {
            Int = 1,
            Float = 2,
            Bool = 3,
            Text = 4,
            Ints = 5,
        }

        private struct Value
        {
            public Kind Kind;
            public int Number;
            public float Single;
            public object Object;
        }
    }
}
