using System;
using Flint.Core;

namespace Flint.Host
{
    /// <summary>Everything <see cref="IFlintApp.Render"/> sees about the current frame. The host reuses one instance.</summary>
    public sealed class RenderFrame
    {
        /// <summary>
        /// The camera of this and the following frames. Set it before reading <see cref="View"/>.
        /// </summary>
        public Camera2D Camera = new Camera2D(0, 5);

        private float timeScale = 1;

        internal RenderFrame(SpriteRenderQueue sprites) => Sprites = sprites;

        /// <summary>The queue that is drawn after rendering.</summary>
        public SpriteRenderQueue Sprites { get; }
        /// <summary>Interpolation factor in [0,1) between the last two simulated states.</summary>
        public float Alpha { get; internal set; }
        /// <summary>Real duration of this frame in seconds, unaffected by <see cref="TimeScale"/>.</summary>
        public float DeltaTime { get; internal set; }
        /// <summary>Input as of this frame; its edges are those of this frame, also while paused.</summary>
        public InputState Input { get; internal set; }
        /// <summary>Output surface.</summary>
        public ScreenInfo Screen { get; internal set; }

        /// <summary>Art pixels per world unit. Greater than zero enables <see cref="PixelPerfect"/> snapping.</summary>
        public float PixelsPerUnit { get; set; }

        /// <summary>
        /// Speed of the simulation: 0 pauses, 1 is real time. Takes effect with the next frame.
        /// Throws for negative or non-finite values.
        /// </summary>
        public float TimeScale
        {
            get => timeScale;
            set
            {
                if (!(value >= 0) || float.IsPositiveInfinity(value)) throw new ArgumentOutOfRangeException(nameof(value));
                timeScale = value;
            }
        }

        /// <summary><see cref="Camera"/> after pixel-perfect snapping; this is what the engine camera shows.</summary>
        public Camera2D ResolvedCamera =>
            PixelsPerUnit > 0 ? PixelPerfect.Snap(Camera, Screen.Size, PixelsPerUnit) : Camera;
        /// <summary>Visible world rectangle of <see cref="ResolvedCamera"/>.</summary>
        public Rect2D View => ResolvedCamera.View(Screen.Aspect);
        /// <summary>Part of <see cref="View"/> not covered by notches or rounded corners.</summary>
        public Rect2D SafeView => Flint.Core.SafeArea.ToWorld(View, Screen.SafeArea);
    }
}
