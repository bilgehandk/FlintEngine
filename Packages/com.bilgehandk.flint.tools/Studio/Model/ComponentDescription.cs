using System;
using System.Collections.Generic;
using System.Globalization;
using System.Reflection;
using System.Text;
using Flint.Core;
using Flint.Core3D;

namespace Flint.Studio
{
    /// <summary>What a component field holds, which decides how an inspector edits it.</summary>
    public enum FieldKind
    {
        /// <summary>A real number.</summary>
        Number,
        /// <summary>A whole number.</summary>
        Integer,
        /// <summary>True or false.</summary>
        Boolean,
        /// <summary>Two to four real numbers.</summary>
        Vector,
        /// <summary>Two to four whole numbers.</summary>
        IntegerVector,
        /// <summary>One of <see cref="FieldDescription.Options"/>.</summary>
        Enum,
        /// <summary>Any combination of <see cref="FieldDescription.Options"/>, written "A|B".</summary>
        Flags,
        /// <summary>A packed color.</summary>
        Color,
        /// <summary>A sprite name.</summary>
        Sprite,
        /// <summary>The name of another entity of the scene.</summary>
        Entity,
        /// <summary>Anything else; edited as text in the file.</summary>
        Other,
        /// <summary>The name of a mesh.</summary>
        Mesh,
        /// <summary>The name of a material, or none for the default one.</summary>
        Material,
        /// <summary>A turn in space, edited as three angles in degrees.</summary>
        Rotation,
    }

    /// <summary>One field of a component.</summary>
    public sealed class FieldDescription
    {
        internal FieldDescription(string name, FieldKind kind, SceneValue defaultValue, int size = 1, IReadOnlyList<string> options = null)
        {
            Name = name;
            Kind = kind;
            Default = defaultValue;
            Size = size;
            Options = options ?? Array.Empty<string>();
        }

        /// <summary>Name in the file and in code.</summary>
        public string Name { get; }
        /// <summary>How to edit it.</summary>
        public FieldKind Kind { get; }
        /// <summary>The value of a field the file leaves out.</summary>
        public SceneValue Default { get; }
        /// <summary>Number of parts of a vector, otherwise one.</summary>
        public int Size { get; }
        /// <summary>Names of an enum or flags field.</summary>
        public IReadOnlyList<string> Options { get; }
    }

    /// <summary>A component type a scene may use.</summary>
    public sealed class ComponentDescription
    {
        private ComponentDescription(string key, IReadOnlyList<FieldDescription> fields)
        {
            Key = key;
            Fields = fields;
            Title = TitleOf(key);
        }

        /// <summary>Key in scene files.</summary>
        public string Key { get; }
        /// <summary>Readable name made from the key.</summary>
        public string Title { get; }
        /// <summary>The public fields in declaration order.</summary>
        public IReadOnlyList<FieldDescription> Fields { get; }

        /// <summary>The field with this name, or null.</summary>
        public FieldDescription Field(string name)
        {
            foreach (var field in Fields)
                if (field.Name == name) return field;
            return null;
        }

        internal static IReadOnlyList<ComponentDescription> Of(ComponentSchema schema)
        {
            var result = new List<ComponentDescription>(schema.Count);
            foreach (var entry in schema.Entries)
            {
                var defaults = entry.CreateDefault();
                var fields = new List<FieldDescription>();
                foreach (var field in entry.Type.GetFields(BindingFlags.Instance | BindingFlags.Public))
                    fields.Add(Describe(field.Name, field.FieldType, field.GetValue(defaults)));
                result.Add(new ComponentDescription(entry.Key, fields));
            }

            return result;
        }

        private static FieldDescription Describe(string name, Type type, object value)
        {
            if (type == typeof(SpriteId)) return new FieldDescription(name, FieldKind.Sprite, SceneValue.Null);
            if (type == typeof(MeshId)) return new FieldDescription(name, FieldKind.Mesh, SceneValue.Null);
            if (type == typeof(MaterialId)) return new FieldDescription(name, FieldKind.Material, SceneValue.Null);
            if (type == typeof(Unity.Mathematics.quaternion)) return new FieldDescription(name, FieldKind.Rotation, SceneValue.Null);
            if (type == typeof(Entity)) return new FieldDescription(name, FieldKind.Entity, SceneValue.Null);
            if (type == typeof(bool)) return new FieldDescription(name, FieldKind.Boolean, SceneValue.Bool((bool)value));
            if (type.IsEnum)
            {
                var flags = type.IsDefined(typeof(FlagsAttribute), false);
                var written = value.ToString();
                var defaultValue = char.IsDigit(written[0]) || written[0] == '-'
                    ? SceneValue.Number(Convert.ToDouble(value, CultureInfo.InvariantCulture))
                    : SceneValue.Text(written.Replace(", ", "|"));
                return new FieldDescription(name, flags ? FieldKind.Flags : FieldKind.Enum, defaultValue, options: Enum.GetNames(type));
            }

            if (type.IsPrimitive)
            {
                var number = SceneValue.Number(Convert.ToDouble(value, CultureInfo.InvariantCulture));
                if (type == typeof(float) || type == typeof(double)) return new FieldDescription(name, FieldKind.Number, number);
                var color = type == typeof(uint) && (name.EndsWith("Color", StringComparison.Ordinal) || name.EndsWith("Tint", StringComparison.Ordinal));
                return new FieldDescription(name, color ? FieldKind.Color : FieldKind.Integer, number);
            }

            if (type.Namespace == "Unity.Mathematics" && (type.Name.StartsWith("float", StringComparison.Ordinal) || type.Name.StartsWith("int", StringComparison.Ordinal))
                && type.Name.Length > 0 && char.IsDigit(type.Name[type.Name.Length - 1]) && !type.Name.Contains("x"))
            {
                var size = type.Name[type.Name.Length - 1] - '0';
                var parts = new float[size];
                for (var i = 0; i < size; i++)
                    parts[i] = Convert.ToSingle(type.GetField("xyzw".Substring(i, 1)).GetValue(value), CultureInfo.InvariantCulture);
                var kind = type.Name[0] == 'f' ? FieldKind.Vector : FieldKind.IntegerVector;
                return new FieldDescription(name, kind, SceneValue.Vector(parts), size);
            }

            return new FieldDescription(name, FieldKind.Other, SceneValue.Null);
        }

        // "flint.previous-position" becomes "Previous Position".
        private static string TitleOf(string key)
        {
            var title = new StringBuilder();
            var upper = true;
            foreach (var c in key.Substring(key.LastIndexOf('.') + 1))
            {
                if (c == '-' || c == '_')
                {
                    title.Append(' ');
                    upper = true;
                    continue;
                }

                title.Append(upper ? char.ToUpperInvariant(c) : c);
                upper = false;
            }

            return title.ToString();
        }
    }
}
