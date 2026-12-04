using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Reflection;
using Unity.Mathematics;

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
    /// or one number for all parts. An entity may instead link to a prefab, a scene of one entity in a file of its
    /// own: <c>{ "name": "b", "prefab": "coin", "components": { ... }, "removed": [ "flint.collider" ] }</c>. It has
    /// the prefab's components, without those removed, with the written fields laid over them; references the prefab
    /// makes to itself mean the new entity. A sprite's layer may be a name of the project's <see cref="SortingLayers"/>.
    /// </remarks>
    public static class SceneJson
    {
        private const string Format = "flint.scene";
        private const int FormatVersion = 1;

        /// <summary>The prefab files of a folder, by name, for <see cref="Compile"/>; null where there is no such file.</summary>
        public static Func<string, string> PrefabsIn(string folder)
        {
            if (folder == null) throw new ArgumentNullException(nameof(folder));
            return name =>
            {
                var path = Path.Combine(folder, name + ".prefab.json");
                return File.Exists(path) ? File.ReadAllText(path) : null;
            };
        }

        /// <summary>
        /// Compiles a scene. Errors name the entity, component and field, or the line. <paramref name="prefabs"/> gives
        /// the text of a prefab file by its name, and is needed only by scenes that link to one. <paramref name="layers"/>
        /// resolves layers that are written as names.
        /// </summary>
        public static byte[] Compile(string json, ComponentSchema schema, Func<string, string> prefabs = null, SortingLayers layers = null)
        {
            if (json == null) throw new ArgumentNullException(nameof(json));
            if (schema == null) throw new ArgumentNullException(nameof(schema));

            var entities = Entities(JsonParser.Parse(json));

            // Names first, so that references may point forwards.
            var builder = new SceneBuilder(schema);
            var names = new Dictionary<string, int>(StringComparer.Ordinal);
            var loaded = new Dictionary<string, Prefab>(StringComparer.Ordinal);
            var links = new List<Prefab>(entities.Items.Count);
            foreach (var entity in entities.Items)
            {
                RequireKeys(entity, $"the entity on line {entity.Line}", "name", "components", "prefab", "removed");
                links.Add(Link(entity, prefabs, loaded));
                var name = entity.Member("name");
                if (name != null && name.Kind != JsonKind.String)
                    throw new FlintAssetException($"Line {name.Line}: an entity name must be a string.");
                if (name != null && names.ContainsKey(name.Text))
                    throw new FlintAssetException($"Line {name.Line}: entity name '{name.Text}' is used twice.");
                var index = builder.AddEntity(name?.Text);
                if (!string.IsNullOrEmpty(name?.Text)) names.Add(name.Text, index);
            }

            layers ??= SortingLayers.None;
            var context = new Context(builder, names, false, layers);
            for (var index = 0; index < entities.Items.Count; index++)
            {
                var entity = entities.Items[index];
                var written = Components(entity);
                var prefab = links[index];
                var removed = Removed(entity, prefab != null, written);
                if (prefab != null)
                {
                    // What the prefab names itself is this entity here; its other references lead nowhere.
                    var inside = new Context(builder, prefab.Self(index), true, layers);
                    foreach (var component in Members(prefab.Components))
                    {
                        if (removed.Contains(component.Key)) continue;
                        var entry = Known(schema, component.Key, $"Prefab '{prefab.Name}', component '{component.Key}'");
                        var boxed = inside.Read(component.Value, entry.Type, entry.CreateDefault(),
                            $"Prefab '{prefab.Name}', component '{component.Key}'");
                        var over = written?.Member(component.Key);
                        if (over != null) boxed = context.Read(over, entry.Type, boxed, Where(over, index, component.Key));
                        builder.SetRaw(index, entry, entry.Unbox(boxed));
                    }
                }

                foreach (var component in Members(written))
                {
                    if (prefab?.Components?.Member(component.Key) != null) continue;
                    var where = Where(component.Value, index, component.Key);
                    var entry = Known(schema, component.Key, where);
                    var boxed = context.Read(component.Value, entry.Type, entry.CreateDefault(), where);
                    builder.SetRaw(index, entry, entry.Unbox(boxed));
                }
            }

            return builder.ToBytes();
        }

        private static string Where(JsonValue component, int index, string key) =>
            $"Line {component.Line}, entity {index}, component '{key}'";

        private static ComponentEntry Known(ComponentSchema schema, string key, string where) =>
            schema.Find(key) ?? throw new FlintAssetException($"{where}: not in the schema.");

        private static IReadOnlyList<KeyValuePair<string, JsonValue>> Members(JsonValue components) =>
            components == null ? (IReadOnlyList<KeyValuePair<string, JsonValue>>)Array.Empty<KeyValuePair<string, JsonValue>>() : components.Members;

        private static JsonValue Components(JsonValue entity)
        {
            var components = entity.Member("components");
            if (components != null && components.Kind != JsonKind.Object)
                throw new FlintAssetException($"Line {components.Line}: \"components\" must be an object.");
            return components;
        }

        private static HashSet<string> Removed(JsonValue entity, bool linked, JsonValue written)
        {
            var removed = new HashSet<string>(StringComparer.Ordinal);
            var list = entity.Member("removed");
            if (list == null) return removed;
            if (!linked) throw new FlintAssetException($"Line {list.Line}: only an entity with a prefab may have \"removed\".");
            if (list.Kind != JsonKind.Array || list.Items.Exists(item => item.Kind != JsonKind.String))
                throw new FlintAssetException($"Line {list.Line}: \"removed\" must be an array of component keys.");
            foreach (var item in list.Items)
            {
                if (written?.Member(item.Text) != null)
                    throw new FlintAssetException($"Line {item.Line}: '{item.Text}' is both written and removed.");
                removed.Add(item.Text);
            }

            return removed;
        }

        // The prefab an entity links to, each file read once; null for an entity of its own.
        private static Prefab Link(JsonValue entity, Func<string, string> prefabs, Dictionary<string, Prefab> loaded)
        {
            var link = entity.Member("prefab");
            if (link == null) return null;
            var name = link.Text;
            if (link.Kind != JsonKind.String || name.Length == 0 || name.IndexOfAny(new[] { '/', '\\' }) >= 0)
                throw new FlintAssetException($"Line {link.Line}: that is not a prefab name.");
            if (loaded.TryGetValue(name, out var found)) return found;
            var json = prefabs?.Invoke(name)
                       ?? throw new FlintAssetException($"Line {link.Line}: there is no prefab '{name}'.");
            try
            {
                found = Prefab.Parse(name, json);
            }
            catch (FlintAssetException exception)
            {
                throw new FlintAssetException($"Prefab '{name}': {exception.Message}");
            }

            loaded.Add(name, found);
            return found;
        }

        // A scene file of one entity.
        private sealed class Prefab
        {
            private string self;

            public string Name { get; private set; }
            public JsonValue Components { get; private set; }

            public static Prefab Parse(string name, string json)
            {
                var entities = Entities(JsonParser.Parse(json));
                if (entities.Items.Count != 1) throw new FlintAssetException($"A prefab holds one entity; this file has {entities.Items.Count}.");
                var entity = entities.Items[0];
                RequireKeys(entity, $"the entity on line {entity.Line}", "name", "components");
                return new Prefab { Name = name, self = entity.Member("name")?.Text, Components = SceneJson.Components(entity) };
            }

            // The references of the prefab's entity: only its own name leads somewhere, to the entity at `index`.
            public Dictionary<string, int> Self(int index)
            {
                var names = new Dictionary<string, int>(StringComparer.Ordinal);
                if (!string.IsNullOrEmpty(self)) names.Add(self, index);
                return names;
            }
        }

        // The entity list of a scene document, after its header has been checked.
        private static JsonValue Entities(JsonValue root)
        {
            RequireKeys(root, "the document", "format", "version", "entities");
            if (root.Member("format")?.Text != Format) throw new FlintAssetException($"\"format\" must be \"{Format}\".");
            if (root.Member("version")?.Text != FormatVersion.ToString(CultureInfo.InvariantCulture))
                throw new FlintAssetException($"Only scene version {FormatVersion} is supported.");
            var entities = root.Member("entities");
            if (entities?.Kind != JsonKind.Array) throw new FlintAssetException("\"entities\" must be an array.");
            return entities;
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

            private readonly bool lenient;
            private readonly SortingLayers layers;

            /// <summary>A <paramref name="lenient"/> context reads references to unknown names as empty.</summary>
            public Context(SceneBuilder builder, Dictionary<string, int> names, bool lenient, SortingLayers layers)
            {
                this.layers = layers;
                this.builder = builder;
                this.names = names;
                this.lenient = lenient;
            }

            /// <summary>Converts a JSON value to <paramref name="type"/>, starting from <paramref name="current"/> for objects.</summary>
            public object Read(JsonValue value, Type type, object current, string where)
            {
                var asset = builder.Schema.FindReference(type);
                if (asset != null)
                {
                    if (value.Kind == JsonKind.Null) return asset.Box(0);
                    if (value.Kind != JsonKind.String || value.Text.Length == 0)
                        throw Fail(where, $"expected a {asset.Name} name or null");
                    return asset.Box(builder.Named(asset.Name, value.Text));
                }

                if (type == typeof(quaternion) && value.Kind != JsonKind.Object) return ReadTurn(value, where);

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
                    if (value.Kind == JsonKind.String && names.TryGetValue(value.Text, out var index)) return builder.Reference(index);
                    if (lenient && value.Kind == JsonKind.String) return Entity.Null;
                    throw Fail(where, $"there is no entity called '{value.Text}'");
                }

                if (type.IsEnum) return ReadEnum(value, type, where);
                if (type == typeof(bool))
                    return value.Kind == JsonKind.Boolean ? value.Boolean : throw Fail(where, "expected true or false");
                if (type.IsPrimitive) return ReadNumber(value, type, where);
                return ReadStruct(value, type, current, where);
            }

            // Three numbers are degrees as Unity's inspector shows them, four are the quaternion itself.
            private object ReadTurn(JsonValue value, string where)
            {
                var count = value.Kind == JsonKind.Array ? value.Items.Count : 0;
                if (count != 3 && count != 4) throw Fail(where, "expected three angles in degrees or a quaternion of four numbers");
                var numbers = new float[4];
                for (var i = 0; i < count; i++) numbers[i] = (float)Read(value.Items[i], typeof(float), null, where);
                return count == 4
                    ? new quaternion(numbers[0], numbers[1], numbers[2], numbers[3])
                    : quaternion.Euler(math.radians(new float3(numbers[0], numbers[1], numbers[2])));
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
                    var named = member.Value.Kind == JsonKind.String && type == typeof(Sprite2D) && field.Name == nameof(Sprite2D.Layer);
                    var read = named
                        ? Layer(member.Value.Text, $"{where}, field '{member.Key}'")
                        : Read(member.Value, field.FieldType, field.GetValue(current), $"{where}, field '{member.Key}'");
                    field.SetValue(current, read);
                }

                return current;
            }

            private object Layer(string text, string where) =>
                layers.TryResolve(text, out var value) ? (object)value : throw Fail(where, $"there is no sorting layer '{text}'");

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
