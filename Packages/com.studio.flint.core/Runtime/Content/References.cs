using System;
using Unity.Collections.LowLevel.Unsafe;

namespace Flint.Core
{
    /// <summary>
    /// The assets a game has loaded, by kind and name. Scenes store the names; the handles may differ from one run to
    /// the next. A kind is what was given to <see cref="ComponentSchema.Reference{T}"/>.
    /// </summary>
    public interface IAssetNames
    {
        /// <summary>The handle of an asset, a number other than zero.</summary>
        bool TryFind(string kind, string name, out int handle);

        /// <summary>The name behind a handle, or null when there is none.</summary>
        string NameOf(string kind, int handle);
    }

    /// <summary>One kind of asset handle that components may hold.</summary>
    internal abstract class ReferenceKind
    {
        protected ReferenceKind(string name, Type type)
        {
            Name = name;
            Type = type;
        }

        public string Name { get; }
        public Type Type { get; }

        /// <summary>A boxed handle holding a number.</summary>
        public abstract object Box(int value);
    }

    internal sealed class ReferenceKind<T> : ReferenceKind where T : unmanaged
    {
        public ReferenceKind(string name) : base(name, typeof(T)) { }

        public override object Box(int value) => UnsafeUtility.As<int, T>(ref value);
    }
}
