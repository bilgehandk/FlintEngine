using Unity.Burst;
using Unity.Jobs;
using Unity.Mathematics;
using Unity.Profiling;

namespace Flint.Core
{
    /// <summary>What a tween changes.</summary>
    public enum TweenTarget
    {
        /// <summary><see cref="Position2D"/>.</summary>
        Position,
        /// <summary><see cref="Sprite2D.Scale"/>.</summary>
        Scale,
        /// <summary>Nothing: time passes, as in a pause of a sequence.</summary>
        None,
    }

    /// <summary>What happens at the end.</summary>
    public enum TweenMode
    {
        /// <summary>Stay at the end.</summary>
        Once,
        /// <summary>Start over.</summary>
        Loop,
        /// <summary>Go back and forth.</summary>
        PingPong,
    }

    /// <summary>Moves a position or a sprite's scale from one value to another over time.</summary>
    public struct Tween2D
    {
        /// <summary>Value at the start.</summary>
        public float2 From;
        /// <summary>Value at the end.</summary>
        public float2 To;
        /// <summary>Seconds for one way.</summary>
        public float Duration;
        /// <summary>Seconds played; looping tweens keep it within one cycle, and one that runs once keeps counting after it arrived.</summary>
        public float Time;
        /// <summary>The curve.</summary>
        public Ease Ease;
        /// <summary>What is changed.</summary>
        public TweenTarget Target;
        /// <summary>What happens at the end.</summary>
        public TweenMode Mode;
        internal int finished;

        /// <summary>Whether a tween that runs once has arrived.</summary>
        public bool Finished => finished != 0;

        /// <summary>A tween of the position.</summary>
        public static Tween2D Move(float2 from, float2 to, float duration, Ease ease = Ease.Linear) =>
            new Tween2D { From = from, To = to, Duration = duration, Ease = ease, Target = TweenTarget.Position };

        /// <summary>A pause that changes nothing, for sequences.</summary>
        public static Tween2D Wait(float duration) => new Tween2D { Duration = duration, Target = TweenTarget.None };

        /// <summary>A tween of the sprite scale.</summary>
        public static Tween2D Scale(float2 from, float2 to, float duration, Ease ease = Ease.Linear) =>
            new Tween2D { From = from, To = to, Duration = duration, Ease = ease, Target = TweenTarget.Scale };
    }

    /// <summary>
    /// Advances every tween and writes its value. Run it in the fixed step. A duration that is not positive means
    /// arrived; a time that is not a number starts over.
    /// </summary>
    [BurstCompile(CompileSynchronously = true)]
    public unsafe struct TweenJob : IJob
    {
        private static readonly ProfilerMarker Marker = new ProfilerMarker("Flint.Tween");

        /// <summary>Tweens to advance.</summary>
        public ComponentView<Tween2D> Tweens;
        /// <summary>Positions to move.</summary>
        public ComponentView<Position2D> Positions;
        /// <summary>Sprites to scale.</summary>
        public ComponentView<Sprite2D> Sprites;
        /// <summary>Step length in seconds.</summary>
        public float DeltaTime;

        /// <inheritdoc />
        public void Execute()
        {
            Marker.Begin();
            for (var i = 0; i < Tweens.Count; i++)
            {
                ref var tween = ref Tweens.Data[i];
                var time = tween.Time + DeltaTime;
                if (!math.isfinite(time)) time = 0;
                var progress = 1f;
                var arrived = !(tween.Duration > 0);
                if (!arrived)
                {
                    if (tween.Mode == TweenMode.Once)
                    {
                        // The time is kept past the end: a sequence starts its next step with what was overshot.
                        arrived = time >= tween.Duration;
                        progress = math.min(time, tween.Duration) / tween.Duration;
                    }
                    else
                    {
                        var cycle = tween.Mode == TweenMode.PingPong ? 2 * tween.Duration : tween.Duration;
                        if (time >= cycle || time < 0) time -= cycle * math.floor(time / cycle);
                        progress = time / tween.Duration;
                        // The second half of a ping pong runs backwards.
                        if (progress > 1) progress = 2 - progress;
                    }
                }

                tween.Time = time;
                tween.finished = arrived ? 1 : 0;
                var value = math.lerp(tween.From, tween.To, Easing.Apply(tween.Ease, progress));
                var entity = Tweens.Entities[i];
                if (tween.Target == TweenTarget.Position)
                {
                    var at = Positions.IndexOf(entity);
                    if (at >= 0) Positions.Data[at].Value = value;
                }
                else if (tween.Target == TweenTarget.Scale)
                {
                    var at = Sprites.IndexOf(entity);
                    if (at >= 0) Sprites.Data[at].Scale = value;
                }
            }

            Marker.End();
        }
    }
}
