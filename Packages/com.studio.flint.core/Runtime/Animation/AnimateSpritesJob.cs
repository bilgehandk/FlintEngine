using Unity.Burst;
using Unity.Jobs;
using Unity.Mathematics;
using Unity.Profiling;

namespace Flint.Core
{
    /// <summary>Plays a clip on an entity; the animation job writes the current frame into its <see cref="Sprite2D"/>.</summary>
    public struct SpriteAnimation2D
    {
        /// <summary>Clip being played.</summary>
        public AnimationId Clip;
        /// <summary>Position inside the clip in seconds.</summary>
        public float Time;
        /// <summary>Playback rate: 1 is normal, 0 holds, negative plays backwards.</summary>
        public float Speed;
        internal int finished;

        /// <summary>Whether a clip that does not loop has reached its end in the direction of play.</summary>
        public bool Finished => finished != 0;

        /// <summary>An animation starting at the beginning of a clip.</summary>
        public static SpriteAnimation2D Play(AnimationId clip, float speed = 1) =>
            new SpriteAnimation2D { Clip = clip, Speed = speed };
    }

    /// <summary>
    /// Advances every animation by delta time and sets the sprite of the entities that have one. Run it in the fixed
    /// step. Animations of unknown clips are left alone; a time or speed that is not finite restarts the clip.
    /// </summary>
    [BurstCompile(CompileSynchronously = true)]
    public unsafe struct AnimateSpritesJob : IJob
    {
        private static readonly ProfilerMarker Marker = new ProfilerMarker("Flint.AnimateSprites");

        /// <summary>Animations to advance.</summary>
        public ComponentView<SpriteAnimation2D> Animations;
        /// <summary>Sprites to update.</summary>
        public ComponentView<Sprite2D> Sprites;
        /// <summary>The clips.</summary>
        public AnimationView Clips;
        /// <summary>Step length in seconds.</summary>
        public float DeltaTime;

        /// <inheritdoc />
        public void Execute()
        {
            Marker.Begin();
            for (var i = 0; i < Animations.Count; i++)
            {
                ref var animation = ref Animations.Data[i];
                if (!Clips.TryGet(animation.Clip, out var clip)) continue;

                var time = animation.Time + DeltaTime * animation.Speed;
                if (!math.isfinite(time)) time = 0;
                if (clip.Loop)
                {
                    if (time >= clip.Length || time < 0)
                    {
                        // Inline instead of "%", which is a library call.
                        time -= clip.Length * math.floor(time / clip.Length);
                        // Rounding can land on the length itself or just below zero.
                        if (!(time >= 0 && time < clip.Length)) time = 0;
                    }

                    animation.finished = 0;
                }
                else
                {
                    time = math.clamp(time, 0, clip.Length);
                    var ended = animation.Speed > 0 && time >= clip.Length || animation.Speed < 0 && time <= 0;
                    animation.finished = ended ? 1 : 0;
                }

                animation.Time = time;
                var target = Sprites.IndexOf(Animations.Entities[i]);
                if (target >= 0) Sprites.Data[target].Sprite = Clips.Sample(clip, time);
            }

            Marker.End();
        }
    }
}
