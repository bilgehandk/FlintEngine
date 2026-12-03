using Unity.Mathematics;

namespace Game.Arcade
{
    /// <summary>Score, lives and timers of one game, without a world: coins score, slimes cost lives, a dash protects.</summary>
    public struct ArcadeRules
    {
        /// <summary>Lives at the start of a game.</summary>
        public const int StartLives = 3;
        /// <summary>Score of one coin.</summary>
        public const int CoinPoints = 10;
        /// <summary>Every this many coins another slime comes.</summary>
        public const int CoinsPerSlime = 5;
        /// <summary>The most slimes on the field.</summary>
        public const int MaxSlimes = 24;
        /// <summary>Seconds of protection after a hit.</summary>
        public const float InvulnerableSeconds = 1.5f;
        /// <summary>Seconds a dash lasts.</summary>
        public const float DashSeconds = 0.18f;
        /// <summary>Seconds from the start of a dash until the next one.</summary>
        public const float DashCooldown = 0.8f;

        private float dash;
        private float cooldown;

        /// <summary>The score of this game.</summary>
        public int Score { get; private set; }
        /// <summary>Lives left.</summary>
        public int Lives { get; private set; }
        /// <summary>Coins collected in this game.</summary>
        public int Coins { get; private set; }
        /// <summary>Seconds of protection left after a hit.</summary>
        public float Invulnerable { get; private set; }
        /// <summary>Whether a dash is running.</summary>
        public bool Dashing => dash > 0;
        /// <summary>Whether a hit would be ignored now.</summary>
        public bool Protected => Dashing || Invulnerable > 0;
        /// <summary>Whether no life is left.</summary>
        public bool Over => Lives <= 0;

        /// <summary>The rules at the start of a game.</summary>
        public static ArcadeRules New() => new ArcadeRules { Lives = StartLives };

        /// <summary>Counts the timers down.</summary>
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

        /// <summary>Starts a dash if the last one has cooled down.</summary>
        public bool TryDash()
        {
            if (cooldown > 0) return false;
            dash = DashSeconds;
            cooldown = DashCooldown;
            return true;
        }
    }
}
