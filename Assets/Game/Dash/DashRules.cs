using Flint.Core;
using Unity.Mathematics;

namespace Game.Dash
{
    /// <summary>What comes down the road next: which lanes are blocked and where a coin lies.</summary>
    public struct DashRow
    {
        /// <summary>One bit per lane with an obstacle.</summary>
        public int Blocked;
        /// <summary>The lane with a coin, or -1.</summary>
        public int Coin;
    }

    /// <summary>Distance, speed, score and the rows of one run, without a world.</summary>
    public struct DashRules
    {
        /// <summary>Lanes of the road.</summary>
        public const int Lanes = 3;
        /// <summary>World units between the middles of two lanes.</summary>
        public const float LaneWidth = 2.4f;
        /// <summary>World units between two rows.</summary>
        public const float RowSpacing = 6;
        /// <summary>Seconds a level lasts.</summary>
        public const float LevelSeconds = 12;
        /// <summary>Speed of the first level, in world units a second.</summary>
        public const float StartSpeed = 7;
        /// <summary>Speed gained with each level.</summary>
        public const float SpeedStep = 1.5f;
        /// <summary>The road never gets faster than this.</summary>
        public const float TopSpeed = 16;
        /// <summary>Points of one coin.</summary>
        public const int CoinPoints = 25;

        private FlintRandom random;
        private float untilRow;
        private int open;

        /// <summary>Seconds run.</summary>
        public float Time { get; private set; }
        /// <summary>World units run.</summary>
        public float Distance { get; private set; }
        /// <summary>Coins collected.</summary>
        public int Coins { get; private set; }

        /// <summary>The level, from 1.</summary>
        public int Level => 1 + (int)(Time / LevelSeconds);
        /// <summary>World units the road moves in a second.</summary>
        public float Speed => math.min(StartSpeed + (Level - 1) * SpeedStep, TopSpeed);
        /// <summary>A point for every unit run, and the coins.</summary>
        public int Score => (int)Distance + Coins * CoinPoints;

        /// <summary>A run at its start; the same seed gives the same road.</summary>
        public static DashRules New(ulong seed) => new DashRules { random = new FlintRandom(seed), untilRow = RowSpacing, open = 1 };

        /// <summary>The middle of a lane.</summary>
        public static float LaneX(int lane) => (lane - (Lanes - 1) * 0.5f) * LaneWidth;

        /// <summary>Counts a collected coin.</summary>
        public void CollectCoin() => Coins++;

        /// <summary>Runs on for a step; true when <paramref name="row"/> is due.</summary>
        public bool Advance(float deltaTime, out DashRow row)
        {
            var moved = Speed * deltaTime;
            Time += deltaTime;
            Distance += moved;
            untilRow -= moved;
            row = default;
            if (untilRow > 0) return false;
            untilRow += RowSpacing;
            row = NextRow();
            return true;
        }

        // One lane always stays open, and it is next to the one that was open before, so there is a way through.
        private DashRow NextRow()
        {
            open = math.clamp(open + random.NextInt(-1, 2), 0, Lanes - 1);
            var first = (open + 1) % Lanes;
            var second = (open + 2) % Lanes;
            var which = random.NextInt(0, 3);
            var blocked = which == 0 ? 1 << first : which == 1 ? 1 << second : 1 << first | 1 << second;
            return new DashRow { Blocked = blocked, Coin = random.NextInt(0, 100) < 60 ? open : -1 };
        }
    }
}
