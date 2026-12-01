namespace Flint.Core
{
    /// <summary>
    /// The timing of a change that is hidden behind a cover: the screen is covered, the game swaps what is behind, the
    /// cover goes away. Update it with the frame time and draw a full screen shape with <see cref="Cover"/> as opacity.
    /// </summary>
    public struct ScreenTransition
    {
        private float half;
        private float time;
        private bool swapped;

        /// <summary>Whether a transition is running.</summary>
        public bool Active { get; private set; }

        /// <summary>How much of the screen is hidden, from 0 to 1.</summary>
        public float Cover
        {
            get
            {
                if (!Active) return 0;
                var progress = half > 0 ? time / half : swapped ? 1 : 0;
                var cover = progress <= 1 ? progress : 2 - progress;
                return cover < 0 ? 0 : cover;
            }
        }

        /// <summary>Starts covering. The whole change takes <paramref name="seconds"/>.</summary>
        public void Start(float seconds)
        {
            // Written so that NaN and negative durations count as none.
            half = seconds > 0 && !float.IsPositiveInfinity(seconds) ? seconds / 2 : 0;
            time = 0;
            swapped = false;
            Active = true;
        }

        /// <summary>
        /// Moves on by a frame. True exactly once, in the frame in which the screen is fully covered: swap then.
        /// </summary>
        public bool Update(float deltaTime)
        {
            if (!Active || !(deltaTime > 0)) return false;
            time += deltaTime;
            if (!swapped && time >= half)
            {
                // A long frame must not uncover before the swapped scene has been drawn covered.
                time = half;
                swapped = true;
                return true;
            }

            if (swapped && time >= 2 * half) Active = false;
            return false;
        }
    }
}
