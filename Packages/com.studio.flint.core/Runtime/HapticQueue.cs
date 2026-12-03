using System;

namespace Flint.Core
{
    /// <summary>How hard the device should shake.</summary>
    public enum Haptic
    {
        /// <summary>Not at all.</summary>
        None,
        /// <summary>A tick, for a button or a pickup.</summary>
        Light,
        /// <summary>A knock.</summary>
        Medium,
        /// <summary>A hit that should be felt.</summary>
        Heavy,
    }

    /// <summary>
    /// The vibration asked for during one frame. The simulation only records wishes; the host takes the strongest after
    /// rendering. Wishes that come close together are dropped unless they are stronger, so a crowd of events does not
    /// become one long hum.
    /// </summary>
    public sealed class HapticQueue
    {
        private Haptic wished;
        private Haptic last;
        private double lastTime = double.NegativeInfinity;
        private bool enabled = true;
        private float minInterval = 0.08f;

        /// <summary>The player's switch. Wishes made while it is off are forgotten.</summary>
        public bool Enabled
        {
            get => enabled;
            set
            {
                enabled = value;
                if (!value) wished = Haptic.None;
            }
        }

        /// <summary>Seconds after a vibration in which only a stronger one gets through.</summary>
        public float MinInterval
        {
            get => minInterval;
            set => minInterval = value >= 0 ? value : throw new ArgumentOutOfRangeException(nameof(value));
        }

        /// <summary>Asks for a vibration this frame.</summary>
        public void Play(Haptic strength)
        {
            if (enabled && strength > wished) wished = strength;
        }

        /// <summary>What to do now, at <paramref name="time"/> seconds; the wishes are used up.</summary>
        public Haptic Take(double time)
        {
            var wish = wished;
            wished = Haptic.None;
            if (wish == Haptic.None || time - lastTime < minInterval && wish <= last) return Haptic.None;
            lastTime = time;
            last = wish;
            return wish;
        }
    }
}
