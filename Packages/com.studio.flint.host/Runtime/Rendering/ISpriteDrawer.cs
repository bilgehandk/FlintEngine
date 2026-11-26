using Flint.Core;

namespace Flint.Host
{
    /// <summary>Puts a prepared <see cref="SpriteRenderQueue"/> on screen. Called once per frame after the app rendered.</summary>
    public interface ISpriteDrawer
    {
        /// <summary>Draws the queue's current content.</summary>
        void Draw(SpriteRenderQueue queue);
    }
}
