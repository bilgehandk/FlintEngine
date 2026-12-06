using UnityEngine;
using UnityEngine.UIElements;

namespace Flint.Studio
{
    /// <summary>Shows sprites of an atlas page in an <see cref="Image"/>.</summary>
    internal static class SpritePicture
    {
        /// <summary>Shows a sprite, or nothing.</summary>
        public static void Show(this Image image, (Texture texture, Rect uv)? sprite)
        {
            image.image = sprite?.texture;
            image.uv = sprite?.uv ?? new Rect(0, 0, 1, 1);
            // Sprites share their page's texture, and a new rectangle alone does not draw the element again.
            image.MarkDirtyRepaint();
        }
    }
}
