using System;
using System.Reflection;
using System.Runtime.CompilerServices;
using Unity.Collections.LowLevel.Unsafe;

namespace Flint.Core
{
    /// <summary>Checks component layouts at registration time (never on the hot path).</summary>
    public static class ComponentLayout
    {
        private const BindingFlags Fields = BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic;

        /// <summary>
        /// True when the struct contains unused padding bytes. Padding holds undefined data,
        /// which would make world hashes differ between identical simulations.
        /// An empty struct counts as padded: give tag components one field.
        /// </summary>
        public static bool HasPadding(Type type)
        {
            if (type.IsPrimitive || type.IsEnum || type.IsPointer) return false;

            var used = 0;
            foreach (var field in type.GetFields(Fields))
            {
                var buffer = field.GetCustomAttribute<FixedBufferAttribute>();
                if (buffer != null)
                {
                    used += UnsafeUtility.SizeOf(buffer.ElementType) * buffer.Length;
                    continue;
                }

                if (HasPadding(field.FieldType)) return true;
                used += field.FieldType.IsPointer ? IntPtr.Size : UnsafeUtility.SizeOf(field.FieldType);
            }

            return used != UnsafeUtility.SizeOf(type);
        }
    }
}
