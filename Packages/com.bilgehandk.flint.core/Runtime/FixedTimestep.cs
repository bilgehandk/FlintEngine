using System;

namespace Flint.Core
{
    /// <summary>
    /// Accumulator based fixed timestep with a cap against the spiral of death.
    /// A mutable value type: keep one instance in a field.
    /// </summary>
    public struct FixedTimestep
    {
        // Absorbs rounding noise so that a frame of exactly one step never yields zero then two steps.
        private const double Tolerance = 1e-9;

        private readonly int maxSteps;
        private double accumulator;

        /// <summary>Creates a timestep of <paramref name="stepsPerSecond"/> Hz.</summary>
        public FixedTimestep(int stepsPerSecond, int maxStepsPerFrame = 5)
        {
            if (stepsPerSecond <= 0) throw new ArgumentOutOfRangeException(nameof(stepsPerSecond));
            if (maxStepsPerFrame <= 0) throw new ArgumentOutOfRangeException(nameof(maxStepsPerFrame));
            Step = 1.0 / stepsPerSecond;
            maxSteps = maxStepsPerFrame;
            accumulator = 0;
            Tick = 0;
            DroppedTime = 0;
        }

        /// <summary>Length of one simulation step in seconds.</summary>
        public double Step { get; }
        /// <summary>Number of steps handed out so far.</summary>
        public long Tick { get; private set; }
        /// <summary>Time dropped because a frame needed more than the allowed steps.</summary>
        public double DroppedTime { get; private set; }
        /// <summary>Interpolation factor in [0,1) between the last two simulated states.</summary>
        public float Alpha => Math.Min((float)(accumulator / Step), 0.999999f);

        /// <summary>Adds frame time and returns how many steps to simulate. Negative, NaN and infinity count as zero.</summary>
        public int Advance(double deltaTime)
        {
            if (!(deltaTime > 0) || double.IsPositiveInfinity(deltaTime)) deltaTime = 0;
            accumulator += deltaTime;
            var due = Math.Floor((accumulator + Tolerance) / Step);
            accumulator = Math.Max(0, accumulator - due * Step);
            if (due > maxSteps)
            {
                DroppedTime += (due - maxSteps) * Step;
                due = maxSteps;
            }

            var steps = (int)due;
            Tick += steps;
            return steps;
        }

        /// <summary>Hands out one step although no time passed, for stepping a stopped game by hand.</summary>
        public int Force()
        {
            Tick++;
            return 1;
        }

        /// <summary>Takes back the last <paramref name="steps"/> steps handed out, which will not be simulated.</summary>
        public void Drop(int steps)
        {
            if (steps < 0 || steps > Tick) throw new ArgumentOutOfRangeException(nameof(steps));
            Tick -= steps;
            DroppedTime += steps * Step;
        }
    }
}
