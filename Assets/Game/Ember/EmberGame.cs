using Flint.Core;
using Flint.Host;
using Game.Arcade;
using Unity.Mathematics;

namespace Game.Ember
{
    /// <summary>
    /// Ember Run written with <see cref="FlintBehaviour"/> scripts, the Unity way. It plays like the sample in
    /// <c>Game.Arcade</c> and shares its content and rules; only the arena for tall screens is left out.
    /// </summary>
    public sealed class EmberGame : FlintGame
    {
        /// <summary>Save key of the best score.</summary>
        public const string BestKey = "ember-behaviours.best";
        /// <summary>Save key of the sound switch.</summary>
        public const string SoundKey = "ember-behaviours.sound";
        private const uint HeroLayer = 1;
        private const uint SlimeLayer = 2;
        private const uint CoinLayer = 4;

        // Whether the scene that loads next goes straight into play.
        private bool playNext;

        /// <summary>Creates the game over the compiled content and a save store.</summary>
        // snippet:ember-behaviour-files
        public EmberGame(IAssetProvider assets, ISaveStore save) : base(assets, save, new GameFiles
        {
            Atlas = "arcade.atlas.bytes", Animations = "arcade.anim.bytes", Font = "arcade.font.bytes", FontName = "arcade",
            Tilemap = "arcade.tilemap.bytes", Effects = "arcade.fx.bytes", Capacity = ArcadeRules.MaxSlimes + 8, ParticleCapacity = 256,
        })
        {
        }
        // endsnippet

        /// <summary>The behaviour that keeps score and runs the menus.</summary>
        public Referee Referee { get; private set; }
        /// <summary>Slimes spawned in this game.</summary>
        public int SlimeCount { get; private set; }
        /// <summary>What a slime is made of.</summary>
        public FlintPrefab SlimePrefab { get; private set; }
        /// <summary>The entity the player steers.</summary>
        public Entity Hero { get; private set; }
        /// <summary>The coin to collect.</summary>
        public Entity Coin { get; private set; }

        /// <summary>Builds the level again, showing the menu or starting at once.</summary>
        public void Load(bool play)
        {
            playNext = play;
            Restart();
        }

        // snippet:ember-behaviour-load
        protected override void OnLoad()
        {
            Scene.Shake = CameraShake.Create(0.35f, seed: 11);
            Scene.SoundOn = Save.Read(SoundKey, 1) != 0;

            var hero = new FlintPrefab("hero")
                .With(Scene.NewSprite("hero", 2))
                .With(Collider2D.Box(0.35f, HeroLayer, SlimeLayer | CoinLayer))
                .With(new TileBody2D { HalfSize = 0.35f })
                .WithBehaviour<Hero>();
            var coin = new FlintPrefab("coin")
                .With(Scene.NewSprite("coin", 1))
                .With(Collider2D.Circle(0.35f, CoinLayer, HeroLayer))
                .WithBehaviour<Coin>();
            SlimePrefab = new FlintPrefab("slime")
                .With(Scene.NewSprite("slime", 1))
                .With(Collider2D.Box(0.35f, SlimeLayer, HeroLayer))
                .With(new TileBody2D { HalfSize = 0.4f })
                .With(new Velocity2D())
                .WithBehaviour<Slime>();
            // Slimes that arrive during play then need no new objects.
            Scene.Prewarm(SlimePrefab, ArcadeRules.MaxSlimes);
            SlimeCount = 0;

            Hero = Scene.Instantiate(hero, 0);
            Coin = Scene.Instantiate(coin, new float2(5.5f, 0.5f));
            SpawnSlime(new float2(-7.5f, 3.5f), new float2(2.4f, -1.8f));
            SpawnSlime(new float2(7.5f, -3.5f), new float2(-1.8f, 2.4f));
            Referee = Scene.Add<Referee>(Scene.Create(0));
            Referee.Phase = playNext ? EmberPhase.Playing : EmberPhase.Menu;
        }

        /// <summary>Adds a slime that starts walking along the heading, up to the limit of the rules.</summary>
        public void SpawnSlime(float2 position, float2 heading)
        {
            if (SlimeCount >= ArcadeRules.MaxSlimes) return;
            SlimeCount++;
            Scene.GetBehaviour<Slime>(Scene.Instantiate(SlimePrefab, position)).Heading = heading;
        }
        // endsnippet
    }
}
