using System;
using Unity.Mathematics;

namespace Flint.Core
{
    /// <summary>Time of a simulation step, with Unity's names.</summary>
    public readonly struct FlintTime
    {
        internal FlintTime(float deltaTime, float time)
        {
            this.deltaTime = deltaTime;
            this.time = time;
        }

        /// <summary>Seconds the running step advances the game by.</summary>
        public float deltaTime { get; }

        /// <summary>Seconds simulated since the scene began, the running step included.</summary>
        public float time { get; }
    }

    /// <summary>Input of a simulation step, with names close to Unity's.</summary>
    public readonly struct FlintInput
    {
        private readonly InputState state;

        private readonly Gesture gesture;
        private readonly bool gestured;

        internal FlintInput(in InputState state, in Gesture gesture, bool gestured)
        {
            this.state = state;
            this.gesture = gesture;
            this.gestured = gestured;
        }

        /// <summary>Movement axes from keys, stick or touch, each from -1 to 1.</summary>
        public float2 Move => state.Move;

        /// <summary>Pointer or finger position in world units.</summary>
        public float2 mousePosition => state.PointerWorld;

        /// <summary>Pointer or finger position as parts of the screen, from 0 to 1, like a viewport position.</summary>
        public float2 viewportPosition => state.Pointer;

        /// <summary>How far the mouse wheel scrolled for this step, in notches; y is positive upwards.</summary>
        public float2 mouseScrollDelta => state.Scroll;

        /// <summary>The tap, swipe or other gesture recognised in this step, if there is one.</summary>
        public bool TryGetGesture(out Gesture recognised)
        {
            recognised = gesture;
            return gestured;
        }

        /// <summary>Whether a gesture of this kind was recognised in this step.</summary>
        public bool GetGesture(GestureKind kind) => gestured && gesture.Kind == kind;

        /// <summary>Whether a button is down.</summary>
        public bool GetButton(InputButton button) => state.IsHeld(button);

        /// <summary>Whether a button went down in this step.</summary>
        public bool GetButtonDown(InputButton button) => state.WasPressed(button);

        /// <summary>Whether a button was let go in this step.</summary>
        public bool GetButtonUp(InputButton button) => state.WasReleased(button);

        /// <summary>The raw state, for code that takes an <see cref="InputState"/>.</summary>
        public InputState State => state;
    }

    /// <summary>
    /// The timers of a behaviour. They count simulation time, so they pause with the game, replay exactly and never
    /// allocate. Each one calls <c>OnTimer</c> with its id.
    /// </summary>
    public readonly struct FlintTimers
    {
        private readonly FlintBehaviour owner;

        internal FlintTimers(FlintBehaviour owner) => this.owner = owner;

        /// <summary>Rings once, after <paramref name="seconds"/>.</summary>
        public void After(float seconds, int id) => Scene.AddTimer(owner, id, seconds, 0);

        /// <summary>Rings every <paramref name="seconds"/> until cancelled.</summary>
        public void Every(float seconds, int id)
        {
            if (!(seconds > 0)) throw new ArgumentOutOfRangeException(nameof(seconds), "A repeating timer needs a positive interval.");
            Scene.AddTimer(owner, id, seconds, seconds);
        }

        /// <summary>Stops every timer of this behaviour with the id.</summary>
        public void Cancel(int id) => Scene.CancelTimers(owner, id);

        private BehaviourScene Scene => owner?.scene ?? throw new InvalidOperationException("The behaviour is not attached to a scene yet.");
    }

    /// <summary>Random numbers that depend only on the scene's seed, so a game replays exactly.</summary>
    public sealed class SceneRandom
    {
        private FlintRandom random;

        internal SceneRandom(ulong seed) => random = new FlintRandom(seed);

        /// <summary>A number from 0 up to, but not including, 1.</summary>
        public float value => random.NextFloat();

        /// <summary>A number from <paramref name="min"/> up to, but not including, <paramref name="max"/>.</summary>
        public float Range(float min, float max) => random.NextFloat(min, max);

        /// <summary>A whole number from <paramref name="min"/> up to, but not including, <paramref name="max"/>.</summary>
        public int Range(int min, int max) => random.NextInt(min, max);

        /// <summary>Puts the items into a random order.</summary>
        public void Shuffle<T>(T[] items) => random.Shuffle(items);
    }
}
