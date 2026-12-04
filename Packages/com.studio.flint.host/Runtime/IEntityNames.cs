using Flint.Core;

namespace Flint.Host
{
    /// <summary>An <see cref="IFlintApp"/> that knows what its entities are called implements this, for debuggers.</summary>
    public interface IEntityNames
    {
        /// <summary>The name of an entity, or null when it has none.</summary>
        string NameOf(Entity entity);
    }
}
