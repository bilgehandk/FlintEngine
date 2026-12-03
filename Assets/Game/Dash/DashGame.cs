using Flint.Core;
using Flint.Host;
using Unity.Mathematics;

namespace Game.Dash
{
    /// <summary>
    /// The hyper casual sample: run down a road of three lanes, tap left or right to dodge, collect coins; every level
    /// is faster. In English and Turkish.
    /// </summary>
    public sealed class DashGame : FlintGame
    {
        /// <summary>Name of the saved game.</summary>
        public const string SaveName = "dash";
        internal const uint RunnerLayer = 1;
        internal const uint WallLayer = 2;
        internal const uint CoinLayer = 4;
        private const uint Asphalt = 0xFF2A2230;
        private const uint Paint = 0x90C8C0D0;
        private const int Stripes = 12;

        private bool playNext;

        /// <summary>Creates the game over the compiled content and a save store.</summary>
        public DashGame(IAssetProvider assets, ISaveStore save) : base(assets, save, new GameFiles
        {
            Atlas = "dash.atlas.bytes", Animations = "dash.anim.bytes", Font = "dash.font.bytes", FontName = "dash", PixelSprite = "dash-pixel",
            Effects = "dash.fx.bytes", Strings = "dash.strings.bytes", Capacity = 128, ParticleCapacity = 256,
        })
        {
        }

        /// <summary>The behaviour that runs the game.</summary>
        public Director Director { get; private set; }
        /// <summary>The runner the player steers.</summary>
        public Runner Runner { get; private set; }
        /// <summary>An obstacle on the road.</summary>
        public FlintPrefab Wall { get; private set; }
        /// <summary>A coin on the road.</summary>
        public FlintPrefab Coin { get; private set; }
        /// <summary>The best score and the player's choices.</summary>
        public SaveData Data { get; private set; }

        /// <summary>Sets the road up again, showing the menu or running at once.</summary>
        public void Load(bool play)
        {
            playNext = play;
            Restart();
        }

        /// <summary>Writes <see cref="Data"/>.</summary>
        public void Store() => Save.StoreData(SaveName, Data);

        /// <inheritdoc />
        protected override void OnLoad()
        {
            Data = Save.LoadData(SaveName);
            Texts.TrySetLanguage(Data.GetString("language", "en"));
            Scene.SoundOn = Data.GetBool("sound", true);
            Scene.Shake = CameraShake.Create(0.4f, seed: 5);

            // The director comes first, so that it decides the speed before anything moves.
            Director = Scene.Add<Director>(Scene.Create(0));
            Director.Begin(playNext);

            var road = Block(0, new float2(DashRules.Lanes * DashRules.LaneWidth + 0.4f, 60), Asphalt, -2);
            Scene.Instantiate(road, 0);
            var stripe = Block(0, new float2(0.12f, 1), Paint, -1).WithBehaviour<Stripe>();
            Scene.Prewarm(stripe, Stripes * 2);
            for (var i = 0; i < Stripes; i++)
            for (var side = -1; side <= 1; side += 2)
                Scene.Instantiate(stripe, new float2(side * DashRules.LaneWidth * 0.5f, -Stripes + i * 2));

            var wall = Scene.NewSprite("dash-brick", 1);
            wall.Scale = 1.6f;
            Wall = new FlintPrefab("wall").With(wall).With(Collider2D.Box(0.7f, WallLayer, RunnerLayer)).WithBehaviour<Faller>();
            var coin = Scene.NewSprite("dash-coin", 1);
            Coin = new FlintPrefab("coin").With(coin).With(Collider2D.Circle(0.45f, CoinLayer, RunnerLayer))
                .WithBehaviour<CoinFaller>();
            Scene.Prewarm(Wall, 16);
            Scene.Prewarm(Coin, 8);

            var hero = Scene.NewSprite("dash-hero", 2);
            hero.Scale = 1.5f;
            var runner = new FlintPrefab("runner").With(hero).With(Collider2D.Box(0.45f, RunnerLayer, WallLayer | CoinLayer))
                .WithBehaviour<Runner>();
            Runner = Scene.GetBehaviour<Runner>(Scene.Instantiate(runner, new float2(0, Runner.Line)));
        }

        // A plain rectangle of the world.
        private FlintPrefab Block(float2 at, float2 size, uint color, short layer)
        {
            var sprite = Scene.NewSprite("dash-pixel", layer);
            sprite.Scale = size / Scene.Sprites.Table.Info(sprite.Sprite).Size;
            sprite.Color = color;
            return new FlintPrefab("block").With(sprite);
        }
    }
}
