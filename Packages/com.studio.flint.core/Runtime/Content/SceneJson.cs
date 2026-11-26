using System;
using System.Collections.Generic;
using System.Globalization;
using System.Reflection;

namespace Flint.Core
{
    /// <summary>
    /// Compiles the human readable scene format to the binary one. It uses reflection, so it belongs in tools
    /// and development builds; releases ship the binary result.
    /// </summary>
    /// <remarks>
    /// <c>{ "format": "flint.scene", "version": 1, "entities": [ { "name": "a", "components": { "flint.position": { "Value": [1, 2] } } } ] }</c>.
    /// Component fields use their C# names. Entities and sprites are referred to by name or null, enums by name
    /// ("A|B" for flags), colors in uint fields also as "#RRGGBB" or "#RRGGBBAA", vectors as arrays, objects
    /// or one number for all parts.
    /// </remarks>
    public static class SceneJson
    {
        private const string Format = "flint.scene";
        private const int FormatVersion = 1;

        /// <summary>Compiles a scene. Errors name the entity, component and field, or the line.</summary>
        public static byte[] Compile(string json, ComponentSchema schema)
        {
            if (json == null) throw new ArgumentNullException(nameof(json));
            if (schema == null) throw new ArgumentNullException(nameof(schema));

            var root = JsonParser.Parse(json);
            RequireKeys(root, "the document", "format", "version", "entities");
            if (root.Member("format")?.Text != Format) throw new FlintAssetException($"\"format\" must be \"{Format}\".");
            if (root.Member("version")?.Text != FormatVersion.ToString(CultureInfo.InvariantCulture))
                throw new FlintAssetException($"Only scene version {FormatVersion} is supported.");
            var entities = root.Member("entities");
            if (entities?.Kind != JsonKind.Array) throw new FlintAssetException("\"entities\" must be an array.");

            // Names first, so that references may point forwards.
            var builder = new SceneBuilder(schema);
            var names = new Dictionary<string, int>(StringComparer.Ordinal);
            foreach (var entity in entities.Items)
            {
                RequireKeys(entity, $"the entity on line {entity.Line}", "name", "components");
                var name = entity.Member("name");
                if (name != null && name.Kind != JsonKind.String)
                    throw new FlintAssetException($"Line {name.Line}: an entity name must be a string.");
                if (name != null && names.ContainsKey(name.Text))
                    throw new FlintAssetException($"Line {name.Line}: entity name '{name.Text}' is used twice.");
                var index = builder.AddEntity(name?.Text);
                if (!string.IsNullOrEmpty(name?.Text)) names.Add(name.Text, index);
            }

            var context = new Context(builder, names);
            for (var index = 0; index < entities.Items.Count; index++)
            {
                var components = entities.Items[index].Member("components");
                if (components == null) continue;
                if (components.Kind != JsonKind.Object)
                    throw new FlintAssetException($"Line {components.Line}: \"components\" must be an object.");
                foreach (var component in components.Members)
                {
                    var where = $"Line {component.Value.Line}, entity {index}, component '{component.Key}'";
                    var entry = schema.Find(component.Key)
                                ?? throw new FlintAssetException($"{where}: not in the schema.");
                    var boxed = context.Read(component.Value, entry.Type, entry.CreateDefault(), where);
                    builder.SetRaw(index, entry, entry.Unbox(boxed));
                }
            }

            return builder.ToBytes();
        }

        private static void RequireKeys(JsonValue value, string what, params string[] allowed)
        {
            if (value.Kind != JsonKind.Object) throw new FlintAssetException($"Line {value.Line}: {what} must be an object.");
            foreach (var member in value.Members)
                if (Array.IndexOf(allowed, member.Key) < 0)
                    throw new FlintAssetException($"Line {member.Value.Line}: unknown key '{member.Key}' in {what}.");
        }

        private readonly struct Context
        {
            private readonly SceneBuilder builder;
            private readonly Dictionary<string, int> names;

            public Context(SceneBuilder builder, Dictionary<string, int> names)
            {
                this.builder = builder;
                this.names = names;
            }

            /// <summary>Converts a JSON value to <paramref name="type"/>, starting from <paramref name="current"/> for objects.</summary>
            public object Read(JsonValue value, Type type, object current, string where)
            {
                if (type == typeof(SpriteId))
                {
                    if (value.Kind == JsonKind.Null) return default(SpriteId);
                    if (value.Kind != JsonKind.String || value.Text.Length == 0)
                        throw Fail(where, "expected a sprite name or null");
                    return builder.Sprite(value.Text);
                }

                if (type == typeof(Entity))
                {
                    if (value.Kind == JsonKind.Null) return Entity.Null;
                    if (value.Kind != JsonKind.String || !names.TryGetValue(value.Text, out var index))
                        throw Fail(where, $"there is no entity called '{value.Text}'");
                    return builder.Reference(index);
                }

                if (type.IsEnum) return ReadEnum(value, type, where);
                if (type == typeof(bool))
                    return value.Kind == JsonKind.Boolean ? value.Boolean : throw Fail(where, "expected true or false");
                if (type.IsPrimitive) return ReadNumber(value, type, where);
                return ReadStruct(value, type, current, where);
            }

            private object ReadStruct(JsonValue value, Type type, object current, string where)
            {
                var fields = type.GetFields(BindingFlags.Instance | BindingFlags.Public);
                var vector = type.Namespace == "Unity.Mathematics" && fields.Length > 0 && fields[0].Name == "x";
                if (vector && value.Kind != JsonKind.Object)
                {
                    // Vector fields are x, y, z, w in order.
                    if (value.Kind == JsonKind.Array && value.Items.Count != fields.Length)
                        throw Fail(where, $"expected {fields.Length} numbers");
                    for (var i = 0; i < fields.Length; i++)
                    {
                        var item = value.Kind == JsonKind.Array ? value.Items[i] : value;
                        fields[i].SetValue(current, Read(item, fields[i].FieldType, null, where));
                    }

                    return current;
                }

                if (value.Kind != JsonKind.Object) throw Fail(where, "expected an object");
                foreach (var member in value.Members)
                {
                    var field = type.GetField(member.Key, BindingFlags.Instance | BindingFlags.Public)
                                ?? throw Fail(where, $"{type.Name} has no field '{member.Key}'");
                    var read = Read(member.Value, field.FieldType, field.GetValue(current), $"{where}, field '{member.Key}'");
                    field.SetValue(current, read);
                }

                return current;
            }

            private static object ReadEnum(JsonValue value, Type type, string where)
            {
                var underlying = Enum.GetUnderlyingType(type);
                if (value.Kind == JsonKind.Number) return Enum.ToObject(type, ReadNumber(value, underlying, where));
                if (value.Kind != JsonKind.String) throw Fail(where, "expected an enum name or number");
                var combined = 0L;
                var parts = value.Text.Split('|');
                if (parts.Length > 1 && !type.IsDefined(typeof(FlagsAttribute), false))
                    throw Fail(where, $"{type.Name} is not a flags enum");
                foreach (var part in parts)
                {
                    var name = part.Trim();
                    if (Array.IndexOf(Enum.GetNames(type), name) < 0) throw Fail(where, $"{type.Name} has no value '{name}'");
                    combined |= Convert.ToInt64(Enum.Parse(type, name), CultureInfo.InvariantCulture);
                }

                return Enum.ToObject(type, combined);
            }

            private static object ReadNumber(JsonValue value, Type type, string where)
            {
                if (type == typeof(uint) && value.Kind == JsonKind.String) return ReadColor(value.Text, where);
                if (value.Kind != JsonKind.Number) throw Fail(where, "expected a number");
                const NumberStyles integer = NumberStyles.AllowLeadingSign;
                var culture = CultureInfo.InvariantCulture;
                var text = value.Text;
                if (type == typeof(float) || type == typeof(double))
                {
                    // Out of range text parses to infinity on some runtimes and fails on others; both are errors.
                    if (!double.TryParse(text, NumberStyles.Float, culture, out var number) || double.IsInfinity(number)
                        || type == typeof(float) && float.IsInfinity((float)number))
                        throw Fail(where, $"{text} is out of range");
                    return type == typeof(float) ? (object)(float)number : number;
                }

                if (type == typeof(int) && int.TryParse(text, integer, culture, out var i32)) return i32;
                if (type == typeof(uint) && uint.TryParse(text, integer, culture, out var u32)) return u32;
                if (type == typeof(short) && short.TryParse(text, integer, culture, out var i16)) return i16;
                if (type == typeof(ushort) && ushort.TryParse(text, integer, culture, out var u16)) return u16;
                if (type == typeof(byte) && byte.TryParse(text, integer, culture, out var u8)) return u8;
                if (type == typeof(sbyte) && sbyte.TryParse(text, integer, culture, out var i8)) return i8;
                if (type == typeof(long) && long.TryParse(text, integer, culture, out var i64)) return i64;
                if (type == typeof(ulong) && ulong.TryParse(text, integer, culture, out var u64)) return u64;
                throw Fail(where, $"{text} is not a valid {type.Name}");
            }

            // Packs "#RRGGBB[AA]" with red in the lowest byte, the layout of vertex colors.
            private static uint ReadColor(string text, string where)
            {
                if ((text.Length != 7 && text.Length != 9) || text[0] != '#'
                    || !uint.TryParse(text.Substring(1), NumberStyles.AllowHexSpecifier, CultureInfo.InvariantCulture, out var rgba))
                    throw Fail(where, $"'{text}' is not a #RRGGBB or #RRGGBBAA color");
                if (text.Length == 7) rgba = (rgba << 8) | 0xFF;
                return (rgba >> 24) | ((rgba >> 8) & 0xFF00) | ((rgba << 8) & 0xFF0000) | (rgba << 24);
            }

            private static FlintAssetException Fail(string where, string message) => new FlintAssetException($"{where}: {message}.");
        }
    }
}
