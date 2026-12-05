using System;
using System.Threading.Tasks;
using Flint.Core;

namespace Flint.Benchmarks.GodotEngine
{
    /// <summary>
    /// The scene of <c>Assets/Benchmarks/Runtime/BenchWorld.cs</c> in plain arrays: the same seeded layout, speeds,
    /// colours and layers, because it uses the same generator, and the same bouncing step.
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
        private readonly float[] speedX, speedY;

        /// <summary>Creates <paramref name="count"/> sprites with the layout of the given seed.</summary>
        public BenchScene(int count, uint seed = 1)
        {
            X = new float[count];
            Y = new float[count];
            Colors = new uint[count];
            speedX = new float[count];
            speedY = new float[count];
            var random = new FlintRandom(seed);
            for (var i = 0; i < count; i++)
            {
                X[i] = random.NextFloat(-HalfWidth, HalfWidth);
                Y[i] = random.NextFloat(-HalfHeight, HalfHeight);
                speedX[i] = random.NextFloat(-4, 4);
                speedY[i] = random.NextFloat(-4, 4);
                Colors[i] = 0xFF000000u | (random.NextUInt() & 0x00FFFFFFu);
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

        /// <summary>Moves every sprite and reflects it at the view edges.</summary>
        public void Step(float deltaTime)
        {
            if (Count < SpreadFrom)
            {
                Move(X, speedX, HalfWidth, deltaTime, 0, Count);
                Move(Y, speedY, HalfHeight, deltaTime, 0, Count);
                return;
            }

            // Over every core from the same size on as the Unity scene, as a game made for speed would.
            step = deltaTime;
            spread ??= block =>
            {
                var from = block * BlockSize;
                var to = Math.Min(from + BlockSize, Count);
                Move(X, speedX, HalfWidth, step, from, to);
                Move(Y, speedY, HalfHeight, step, from, to);
            };
            Parallel.For(0, (Count + BlockSize - 1) / BlockSize, spread);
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
