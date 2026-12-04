using Flint.Core;

namespace Flint.Host
{
    /// <summary>An <see cref="IFlintApp"/> with an input map implements this as well.</summary>
    public interface IInputMapApp
    {
        /// <summary>
        /// Which keys press what, or null for the source's own bindings. Read every frame before input is polled, so a
        /// map may arrive after loading or be replaced when the player rebinds a key.
        /// </summary>
        InputMap InputMap { get; }
    }

    /// <summary>A source whose keys an <see cref="InputMap"/> can bind.</summary>
    public interface IMappedInputSource : IInputSource
    {
        /// <summary>Takes over a map, or goes back to the source's own bindings with null.</summary>
        void Use(InputMap map);
    }
}
