using System;

namespace Flint.Core
{
    internal interface IComponentStore : IDisposable
    {
        int GrowthCount { get; }
        void Hash(ref StateHasher hasher);
    }
}
