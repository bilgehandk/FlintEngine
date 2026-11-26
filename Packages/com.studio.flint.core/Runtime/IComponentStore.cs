using System;

namespace Flint.Core
{
    internal unsafe interface IComponentStore : IDisposable
    {
        Type ComponentType { get; }
        int ElementSize { get; }
        int Count { get; }
        int GrowthCount { get; }
        bool Remove(Entity entity);
        void SetRaw(Entity entity, byte* value);
        void Hash(ref StateHasher hasher);
    }
}
