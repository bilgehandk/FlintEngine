using System;
using Flint.Core;
using Flint.Host;
using Unity.Jobs;
using Unity.Mathematics;

namespace Game.Arcade
{
    /// <summary>The screen the game is on.</summary>
    public enum ArcadePhase
    {
        Loading,
        Menu,
        Playing,
        Paused,
        Over,
    }

    /// <summary>
    /// Ember Run, the sample game: collect coins in a walled arena and keep away from the slimes. The movement keys or a
    /// dragged finger walk, the primary button or a tap dashes, Start or the button at the top pauses. Every fifth coin
    /// brings another slime; three touches end the game. The best score and the sound switch are saved.
    /// </summary>
    /// <remarks>
    /// A screen taller than wide plays in the same arena mirrored across its diagonal, so that it fills a phone held
    /// upright; turning the screen mirrors the running game.
    /// The world only changes in <see cref="FixedStep"/>. The interface runs in <see cref="Render"/> so that it also works
    /// while the game is paused; what it asks of the world waits for the next step.
    /// </remarks>
    public sealed class ArcadeApp : IFlintApp, IAudioApp, IMusicApp, IDisposable
    {
        /// <summary>The compiled atlas.</summary>
        public const string AtlasFile = "arcade.atlas.bytes";
        /// <summary>The compiled scene.</summary>
        public const string SceneFile = "arcade.scene.bytes";
        /// <summary>The compiled animation clips.</summary>
        public const string AnimationFile = "arcade.anim.bytes";
        /// <summary>The compiled font.</summary>
        public const string FontFile = "arcade.font.bytes";
        /// <summary>The compiled tilemap.</summary>
        public const string TilemapFile = "arcade.tilemap.bytes";
        /// <summary>The arena of <see cref="TilemapFile"/> with its axes swapped.</summary>
        public const string TallTilemapFile = "arcade-tall.tilemap.bytes";
        /// <summary>The compiled particle effects of the game.</summary>
        public const string EffectFile = "arcade.fx.bytes";
        /// <summary>Save key of the best score.</summary>
        public const string BestKey = "ember-run.best";
        /// <summary>Save key of the sound switch.</summary>
        public const string SoundKey = "ember-run.sound";
        /// <summary>World units the hero walks in a second.</summary>
        public const float WalkSpeed = 6;
        /// <summary>World units the hero dashes in a second.</summary>
        public const float DashSpeed = 18;
        /// <summary>World units a slime moves in a second.</summary>
        public const float SlimeSpeed = 3;

        private const int Capacity = ArcadeRules.MaxSlimes + 8;
        private const uint HeroLayer = 1;
        private const uint SlimeLayer = 2;
        private const float SlimeHalf = 0.35f;
        private const float SlimeBodyHalf = 0.4f;
        private const float CoinDistance = 3.5f;
        private const float SlimeDistance = 5;
        // A drag of this part of the screen height is full speed.
        private const float StickRadius = 0.08f;
        private const float StickDeadZone = 0.02f;
        // Parts of the screen height, in the interface's hundredths: the two lines of text above a tall arena.
        private const float TallHud = 0.14f;
        // Room around the arena of a tall screen, in tiles.
        private const float TallMargin = 0.2f;
        private const uint Faded = 0x50FFFFFF;
        private const uint Shade = 0xF8140E10;
        private const ulong InterfaceKeys = ~0UL;
        private const int ParticleCapacity = 256;
        private const float MusicVolume = 0.35f;
        private const float PausedMusicVolume = 0.15f;

        private enum Command
        {
            None,
            Start,
            Menu,
        }

        private readonly IAssetProvider assets;
        private readonly ISaveStore store;
        private AssetRequest atlasRequest;
        private AssetRequest sceneRequest;
        private AssetRequest animationRequest;
        private AssetRequest fontRequest;
        private AssetRequest tilemapRequest;
        private AssetRequest tallTilemapRequest;
        private AssetRequest effectRequest;
        private ParticlePool particles;
        private EffectId pickupEffect;
        private EffectId hitEffect;
        private EffectId dashEffect;
        private MusicPlayer music;
        private SoundId theme;
        private ComponentSchema schema;
        private SpriteLibrary library;
        private AnimationLibrary clips;
        private BitmapFont font;
        private Ui ui;
        // The arena the world is in: one of the two below.
        private TileLevel level;
        private TileLevel wideLevel;
        private TileLevel tallLevel;
        private bool tall;
        private SceneTemplate template;
        private CollisionDetector collisions;
        private ComponentStore<Position2D> positions;
        private ComponentStore<PreviousPosition2D> previous;
        private ComponentStore<Velocity2D> velocities;
        private ComponentStore<Sprite2D> sprites;
        private ComponentStore<Collider2D> colliders;
        private ComponentStore<TileBody2D> bodies;
        private ComponentStore<Tween2D> tweens;
        private ComponentStore<SpriteAnimation2D> animations;
        private int heroIndex;
        private int coinIndex;
        private SpriteId slimeSprite;
        private AnimationId heroClip;
        private AnimationId slimeClip;
        private AnimationId coinClip;
        private AudioQueue audio;
        private SoundId hitSound;
        private SoundId coinSound;
        private FlintRandom random = new FlintRandom(2026);
        private ArcadeRules rules = ArcadeRules.New();
        private GestureRecognizer gestures;
        private float2 facing = new float2(1, 0);
        // -1 looks left, 1 looks right; walking up or down keeps it.
        private float side = 1;
        private float2 anchor;
        private bool steering;
        private bool touchOnInterface;
        // Where the pause button was in the latest frame, in parts of the screen.
        private Rect2D pauseArea;
        private float aspect = 1;
        private CameraShake shake = CameraShake.Create(0.35f, seed: 11);
        private Command command;
        private ArcadePhase shown;

        /// <summary>Creates the game over the compiled content and a save store.</summary>
        public ArcadeApp(IAssetProvider assets, ISaveStore store)
        {
            this.assets = assets ?? throw new ArgumentNullException(nameof(assets));
            this.store = store ?? throw new ArgumentNullException(nameof(store));
        }

        /// <summary>The screen the game is on.</summary>
        public ArcadePhase Phase { get; private set; }
        /// <summary>Score, lives and timers.</summary>
        public ArcadeRules Rules => rules;
        /// <summary>The hero.</summary>
        public Entity Player { get; private set; }
        /// <summary>The coin to collect.</summary>
        public Entity Coin { get; private set; }
        /// <summary>Slimes on the field.</summary>
        public int SlimeCount => velocities?.Count ?? 0;
        /// <summary>The best score saved.</summary>
        public int Best { get; private set; }
        /// <summary>Whether sounds play.</summary>
        public bool SoundOn { get; private set; } = true;
        /// <summary>Particles alive at the moment.</summary>
        public int Particles => particles?.Count ?? 0;

        /// <summary>Whether a wall tile covers this point.</summary>
        public bool IsWall(float2 point) => level.Collision.IsSolid(level.Collision.CellAt(point));

        /// <inheritdoc/>
        public void BindAudio(AudioQueue queue, SoundCatalog sounds)
        {
            audio = queue;
            // A host without these clips simply stays silent.
            sounds.TryFind("burst", out hitSound);
            sounds.TryFind("pickup", out coinSound);
        }

        /// <inheritdoc />
        public void BindMusic(MusicPlayer player, SoundCatalog sounds)
        {
            music = player;
            sounds.TryFind("theme", out theme);
        }

        /// <inheritdoc/>
        public void Initialize(World world)
        {
            schema = ComponentSchema.CreateStandard();
            schema.RegisterStores(world, Capacity);
            positions = world.Store<Position2D>();
            previous = world.Store<PreviousPosition2D>();
            velocities = world.Store<Velocity2D>();
            sprites = world.Store<Sprite2D>();
            colliders = world.Store<Collider2D>();
            bodies = world.Store<TileBody2D>();
            tweens = world.Store<Tween2D>();
            animations = world.Register<SpriteAnimation2D>(Capacity);
            collisions = new CollisionDetector(Capacity, Capacity * 2);
            Best = store.Read(BestKey);
            SoundOn = store.Read(SoundKey, 1) != 0;
            atlasRequest = assets.Load(AtlasFile);
            sceneRequest = assets.Load(SceneFile);
            animationRequest = assets.Load(AnimationFile);
            fontRequest = assets.Load(FontFile);
            tilemapRequest = assets.Load(TilemapFile);
            tallTilemapRequest = assets.Load(TallTilemapFile);
            effectRequest = assets.Load(EffectFile);
        }

        /// <inheritdoc/>
        public void FixedStep(World world, in InputState input, float deltaTime)
        {
            if (Phase == ArcadePhase.Loading)
            {
                if (atlasRequest.IsDone && sceneRequest.IsDone && animationRequest.IsDone && fontRequest.IsDone
                    && tilemapRequest.IsDone && tallTilemapRequest.IsDone && effectRequest.IsDone) Build(world);
                return;
            }

            if (tall != TallScreen) Turn();

            if (command != Command.None)
            {
                // This step belongs to the button: its presses must not move or dash the new game.
                Reset(world);
                Phase = command == Command.Start ? ArcadePhase.Playing : ArcadePhase.Menu;
                command = Command.None;
                return;
            }

            new SnapshotPositionsJob { Positions = positions.View(), Previous = previous.View() }.Run();
            // The last hit still shakes on the screen that follows it; a pause holds everything.
            if (Phase != ArcadePhase.Paused) shake.Step(deltaTime);
            if (Phase != ArcadePhase.Playing) return;

            // snippet:ember-step
            rules.Tick(deltaTime);
            MoveHero(input, deltaTime);
            new RoamJob
            {
                Velocities = velocities.View(), Positions = positions.View(), Bodies = bodies.View(),
                Map = level.Collision.View(), DeltaTime = deltaTime,
            }.Run();
            new TweenJob { Tweens = tweens.View(), Positions = positions.View(), Sprites = sprites.View(), DeltaTime = deltaTime }.Run();
            new AnimateSpritesJob
            {
                Animations = animations.View(), Sprites = sprites.View(), Clips = clips.Table.View(), DeltaTime = deltaTime,
            }.Run();
            Touch(world);
            // Blinks while a hit still protects.
            ref var hero = ref sprites.Get(Player);
            hero.Color = math.frac(rules.Invulnerable * 5) > 0.5f ? Faded : uint.MaxValue;
            // A negative width mirrors: the hero looks the way it last walked sideways.
            hero.Scale.x = math.abs(hero.Scale.x) * side;
            // endsnippet
        }

        /// <inheritdoc/>
        public void Render(World world, RenderFrame frame)
        {
            aspect = frame.Screen.Aspect;
            if (Phase == ArcadePhase.Loading) return;
            Frame(frame);
            frame.Camera.Center += shake.OffsetAt(frame.Alpha);

            var view = frame.View;
            ui.Begin(view, frame.SafeView, InterfaceInput(frame.Input));
            level.Draw(ui.Stream, view);
            // Width of the safe area in interface units, so that panels also fit a narrow screen.
            var safe = frame.SafeView;
            var width = (safe.Max.x - safe.Min.x) / math.max(view.Max.y - view.Min.y, 1e-6f) * 100;
            var startKey = frame.Input.WasPressed(InputButton.Start);
            var backKey = frame.Input.WasPressed(InputButton.Back);
            switch (Phase)
            {
                case ArcadePhase.Menu:
                    Menu(width, startKey);
                    break;
                case ArcadePhase.Playing:
                    Hud(view);
                    if (startKey || backKey) Phase = ArcadePhase.Paused;
                    break;
                case ArcadePhase.Paused:
                    PauseMenu(width, startKey || backKey);
                    break;
                case ArcadePhase.Over:
                    OverMenu(width, startKey);
                    break;
            }

            // Particles are only for the eyes, so they move with the frame, and stand still during a pause.
            if (Phase != ArcadePhase.Paused) particles.Update(frame.DeltaTime);
            particles.Draw(ui.Stream);
            ChooseMusic();

            ui.End();
            // A change made by a button used its own press; only changes made by a step need protecting against.
            shown = Phase;
            // A screen turned during a pause gets one step, which only turns the arena.
            frame.TimeScale = Phase == ArcadePhase.Paused && command == Command.None && tall == TallScreen ? 0 : 1;
            frame.Sprites.Prepare(sprites, positions, library.Table, view, previous, frame.Alpha, ui.Stream);
        }

        /// <inheritdoc/>
        public void Dispose()
        {
            atlasRequest?.Dispose();
            sceneRequest?.Dispose();
            animationRequest?.Dispose();
            fontRequest?.Dispose();
            tilemapRequest?.Dispose();
            tallTilemapRequest?.Dispose();
            effectRequest?.Dispose();
            particles?.Dispose();
            particles = null;
            template?.Dispose();
            template = null;
            ui?.Dispose();
            ui = null;
            wideLevel?.Dispose();
            tallLevel?.Dispose();
            level = wideLevel = tallLevel = null;
            font?.Dispose();
            font = null;
            clips?.Dispose();
            clips = null;
            collisions?.Dispose();
            collisions = null;
            library?.Dispose();
            library = null;
        }

        private void Build(World world)
        {
            foreach (var request in new[]
                         { sceneRequest, atlasRequest, animationRequest, fontRequest, tilemapRequest, tallTilemapRequest, effectRequest })
                if (!request.Succeeded) throw new InvalidOperationException($"The game could not be loaded: {request.Error}");

            library = new SpriteLibrary();
            library.AddAtlas(SpriteAtlas.Load(atlasRequest.GetBytes()));
            clips = new AnimationLibrary();
            clips.Add(AnimationAsset.Load(animationRequest.GetBytes()), library);
            heroClip = clips.Find("hero");
            slimeClip = clips.Find("slime");
            coinClip = clips.Find("coin");
            slimeSprite = library.Find("slime");
            font = BitmapFont.Load(fontRequest.GetBytes(), library, "arcade");
            // The stream also carries the walls and the particles.
            ui = new Ui(font, library, "pixel", 1024);
            particles = new ParticlePool(ParticleCapacity);
            particles.Add(EffectAsset.Load(effectRequest.GetBytes()), library);
            pickupEffect = particles.Find("pickup");
            hitEffect = particles.Find("hit");
            dashEffect = particles.Find("dash");
            wideLevel = TileLevel.Create(TileMapAsset.Load(tilemapRequest.GetBytes()), library);
            tallLevel = TileLevel.Create(TileMapAsset.Load(tallTilemapRequest.GetBytes()), library);
            tall = TallScreen;
            level = tall ? tallLevel : wideLevel;
            var scene = SceneAsset.Load(sceneRequest.GetBytes());
            heroIndex = scene.IndexOf("player");
            coinIndex = scene.IndexOf("coin");
            template = scene.Bind(world, schema, library);
            Reset(world);
            Phase = ArcadePhase.Menu;
        }

        // A fresh arena from the scene.
        private void Reset(World world)
        {
            shake.Reset();
            // Every entity of the game has a collider.
            while (colliders.Count > 0) world.DestroyEntity(colliders.EntityAt(colliders.Count - 1));
            var created = template.Instantiate();
            Player = created[heroIndex];
            Coin = created[coinIndex];
            // The scene is drawn up for the wide arena.
            if (tall) Mirror();
            for (var i = 0; i < created.Length; i++) previous.Add(created[i], new PreviousPosition2D { Value = positions.Get(created[i]).Value });

            animations.Add(Player, SpriteAnimation2D.Play(heroClip));
            animations.Add(Coin, SpriteAnimation2D.Play(coinClip));
            for (var i = 0; i < velocities.Count; i++) animations.Add(velocities.EntityAt(i), SpriteAnimation2D.Play(slimeClip));
            var pulse = Tween2D.Scale(1, 1.25f, 0.4f, Ease.SineInOut);
            pulse.Mode = TweenMode.PingPong;
            tweens.Add(Coin, pulse);

            particles.Clear();
            rules = ArcadeRules.New();
            gestures = default;
            steering = touchOnInterface = false;
            facing = new float2(1, 0);
            side = 1;
        }

        private bool TallScreen => aspect < 1;

        private void Turn()
        {
            tall = !tall;
            level = tall ? tallLevel : wideLevel;
            Mirror();
            for (var i = 0; i < previous.Count; i++)
            {
                ref var position = ref previous.Get(previous.EntityAt(i));
                position.Value = position.Value.yx;
            }

            facing = facing.yx;
            particles.Clear();
            // The finger now points somewhere else in the arena; it has to go down again.
            steering = false;
        }

        // Swaps the axes of everything that moves: the arena of the other shape is this one with its axes swapped.
        private void Mirror()
        {
            for (var i = 0; i < positions.Count; i++)
            {
                ref var position = ref positions.Get(positions.EntityAt(i));
                position.Value = position.Value.yx;
            }

            for (var i = 0; i < velocities.Count; i++)
            {
                ref var velocity = ref velocities.Get(velocities.EntityAt(i));
                velocity.Value = velocity.Value.yx;
            }
        }

        // The whole arena, with room for the texts above it.
        private void Frame(RenderFrame frame)
        {
            if (!tall)
            {
                frame.Camera = new Camera2D(0, math.max(7.2f, 10.4f / math.max(aspect, 0.01f)));
                return;
            }

            // How much of the height the notch, the home indicator and the texts take, from the top and the bottom.
            var screen = frame.Screen.SafeArea;
            var above = 1 - screen.Max.y + TallHud;
            var below = screen.Min.y;
            var size = (float2)tallLevel.Collision.Size + 2 * TallMargin;
            var halfHeight = 0.5f * math.max(size.y / math.max(1 - above - below, 0.1f), size.x / math.max(aspect, 0.01f));
            // Raising the camera moves the arena down, into the middle of what is left.
            frame.Camera = new Camera2D(new float2(0, (above - below) * halfHeight), halfHeight);
        }

        // Keys win over the finger. A finger steers from where it went down, like a stick; a tap dashes.
        private void MoveHero(in InputState input, float deltaTime)
        {
            var finger = input.Pointer * new float2(aspect, 1);
            if (input.WasPressed(InputButton.Pointer))
            {
                touchOnInterface = math.all(input.Pointer >= pauseArea.Min & input.Pointer < pauseArea.Max);
                anchor = finger;
                steering = !touchOnInterface;
            }

            if (!input.IsHeld(InputButton.Pointer)) steering = false;
            var tapped = gestures.Update(input, deltaTime, aspect, out var gesture) && gesture.Kind == GestureKind.Tap
                                                                                    && !touchOnInterface;

            var move = input.Move;
            if (math.all(move == 0) && steering)
            {
                var pull = finger - anchor;
                var length = math.length(pull);
                if (length > StickDeadZone) move = pull / math.max(length, StickRadius);
            }

            if (math.lengthsq(move) > 0) facing = math.normalize(move);
            if (move.x != 0) side = math.sign(move.x);
            if ((tapped || input.WasPressed(InputButton.Primary)) && rules.TryDash())
            {
                var pop = Tween2D.Scale(1.4f, 1, ArcadeRules.DashSeconds, Ease.QuadOut);
                if (tweens.Has(Player)) tweens.Set(Player, pop);
                else tweens.Add(Player, pop);
                particles.Burst(dashEffect, positions.Get(Player).Value);
            }

            var offset = rules.Dashing ? facing * (DashSpeed * deltaTime) : move * (WalkSpeed * deltaTime);
            level.Collision.View().Move(ref positions.Get(Player).Value, bodies.Get(Player).HalfSize, offset);
        }

        // The masks only allow contacts between the hero and something else.
        private void Touch(World world)
        {
            collisions.Detect(colliders.View(), positions.View());
            var slimeDue = false;
            for (var i = 0; i < collisions.Count; i++)
            {
                var contact = collisions[i];
                var other = contact.A == Player ? contact.B : contact.A;
                if (other == Coin)
                {
                    slimeDue |= rules.CollectCoin();
                    Play(coinSound, 0.6f);
                    particles.Burst(pickupEffect, positions.Get(other).Value);
                    var place = FreePlace(CoinDistance);
                    positions.Get(Coin).Value = place;
                    previous.Get(Coin).Value = place;
                }
                else if (rules.Hit())
                {
                    Play(hitSound, 0.8f);
                    particles.Burst(hitEffect, positions.Get(Player).Value);
                    shake.Add(0.8f);
                }
            }

            // After the contacts: a new body would change what they refer to.
            if (slimeDue && velocities.Count < ArcadeRules.MaxSlimes) SpawnSlime(world);
            if (!rules.Over) return;
            Phase = ArcadePhase.Over;
            if (rules.Score <= Best) return;
            Best = rules.Score;
            store.Write(BestKey, Best);
        }

        private void SpawnSlime(World world)
        {
            var place = FreePlace(SlimeDistance);
            var direction = new float2(random.NextInt(0, 2) * 2 - 1, random.NextInt(0, 2) * 2 - 1);
            var angle = math.normalize(direction * new float2(random.NextFloat(0.5f, 1), random.NextFloat(0.5f, 1)));
            var slime = world.CreateEntity();
            positions.Add(slime, new Position2D { Value = place });
            previous.Add(slime, new PreviousPosition2D { Value = place });
            velocities.Add(slime, new Velocity2D { Value = angle * SlimeSpeed });
            sprites.Add(slime, new Sprite2D { Sprite = slimeSprite, Color = uint.MaxValue, Scale = 1, Layer = 1 });
            colliders.Add(slime, Collider2D.Box(SlimeHalf, SlimeLayer, HeroLayer));
            bodies.Add(slime, new TileBody2D { HalfSize = SlimeBodyHalf });
            animations.Add(slime, SpriteAnimation2D.Play(slimeClip));
        }

        // The middle of a floor tile away from the hero.
        private float2 FreePlace(float distance)
        {
            var map = level.Collision;
            var hero = positions.Get(Player).Value;
            for (var attempt = 0; attempt < 64; attempt++)
            {
                var cell = new int2(random.NextInt(0, map.Size.x), random.NextInt(0, map.Size.y));
                // The arena is centred on the origin and its tiles are one unit.
                var place = (float2)cell + 0.5f - (float2)map.Size * 0.5f;
                if (!map.IsSolid(cell) && math.distance(place, hero) > distance) return place;
            }

            // Practically unreachable; the corner opposite the hero is always floor.
            return math.select(1, -1, hero > 0) * ((float2)map.Size * 0.5f - 1.5f);
        }

        // snippet:ember-interface-input
        // During the game the keys belong to the hero. After the screen changed, presses made for the old one are dropped.
        private InputState InterfaceInput(InputState input)
        {
            if (Phase == ArcadePhase.Playing)
                input.Pressed &= ~(RawInput.Bit(InputButton.Up) | RawInput.Bit(InputButton.Down) | RawInput.Bit(InputButton.Primary));
            else if (Phase != shown) input.Pressed &= ~InterfaceKeys;
            return input;
        }
        // endsnippet

        private void Menu(float width, bool startKey)
        {
            Board(width);
            Title(width, "EMBER RUN");
            Score(12, "BEST", Best);
            if (ui.Button(1, Wide(width, 0), "PLAY") || startKey) command = Command.Start;
            var sound = SoundOn;
            if (!ui.Toggle(2, Wide(width, -13), "SOUND", ref sound)) return;
            SoundOn = sound;
            store.Write(SoundKey, sound ? 1 : 0);
        }

        private void Hud(in Rect2D view)
        {
            Counter(UiAnchor.TopLeft, new float2(2, -2), "SCORE", rules.Score);
            // A wide screen has one line above the arena; a tall one has room for two.
            var wide = aspect >= 1.2f;
            Counter(wide ? UiAnchor.Top : UiAnchor.TopLeft, new float2(0, -2) + new float2(wide ? 0 : 2, wide ? 0 : -6), "LIVES", rules.Lives);
            var button = ui.Place(UiAnchor.TopRight, new float2(10, 6), new float2(-2, -1));
            var size = view.Max - view.Min;
            pauseArea = new Rect2D((button.Min - view.Min) / size, (button.Max - view.Min) / size);
            if (ui.Button(10, button, "II")) Phase = ArcadePhase.Paused;
        }

        private void PauseMenu(float width, bool resumeKey)
        {
            Board(width);
            Title(width, "PAUSED");
            if (ui.Button(20, Wide(width, 0), "RESUME") || resumeKey) Phase = ArcadePhase.Playing;
            if (ui.Button(21, Wide(width, -13), "MENU")) command = Command.Menu;
        }

        private void OverMenu(float width, bool startKey)
        {
            Board(width);
            Title(width, "GAME OVER");
            Score(12, "SCORE", rules.Score);
            if (ui.Button(30, Wide(width, 0), "AGAIN") || startKey) command = Command.Start;
            if (ui.Button(31, Wide(width, -13), "MENU")) command = Command.Menu;
        }

        private void Board(float width) =>
            ui.Panel(ui.Place(UiAnchor.Center, new float2(math.min(80, width - 4), 62), new float2(0, 4)), Shade);

        // Smaller on a narrow screen, so that the words keep to two short lines.
        private void Title(float width, string text) =>
            ui.Label(ui.Place(UiAnchor.Center, new float2(math.min(76, width - 6), 20), new float2(0, 23)), text,
                math.min(8, (width - 6) / 5.6f));

        private Rect2D Wide(float width, float height) =>
            ui.Place(UiAnchor.Center, new float2(math.min(44, width - 8), 10), new float2(0, height));

        // A centred "NAME 120" line.
        private void Score(float height, string name, int value)
        {
            ui.Label(ui.Place(UiAnchor.Center, new float2(30, 6), new float2(-6, height)), name, 5, TextAlign.Right);
            ui.Number(ui.Place(UiAnchor.Center, new float2(12, 6), new float2(18, height)), value, 5, TextAlign.Left);
        }

        private void Counter(UiAnchor corner, float2 offset, string name, int value)
        {
            var line = ui.Place(corner, new float2(28, 5), offset);
            ui.Label(line, name, 4.5f, TextAlign.Left);
            ui.Number(new Rect2D(new float2(math.lerp(line.Min.x, line.Max.x, 0.65f), line.Min.y), line.Max), value, 4.5f, TextAlign.Left);
        }

        // The theme runs from the menu on; the player only fades it.
        private void ChooseMusic()
        {
            if (music == null) return;
            if (SoundOn) music.Play(theme, 1, Phase == ArcadePhase.Paused ? PausedMusicVolume : MusicVolume);
            else music.Stop(0.3f);
        }

        private void Play(SoundId sound, float volume)
        {
            if (SoundOn) audio?.Play(sound, volume);
        }
    }
}
