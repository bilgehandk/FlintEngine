using Unity.Burst;
using Unity.Collections.LowLevel.Unsafe;
using Unity.Jobs;
using Unity.Mathematics;

namespace Flint.Core
{
    internal struct Particle
    {
        public float2 Position;
        public float2 Velocity;
        public float Age;
        public float Life;
        public float Rotation;
        public float Spin;
        public int Effect;
    }

    [BurstCompile(CompileSynchronously = true)]
    internal unsafe struct EmitParticlesJob : IJob
    {
        [NativeDisableUnsafePtrRestriction] public Particle* Particles;
        [NativeDisableUnsafePtrRestriction] public FlintRandom* Random;
        public Effect2D Effect;
        public int EffectIndex;
        public float2 Position;
        public int First;
        public int Count;

        public void Execute()
        {
            for (var i = 0; i < Count; i++)
            {
                var angle = Random->NextFloat(Effect.Angle.x, Effect.Angle.y);
                var speed = Random->NextFloat(Effect.Speed.x, Effect.Speed.y);
                math.sincos(angle, out var sin, out var cos);
                var at = Position;
                if (Effect.Radius > 0)
                {
                    // The square root spreads them evenly over the disc.
                    math.sincos(Random->NextFloat(0, 2 * math.PI), out var s, out var c);
                    at += new float2(c, s) * (Effect.Radius * math.sqrt(Random->NextFloat()));
                }

                Particles[First + i] = new Particle
                {
                    Position = at,
                    Velocity = new float2(cos, sin) * speed,
                    Life = Random->NextFloat(Effect.Lifetime.x, Effect.Lifetime.y),
                    Spin = Random->NextFloat(Effect.Spin.x, Effect.Spin.y),
                    Effect = EffectIndex,
                };
            }
        }
    }

    [BurstCompile(CompileSynchronously = true)]
    internal unsafe struct UpdateParticlesJob : IJob
    {
        [NativeDisableUnsafePtrRestriction] public Particle* Particles;
        [NativeDisableUnsafePtrRestriction] public Effect2D* Effects;
        [NativeDisableUnsafePtrRestriction] public int* Count;
        public float DeltaTime;

        public void Execute()
        {
            // The living ones move down over the dead, so their order stays.
            var kept = 0;
            for (var i = 0; i < *Count; i++)
            {
                var particle = Particles[i];
                particle.Age += DeltaTime;
                if (particle.Age >= particle.Life) continue;
                ref var effect = ref UnsafeUtility.ArrayElementAsRef<Effect2D>(Effects, particle.Effect);
                particle.Velocity += effect.Gravity * DeltaTime;
                particle.Velocity /= 1 + effect.Drag * DeltaTime;
                particle.Position += particle.Velocity * DeltaTime;
                particle.Rotation += particle.Spin * DeltaTime;
                Particles[kept++] = particle;
            }

            *Count = kept;
        }
    }

    [BurstCompile(CompileSynchronously = true)]
    internal unsafe struct DrawParticlesJob : IJob
    {
        [NativeDisableUnsafePtrRestriction] public Particle* Particles;
        [NativeDisableUnsafePtrRestriction] public Effect2D* Effects;
        [NativeDisableUnsafePtrRestriction] public StreamedSprite* Target;
        public int Count;

        public void Execute()
        {
            for (var i = 0; i < Count; i++)
            {
                ref var particle = ref Particles[i];
                ref var effect = ref UnsafeUtility.ArrayElementAsRef<Effect2D>(Effects, particle.Effect);
                var t = math.saturate(particle.Age / particle.Life);
                var start = Channels(effect.ColorStart);
                var color = (uint4)math.round(math.lerp(start, Channels(effect.ColorEnd), t));
                Target[i] = new StreamedSprite
                {
                    Position = particle.Position,
                    Sprite = new Sprite2D
                    {
                        Sprite = effect.Sprite,
                        Color = color.x | color.y << 8 | color.z << 16 | color.w << 24,
                        Scale = math.lerp(effect.Size.x, effect.Size.y, t),
                        Rotation = particle.Rotation,
                        Layer = effect.Layer,
                    },
                };
            }
        }

        private static float4 Channels(uint color) =>
            new float4(color & 0xFF, (color >> 8) & 0xFF, (color >> 16) & 0xFF, color >> 24);
    }
}
