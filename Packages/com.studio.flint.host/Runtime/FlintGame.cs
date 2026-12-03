using System;
using System.Collections.Generic;
using Flint.Core;

namespace Flint.Host
{
    /// <summary>The compiled content files of a <see cref="FlintGame"/>. Every entry but the atlas may stay null.</summary>
    public sealed class GameFiles
    {
        /// <summary>The sprite atlas.</summary>
        public string Atlas;
        /// <summary>Sprite animation clips.</summary>
        public string Animations;
        /// <summary>The bitmap font of the interface; without it there is no <c>OnGUI</c>.</summary>
        public string Font;
        /// <summary>The name of the font's glyph sprites.</summary>
        public string FontName;
        /// <summary>The name of a one pixel white sprite, for panels.</summary>
        public string PixelSprite = "pixel";
        /// <summary>The tile map that becomes the scene's level.</summary>
        public string Tilemap;
        /// <summary>Further layers of the level, over the same ground as <see cref="Tilemap"/>, which they need.</summary>
        public string[] TileLayers;
        /// <summary>Particle effects.</summary>
        public string Effects;
        /// <summary>How many things of each kind the game expects at once.</summary>
        public int Capacity = 1024;
        /// <summary>How many particles can be alive at once.</summary>
        public int ParticleCapacity = 512;
        /// <summary>Screens baked from canvases; they need the font. Fetch them with <see cref="FlintGame.GetScreen"/>.</summary>
        public string[] Screens;
        /// <summary>The texts of the game in its languages; designed texts that begin with <c>@</c> name its keys.</summary>
        public string Strings;
        /// <summary>The talks of the game; run them with a <see cref="DialogueRunner"/> over the game's save.</summary>
        public string Dialogues;
        /// <summary>Data tables. Fetch them with <see cref="FlintGame.GetTable"/>.</summary>
        public string[] Tables;
    }

    /// <summary>
    /// A game made of <see cref="FlintBehaviour"/> scripts. It loads the content, runs the scene, draws the level, the
    /// sprites, the particles and the interface, and applies camera, shake, time scale, sound and music. A subclass
    /// names its files and builds the first scene in <see cref="OnLoad"/>.
    /// </summary>
    public abstract class FlintGame : IFlintApp, IAudioApp, IMusicApp, ILoadingApp, ISceneApp, IHapticApp, ITextApp, IDisposable
    {
        private static readonly ulong GameKeys =
            RawInput.Bit(InputButton.Up) | RawInput.Bit(InputButton.Down) | RawInput.Bit(InputButton.Primary);

        private readonly IAssetProvider assets;
        private readonly GameFiles files;
        private readonly List<AssetRequest> requests = new List<AssetRequest>();
        private AssetRequest atlas;
        private AssetRequest animations;
        private AssetRequest font;
        private AssetRequest tilemap;
        private AssetRequest[] layerRequests;
        private AssetRequest effects;
        private AssetRequest strings;
        private AssetRequest dialogues;
        private AssetRequest[] tableRequests;
        private DataTable[] tables;
        private AudioQueue audio;
        private SoundCatalog sounds;
        private MusicPlayer music;
        private HapticQueue haptics;
        private GameServices services = new GameServices();
        private SpriteLibrary library;
        private AnimationLibrary clips;
        private BitmapFont glyphs;
        private TileLevel level;
        private ParticlePool particles;
        private Ui ui;
        private AssetRequest[] screenRequests;
        private UiScreen[] screens;
        private ComponentStore<Sprite2D> sprites;
        private ComponentStore<Position2D> positions;
        private ComponentStore<PreviousPosition2D> previous;
        private bool restart;
        private bool failed;

        /// <summary>Creates a game that reads <paramref name="files"/> and saves into <paramref name="save"/>.</summary>
        protected FlintGame(IAssetProvider assets, ISaveStore save, GameFiles files)
        {
            this.assets = assets ?? throw new ArgumentNullException(nameof(assets));
            this.files = files ?? throw new ArgumentNullException(nameof(files));
            if (string.IsNullOrEmpty(files.Atlas)) throw new ArgumentException("A game needs a sprite atlas.", nameof(files));
            Save = save ?? throw new ArgumentNullException(nameof(save));
        }

        /// <summary>The scene of the game; null before the world exists.</summary>
        public BehaviourScene Scene { get; private set; }

        /// <summary>Saved values, like <c>PlayerPrefs</c>.</summary>
        public ISaveStore Save { get; }

        /// <summary>
        /// Advertisements, analytics and purchases. They do nothing until the asset that makes the game puts its own in.
        /// </summary>
        public GameServices Services
        {
            get => services;
            set => services = value ?? throw new ArgumentNullException(nameof(value));
        }

        /// <summary>Whether the content is there and <see cref="OnLoad"/> has run.</summary>
        public bool IsLoaded { get; private set; }

        /// <summary>Builds the first scene: prefabs, entities and behaviours. Runs again after <see cref="Restart"/>.</summary>
        protected abstract void OnLoad();

        /// <summary>
        /// Starts the scene over, like loading it again: everything is destroyed and <see cref="OnLoad"/> runs. It
        /// happens before the next step, and that step does nothing else, so the press that asked for it is used up.
        /// </summary>
        public void Restart() => restart = true;

        /// <summary>The screen of <see cref="GameFiles.Screens"/> read from <paramref name="file"/>; from <see cref="OnLoad"/> on.</summary>
        public UiScreen GetScreen(string file)
        {
            var index = files.Screens == null || screens == null ? -1 : Array.IndexOf(files.Screens, file);
            if (index < 0) throw new ArgumentException($"The game has not loaded a screen '{file}'.", nameof(file));
            return screens[index];
        }

        /// <summary>
        /// The texts of <see cref="GameFiles.Strings"/>, or null; from <see cref="OnLoad"/> on. Setting its language
        /// changes the baked screens at once.
        /// </summary>
        public TextTable Texts { get; private set; }

        /// <summary>The talks of <see cref="GameFiles.Dialogues"/>, or null; from <see cref="OnLoad"/> on.</summary>
        public DialogueAsset Dialogues { get; private set; }

        /// <summary>The table of <see cref="GameFiles.Tables"/> read from <paramref name="file"/>; from <see cref="OnLoad"/> on.</summary>
        public DataTable GetTable(string file)
        {
            var index = files.Tables == null || tables == null ? -1 : Array.IndexOf(files.Tables, file);
            if (index < 0) throw new ArgumentException($"The game has not loaded a table '{file}'.", nameof(file));
            return tables[index];
        }

        /// <inheritdoc />
        public TextBuffer EditedText => ui?.EditedText;

        /// <inheritdoc />
        public void BindAudio(AudioQueue queue, SoundCatalog catalog)
        {
            audio = queue;
            sounds = catalog;
        }

        /// <inheritdoc />
        public void BindMusic(MusicPlayer player, SoundCatalog catalog)
        {
            music = player;
            sounds = catalog;
        }

        /// <inheritdoc />
        public void BindHaptics(HapticQueue queue) => haptics = queue;

        /// <inheritdoc />
        public void Initialize(World world)
        {
            Scene = new BehaviourScene(world, files.Capacity) { Context = this, Audio = audio, Sounds = sounds, Music = music, Haptics = haptics };
            sprites = world.Store<Sprite2D>();
            positions = world.Store<Position2D>();
            previous = world.Store<PreviousPosition2D>();
            atlas = Request(files.Atlas);
            animations = Request(files.Animations);
            font = Request(files.Font);
            tilemap = Request(files.Tilemap);
            layerRequests = new AssetRequest[files.TileLayers?.Length ?? 0];
            for (var i = 0; i < layerRequests.Length; i++) layerRequests[i] = Request(files.TileLayers[i]);
            effects = Request(files.Effects);
            strings = Request(files.Strings);
            dialogues = Request(files.Dialogues);
            tableRequests = new AssetRequest[files.Tables?.Length ?? 0];
            for (var i = 0; i < tableRequests.Length; i++) tableRequests[i] = Request(files.Tables[i]);
            screenRequests = new AssetRequest[files.Screens?.Length ?? 0];
            for (var i = 0; i < screenRequests.Length; i++) screenRequests[i] = Request(files.Screens[i]);
        }

        /// <inheritdoc />
        public void FixedStep(World world, in InputState input, float deltaTime)
        {
            if (!IsLoaded)
            {
                // The error was thrown once; trying again every step would only repeat it.
                if (failed) return;
                for (var i = 0; i < requests.Count; i++)
                    if (!requests[i].IsDone) return;
                try
                {
                    Build();
                }
                catch
                {
                    failed = true;
                    Scene.Clear();
                    Release();
                    throw;
                }

                return;
            }

            if (restart)
            {
                Reload();
                return;
            }

            Scene.FixedStep(input, deltaTime);
        }

        /// <inheritdoc />
        public void Render(World world, RenderFrame frame)
        {
            if (!IsLoaded) return;
            Scene.Aspect = frame.Screen.Aspect;
            // No steps run while paused, yet a menu may add or remove behaviours.
            if (Scene.TimeScale == 0 && !restart) Scene.StartNew();
            Scene.Render(frame.Alpha);
            var camera = Scene.Camera;
            camera.Center += Scene.ShakeOffset(frame.Alpha);
            frame.Camera = camera;
            var view = frame.View;
            var paused = Scene.TimeScale == 0;
            if (!paused) Scene.Particles?.Update(frame.DeltaTime * Scene.TimeScale);
            if (ui == null)
            {
                frame.Sprites.Prepare(sprites, positions, library.Table, view, previous, frame.Alpha);
            }
            else
            {
                ui.ScreenPixels = frame.Screen.Size;
                ui.DeltaTime = frame.DeltaTime;
                var input = frame.Input;
                if (!Scene.GuiTakesKeys) input.Pressed &= ~GameKeys;
                ui.Begin(view, frame.SafeView, input);
                try
                {
                    Scene.Level?.Draw(ui.Stream, view);
                    Scene.Particles?.Draw(ui.Stream);
                    Scene.DrawGui(ui, frame.Input);
                }
                finally
                {
                    ui.End();
                }
                frame.Sprites.Prepare(sprites, positions, library.Table, view, previous, frame.Alpha, ui.Stream);
            }

            // A restart asked for while paused needs a step to happen.
            frame.TimeScale = restart ? 1 : Scene.TimeScale;
        }

        /// <inheritdoc />
        public virtual void Dispose()
        {
            for (var i = 0; i < requests.Count; i++) requests[i].Dispose();
            requests.Clear();
            Scene?.Dispose();
            Scene = null;
            Release();
            IsLoaded = false;
        }

        // What was built from the content.
        private void Release()
        {
            ui?.Dispose();
            particles?.Dispose();
            level?.Dispose();
            glyphs?.Dispose();
            clips?.Dispose();
            library?.Dispose();
            ui = null;
            particles = null;
            level = null;
            Texts = null;
            Dialogues = null;
            tables = null;
            glyphs = null;
            clips = null;
            library = null;
        }

        private AssetRequest Request(string path)
        {
            if (string.IsNullOrEmpty(path)) return null;
            var request = assets.Load(path);
            requests.Add(request);
            return request;
        }

        private void Build()
        {
            for (var i = 0; i < requests.Count; i++)
                if (!requests[i].Succeeded) throw new InvalidOperationException($"The game could not be loaded: {requests[i].Error}");

            library = new SpriteLibrary();
            library.AddAtlas(SpriteAtlas.Load(atlas.GetBytes()));
            Scene.Sprites = library;
            if (animations != null)
            {
                clips = new AnimationLibrary();
                clips.Add(AnimationAsset.Load(animations.GetBytes()), library);
                Scene.Clips = clips;
            }

            if (font != null)
            {
                glyphs = BitmapFont.Load(font.GetBytes(), library, files.FontName);
                // The stream also carries the level and the particles.
                ui = new Ui(glyphs, library, files.PixelSprite, 4096);
            }

            if (tilemap == null && layerRequests.Length > 0)
                throw new InvalidOperationException("Further tile layers need a tilemap to lie over.");
            if (tilemap != null)
            {
                var layers = new TileMapAsset[layerRequests.Length + 1];
                layers[0] = TileMapAsset.Load(tilemap.GetBytes());
                for (var i = 0; i < layerRequests.Length; i++) layers[i + 1] = TileMapAsset.Load(layerRequests[i].GetBytes());
                level = TileLevel.Create(layers, library);
                Scene.Level = level;
            }

            if (effects != null)
            {
                particles = new ParticlePool(files.ParticleCapacity);
                particles.Add(EffectAsset.Load(effects.GetBytes()), library);
                Scene.Particles = particles;
            }

            Dialogues = dialogues == null ? null : DialogueAsset.Load(dialogues.GetBytes());
            tables = new DataTable[tableRequests.Length];
            for (var i = 0; i < tables.Length; i++) tables[i] = DataTable.Load(tableRequests[i].GetBytes());

            screens = new UiScreen[screenRequests.Length];
            Texts = strings == null ? null : TextTable.Load(strings.GetBytes());
            for (var i = 0; i < screens.Length; i++)
            {
                screens[i] = UiScreen.Load(screenRequests[i].GetBytes());
                screens[i].Translate(Texts);
            }
            if (ui == null && (level != null || particles != null || screens.Length > 0))
                throw new InvalidOperationException("A level, particles or screens need a font for the stream that draws them.");
            IsLoaded = true;
            Open();
        }

        private void Reload()
        {
            restart = false;
            Scene.Clear();
            ui?.StopEditing();
            foreach (var screen in screens) screen.Reset();
            Open();
        }

        // Starting the new behaviours at once lets the first frame show their interface.
        private void Open()
        {
            OnLoad();
            Scene.StartNew();
        }
    }
}
