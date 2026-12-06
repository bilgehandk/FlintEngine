using Unity.Mathematics;

namespace Flint.Core
{
    /// <summary>Camera adjustment for pixel art.</summary>
    public static class PixelPerfect
    {
        /// <summary>
        /// Returns the camera with an integer pixel zoom and screen edges on the art's pixel grid.
        /// The zoom is rounded down, so at least the requested height stays visible whenever the screen is large enough
        /// for a zoom of one. Invalid input is returned unchanged.
        /// </summary>
        public static Camera2D Snap(in Camera2D camera, int2 screenPixels, float pixelsPerUnit)
        {
            if (!(pixelsPerUnit > 0) || !math.isfinite(pixelsPerUnit) || !(camera.HalfHeight > 0) || math.any(screenPixels <= 0))
                return camera;

            // The tolerance keeps an exact multiple from dropping one zoom level through rounding noise.
            var wanted = screenPixels.y / (2.0 * camera.HalfHeight * pixelsPerUnit);
            var zoom = math.max(1.0, math.floor(wanted + 1e-4));
            var screenPixelsPerUnit = zoom * pixelsPerUnit;

            // Snapping the lower left corner (not the center) also handles odd screen sizes.
            var halfScreen = (double2)screenPixels * 0.5;
            var corner = math.round((double2)camera.Center * screenPixelsPerUnit - halfScreen);
            return new Camera2D((float2)((corner + halfScreen) / screenPixelsPerUnit), (float)(halfScreen.y / screenPixelsPerUnit));
        }
    }
}
