using System;
using System.Threading.Tasks;
using Flint.Core;

namespace Flint.Benchmarks.GodotEngine
{
    /// <summary>
    /// The scene of <c>Assets/Benchmarks/Runtime/BenchWorld.cs</c> in plain arrays: the same seeded layout, speeds,
    /// colours and layers, because it uses the same generator, and the same bouncing step and animation, in both scenes.
    /// </summary>
    public sealed class BenchScene
    {
        /// <summary>Number of layers the sprites are spread over.</summary>
        public const int Layers = 4;
        /// <summary>Half the height of the view in world units.</summary>
        public const float HalfHeight = 60;
        /// <summary>Half the width of the view in world units, for a 16:9 window.</summary>
        public const float HalfWidth = HalfHeight * 16 / 9;

        /// <summary>Horizontal positions.</summary>
        public readonly float[] X;
        /// <summary>Vertical positions, upwards.</summary>
        public readonly float[] Y;
        /// <summary>Colours as packed RGBA bytes, red lowest.</summary>
        public readonly uint[] Colors;
        /// <summary>Frames of the animation of the mixed scene: the quarters of the texture.</summary>
        public const int Frames = 4;
        private const float FrameSeconds = 0.1f;

        /// <summary>Number of sprites that move: the first ones.</summary>
        public readonly int Movers;
        /// <summary>Number of sprites that stand and animate: those right after the movers.</summary>
        public readonly int Animated;
        /// <summary>The frame each animated sprite shows now.</summary>
        public readonly int[] Frame;
        private readonly float[] speedX, speedY, time;

        /// <summary>Creates <paramref name="count"/> sprites with the layout of the given seed.</summary>
        public BenchScene(int count, uint seed = 1, bool mixed = false)
        {
            Movers = mixed ? count * 3 / 10 : count;
            Animated = mixed ? count / 5 : 0;
            X = new float[count];
            Y = new float[count];
            Colors = new uint[count];
            speedX = new float[Movers];
            speedY = new float[Movers];
            time = new float[Animated];
            Frame = new int[Animated];
            var random = new FlintRandom(seed);
            for (var i = 0; i < count; i++)
            {
                X[i] = random.NextFloat(-HalfWidth, HalfWidth);
                Y[i] = random.NextFloat(-HalfHeight, HalfHeight);
                if (i < Movers)
                {
                    speedX[i] = random.NextFloat(-4, 4);
                    speedY[i] = random.NextFloat(-4, 4);
                }

                Colors[i] = 0xFF000000u | (random.NextUInt() & 0x00FFFFFFu);
                var a = i - Movers;
                if (a >= 0 && a < Animated)
                {
                    time[a] = random.NextFloat(0, Frames * FrameSeconds);
                    Frame[a] = Math.Min((int)(time[a] / FrameSeconds), Frames - 1);
                }
            }
        }

        private const int SpreadFrom = 16384;
        private const int BlockSize = 8192;
        private Action<int> spread;
        private float step;

        /// <summary>Number of sprites.</summary>
        public int Count => X.Length;

        /// <summary>The layer of a sprite; higher layers are drawn later.</summary>
        public static int Layer(int index) => index % Layers;

        /// <summary>Moves the movers, reflects them at the view edges and advances the animations.</summary>
        public void Step(float deltaTime)
        {
            Animate(deltaTime);
            if (Movers < SpreadFrom)
            {
                Move(X, speedX, HalfWidth, deltaTime, 0, Movers);
                Move(Y, speedY, HalfHeight, deltaTime, 0, Movers);
                return;
            }

            // Over every core from the same size on as the Unity scene, as a game made for speed would.
            step = deltaTime;
            spread ??= block =>
            {
                var from = block * BlockSize;
                var to = Math.Min(from + BlockSize, Movers);
                Move(X, speedX, HalfWidth, step, from, to);
                Move(Y, speedY, HalfHeight, step, from, to);
            };
            Parallel.For(0, (Movers + BlockSize - 1) / BlockSize, spread);
        }

        // One loop on one thread, as the engine's animation job is.
        private void Animate(float deltaTime)
        {
            const float length = Frames * FrameSeconds;
            for (var i = 0; i < time.Length; i++)
            {
                var t = time[i] + deltaTime;
                if (t >= length) t -= length;
                time[i] = t;
                Frame[i] = Math.Min((int)(t / FrameSeconds), Frames - 1);
            }
        }

        private static void Move(float[] position, float[] speed, float limit, float deltaTime, int from, int to)
        {
            for (var i = from; i < to; i++)
            {
                var p = position[i] + speed[i] * deltaTime;
                if (p < -limit)
                {
                    speed[i] = Math.Abs(speed[i]);
                    p = -limit;
                }
                else if (p > limit)
                {
                    speed[i] = -Math.Abs(speed[i]);
                    p = limit;
                }

                position[i] = p;
            }
        }
    }
}
