using Unity.Mathematics;

namespace Game.Arcade
{
    /// <summary>Score, lives and timers of one game, without a world: coins score, slimes cost lives, a dash protects.</summary>
    public struct ArcadeRules
    {
        public const int StartLives = 3;
        public const int CoinPoints = 10;
        /// <summary>Every this many coins another slime comes.</summary>
        public const int CoinsPerSlime = 5;
        public const int MaxSlimes = 24;
        public const float InvulnerableSeconds = 1.5f;
        public const float DashSeconds = 0.18f;
        /// <summary>Seconds from the start of a dash until the next one.</summary>
        public const float DashCooldown = 0.8f;

        private float dash;
        private float cooldown;

        public int Score { get; private set; }
        public int Lives { get; private set; }
        public int Coins { get; private set; }
        /// <summary>Seconds of protection left after a hit.</summary>
        public float Invulnerable { get; private set; }
        public bool Dashing => dash > 0;
        public bool Protected => Dashing || Invulnerable > 0;
        public bool Over => Lives <= 0;

        public static ArcadeRules New() => new ArcadeRules { Lives = StartLives };

        public void Tick(float deltaTime)
        {
            Invulnerable = math.max(Invulnerable - deltaTime, 0);
            dash = math.max(dash - deltaTime, 0);
            cooldown = math.max(cooldown - deltaTime, 0);
        }

        /// <summary>Scores a coin and returns whether another slime is due.</summary>
        public bool CollectCoin()
        {
            Coins++;
            Score += CoinPoints;
            return Coins % CoinsPerSlime == 0;
        }

        /// <summary>A slime touched the hero. Returns whether that cost a life.</summary>
        public bool Hit()
        {
            if (Over || Protected) return false;
            Lives--;
            Invulnerable = InvulnerableSeconds;
            return true;
        }

        public bool TryDash()
        {
            if (cooldown > 0) return false;
            dash = DashSeconds;
            cooldown = DashCooldown;
            return true;
        }
    }
}
