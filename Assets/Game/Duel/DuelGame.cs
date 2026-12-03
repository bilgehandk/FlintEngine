using Flint.Core;
using Flint.Host;

namespace Game.Duel
{
    /// <summary>
    /// The card and board sample: a duel over three columns against the computer. Drag a card onto one of your columns,
    /// or tap the card and then the column; take moves back until you end the turn. In English and Turkish.
    /// </summary>
    public sealed class DuelGame : FlintGame
    {
        /// <summary>Name of the saved game.</summary>
        public const string SaveName = "duel";

        private bool playNext;

        /// <summary>Creates the game over the compiled content and a save store.</summary>
        public DuelGame(IAssetProvider assets, ISaveStore save) : base(assets, save, new GameFiles
        {
            // The cards are those of Pisti.
            Atlas = "pisti.atlas.bytes", Font = "pisti.font.bytes", FontName = "pisti", PixelSprite = "pisti-pixel",
            Effects = "pisti.fx.bytes", Strings = "duel.strings.bytes", Capacity = 64, ParticleCapacity = 256,
        })
        {
        }

        /// <summary>The behaviour that runs the game.</summary>
        public DuelDirector Director { get; private set; }
        /// <summary>The wins and the player's choices.</summary>
        public SaveData Data { get; private set; }
        /// <summary>Duels started since the game opened, so that no two deal alike.</summary>
        public int Games { get; private set; }

        /// <summary>Clears the table, showing the menu or dealing at once.</summary>
        public void Load(bool play)
        {
            playNext = play;
            if (play) Games++;
            Restart();
        }

        /// <summary>Writes <see cref="Data"/>.</summary>
        public void Store() => Save.StoreData(SaveName, Data);

        /// <summary>Turns from English to Turkish or back, and remembers it.</summary>
        public void SwitchLanguage()
        {
            Texts.Language = Texts.Language == "en" ? "tr" : "en";
            Data.SetString("language", Texts.Language);
            Store();
        }

        /// <summary>Switches the sound, and remembers it.</summary>
        public void SetSound(bool on)
        {
            Scene.SoundOn = on;
            Data.SetBool("sound", on);
            Store();
        }

        /// <inheritdoc />
        protected override void OnLoad()
        {
            Data = Save.LoadData(SaveName);
            Texts.TrySetLanguage(Data.GetString("language", "en"));
            Scene.SoundOn = Data.GetBool("sound", true);
            Scene.Shake = CameraShake.Create(0.35f, seed: 9);
            Director = Scene.Add<DuelDirector>(Scene.Create(0));
            Director.Begin(playNext);
        }
    }
}
