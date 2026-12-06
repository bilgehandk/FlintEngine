using System;

namespace Flint.Core
{
    internal interface IComponentStore : IDisposable
    {
        int GrowthCount { get; }
        void Hash(ref StateHasher hasher);
        // For inspectors: a copy of the entity's component, or null, and writing one back.
        object Copy(Entity entity);
        bool Write(Entity entity, object component);
    }
}
