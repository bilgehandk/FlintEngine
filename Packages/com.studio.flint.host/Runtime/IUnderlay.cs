using UnityEngine;

namespace Flint.Host
{
    /// <summary>
    /// A picture of its own under the sprites, such as 3D meshes. The host's camera then only clears depth, so the layer
    /// below stays visible wherever no sprite is.
    /// </summary>
    public interface IUnderlay
    {
        /// <summary>
        /// Puts this frame's picture on screen, below what <paramref name="over"/> shows. Called after the app rendered
        /// and the camera was placed.
        /// </summary>
        void Present(Camera over);
    }

    /// <summary>An app that has an <see cref="IUnderlay"/>.</summary>
    public interface IUnderlayApp
    {
        /// <summary>The layer under the sprites, or null while there is none.</summary>
        IUnderlay Underlay { get; }
    }
}
