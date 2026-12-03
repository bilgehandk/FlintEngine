using System;
using System.Collections;
using System.Collections.Generic;
using System.Reflection;
using Flint.Core;
using UnityEngine;

namespace Flint.Host
{
    /// <summary>
    /// Gives a behaviour the values it was authored with, every time it is spawned. Numbers, text, vectors, references and
    /// arrays or lists of them are copied field by field, so that a reused object costs no garbage; a script with anything
    /// deeper is read back from its serialized form, which allocates.
    /// </summary>
    internal sealed class BehaviourTemplate
    {
        private readonly Type type;
        private readonly string json;
        private readonly FieldInfo[] fields;
        private readonly object[] values;

        public BehaviourTemplate(FlintBehaviour authored)
        {
            type = authored.GetType();
            json = JsonUtility.ToJson(authored);
            if (typeof(ISerializationCallbackReceiver).IsAssignableFrom(type)) return;
            var found = new List<FieldInfo>();
            for (var level = type; level != typeof(FlintBehaviour); level = level.BaseType)
                foreach (var field in level.GetFields(BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.DeclaredOnly))
                {
                    if (!Serialized(field)) continue;
                    if (field.IsDefined(typeof(SerializeReference)) || !Copyable(field.FieldType)) return;
                    found.Add(field);
                }

            // A private copy, boxed once, that spawning only reads.
            var source = Create();
            JsonUtility.FromJsonOverwrite(json, source);
            fields = found.ToArray();
            values = new object[fields.Length];
            for (var i = 0; i < fields.Length; i++) values[i] = fields[i].GetValue(source);
        }

        public static bool Serialized(FieldInfo field) =>
            !field.IsNotSerialized && !field.IsInitOnly
            && (field.IsPublic || field.IsDefined(typeof(SerializeField)) || field.IsDefined(typeof(SerializeReference)));

        public FlintBehaviour Create() => (FlintBehaviour)Activator.CreateInstance(type, true);

        public void Apply(FlintBehaviour behaviour)
        {
            if (fields == null)
            {
                JsonUtility.FromJsonOverwrite(json, behaviour);
                return;
            }

            for (var i = 0; i < fields.Length; i++)
            {
                var value = values[i];
                if (value is Array array)
                {
                    if (!(fields[i].GetValue(behaviour) is Array own) || own.Length != array.Length || ReferenceEquals(own, array))
                        fields[i].SetValue(behaviour, array.Clone());
                    else Array.Copy(array, own, array.Length);
                }
                else if (value is IList list)
                {
                    var own = fields[i].GetValue(behaviour) as IList;
                    if (own == null || ReferenceEquals(own, list))
                        fields[i].SetValue(behaviour, own = (IList)Activator.CreateInstance(value.GetType()));
                    own.Clear();
                    CopyInto(own, list);
                }
                else
                {
                    fields[i].SetValue(behaviour, value);
                }
            }
        }

        private static void CopyInto(IList own, IList source)
        {
            if (own is List<int> ints) ints.AddRange((List<int>)source);
            else if (own is List<float> floats) floats.AddRange((List<float>)source);
            else if (own is List<string> strings) strings.AddRange((List<string>)source);
            else if (own is List<Vector2> vectors) vectors.AddRange((List<Vector2>)source);
            else if (own is List<FlintPrefabRef> prefabs) prefabs.AddRange((List<FlintPrefabRef>)source);
            else
                // Lists of references only reach this: reading a value through IList would box it.
                for (var i = 0; i < source.Count; i++)
                    own.Add(source[i]);
        }

        // Types whose value can be shared, and arrays and lists of them.
        private static bool Copyable(Type type)
        {
            if (type.IsArray) return type.GetArrayRank() == 1 && Shared(type.GetElementType());
            if (!type.IsGenericType || type.GetGenericTypeDefinition() != typeof(List<>)) return Shared(type);
            var element = type.GetGenericArguments()[0];
            return element == typeof(int) || element == typeof(float) || element == typeof(string) || element == typeof(Vector2)
                   || element == typeof(FlintPrefabRef) || typeof(UnityEngine.Object).IsAssignableFrom(element);
        }

        private static bool Shared(Type type) =>
            type.IsPrimitive || type.IsEnum || type == typeof(string) || type == typeof(FlintPrefabRef)
            || typeof(UnityEngine.Object).IsAssignableFrom(type)
            || type.IsValueType && type.Namespace != null && (type.Namespace == "UnityEngine" || type.Namespace == "Unity.Mathematics");
    }
}
