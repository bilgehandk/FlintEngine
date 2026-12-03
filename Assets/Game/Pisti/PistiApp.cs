using System;
using Flint.Core;
using Flint.Host;
using Unity.Jobs;
using Unity.Mathematics;

namespace Game.Pisti
{
    /// <summary>What the game is doing.</summary>
    public enum PistiPhase
    {
        Loading,
        Menu,
        Shuffling,
        Dealing,
        YourTurn,
        TheirTurn,
        Settling,
        Over,
    }

    /// <summary>
    /// Pisti against the computer: the table is cards on the felt, a deck on the left, the pile in the middle, your hand at
    /// the bottom. Drag a card to the table, flick it upwards, tap it, or choose with the left and right keys and press
    /// the primary button. The cards are entities moved by tweens; the rules are <see cref="PistiGame"/>.
    /// </summary>
    public sealed class PistiApp : IFlintApp, IAudioApp, IDisposable
    {
        /// <summary>The compiled atlas.</summary>
        public const string AtlasFile = "pisti.atlas.bytes";
        /// <summary>The compiled font.</summary>
        public const string FontFile = "pisti.font.bytes";
        /// <summary>The menu baked from its Canvas.</summary>
        public const string MenuFile = "pisti-menu.screen.bytes";
        /// <summary>The compiled particle effects.</summary>
        public const string EffectFile = "pisti.fx.bytes";
        /// <summary>Save key of the games won.</summary>
        public const string WinsKey = "pisti.wins";
        /// <summary>Save key of the sound switch.</summary>
        public const string SoundKey = "pisti.sound";

        private const float CardWidth = 1.6f;
        private const float CardHeight = 2.24f;
        private const float HandSpread = 1.95f;
        private const float Lift = 0.45f;
        // Seconds between the cards of a deal, a card's flight, the computer's thinking and the pauses around a capture.
        private const float DealGap = 0.1f;
        private const float Think = 0.9f;
        private const float Landing = 0.6f;
        private const float Gather = 0.75f;
        private const float DragStart = 0.25f;

        private enum Place : byte { Deck, Hand, Pile, Stack }
        private enum Command { None, Start, Again, Menu }

        private const int StateMenu = 1;
        private const int StatePlaying = 2;
        private const int StateOver = 3;

        private readonly IAssetProvider assets;
        private readonly ISaveStore store;
        private readonly PistiGame game = new PistiGame();
        private readonly StateStack states = new StateStack();
        private ScreenTransition transition;
        // The table jolts on a pisti; only what lies on it moves, the interface keeps its place.
        private CameraShake shake = CameraShake.Create(0.45f, seed: 7);
        private GestureRecognizer gestures;
        private FlintRandom look = new FlintRandom(99);

        private AssetRequest atlasRequest, fontRequest, menuRequest, effectRequest;
        private SpriteLibrary library;
        private BitmapFont font;
        private Ui ui;
        private PistiMenuUi menu;
        private ParticlePool particles;
        private EffectId pistiEffect, captureEffect;
        private AudioQueue audio;
        private SoundId pickupSound, burstSound;

        private ComponentStore<Position2D> positions;
        private ComponentStore<PreviousPosition2D> previous;
        private ComponentStore<Sprite2D> sprites;
        private ComponentStore<Tween2D> tweens;
        private readonly Entity[] entities = new Entity[PistiCards.Count];
        private readonly SpriteId[] faces = new SpriteId[PistiCards.Count];
        private SpriteId back;

        // Where every card is and how it looks there.
        private readonly Place[] place = new Place[PistiCards.Count];
        private readonly int[] owner = new int[PistiCards.Count];
        private readonly int[] slot = new int[PistiCards.Count];
        private readonly bool[] wantsFaceUp = new bool[PistiCards.Count];
        private readonly bool[] shownFaceUp = new bool[PistiCards.Count];
        private readonly float[] flip = new float[PistiCards.Count];
        private readonly float[] wait = new float[PistiCards.Count];
        private readonly float[] delay = new float[PistiCards.Count];
        private readonly float2[] goal = new float2[PistiCards.Count];
        private readonly bool[] moving = new bool[PistiCards.Count];
        private readonly int[] gathering = new int[PistiCards.Count];
        private readonly int[] stackHeight = new int[2];
        private int gatheringCount;
        private int gatheringOwner;
        private int hiddenInPile;

        // The layout of the screen, in world units, refreshed by Render.
        private float2 deckAt, pileAt;
        private readonly float2[] stackAt = new float2[2];
        private float handY0, handY1, promptY, centerX, spread = HandSpread;
        private float aspect = 1;
        private Rect2D pointerBlocked;

        private PistiPhase phase;
        private float phaseTime;
        private int shuffleStage;
        private int selected;
        private int dragging = -1;
        private float2 dragOffset, dragStartAt;
        private bool dragMoved;
        private bool pointerOverUi;
        private Command command;
        private ulong games = 1;
        private float flash;
        private string flashText = "";
        private int lastResultPlayer;
        private PistiPhase shown;

        /// <summary>Creates the game over the compiled content and a save store.</summary>
        public PistiApp(IAssetProvider assets, ISaveStore store)
        {
            this.assets = assets ?? throw new ArgumentNullException(nameof(assets));
            this.store = store ?? throw new ArgumentNullException(nameof(store));
        }

        /// <summary>What the game is doing.</summary>
        public PistiPhase Phase => phase;
        /// <summary>The rules and the cards.</summary>
        public PistiGame Game => game;
        /// <summary>Games won, as saved.</summary>
        public int Wins { get; private set; }
        /// <summary>Whether sounds play.</summary>
        public bool SoundOn { get; private set; } = true;
        /// <summary>Particles alive now.</summary>
        public int Particles => particles?.Count ?? 0;
        /// <summary>The card being dragged, or -1.</summary>
        public int Dragging => dragging;
        /// <summary>Where a card is on the table, for tests and tools.</summary>
        public float2 PositionOf(int card) => positions.Get(entities[card]).Value;
        /// <summary>Whether a card shows its face.</summary>
        public bool IsFaceUp(int card) => shownFaceUp[card];

        /// <inheritdoc/>
        public void BindAudio(AudioQueue queue, SoundCatalog sounds)
        {
            audio = queue;
            sounds.TryFind("pickup", out pickupSound);
            sounds.TryFind("burst", out burstSound);
        }

        /// <inheritdoc/>
        public void Initialize(World world)
        {
            var schema = ComponentSchema.CreateStandard();
            schema.RegisterStores(world, PistiCards.Count + 8);
            positions = world.Store<Position2D>();
            previous = world.Store<PreviousPosition2D>();
            sprites = world.Store<Sprite2D>();
            tweens = world.Store<Tween2D>();
            Wins = store.Read(WinsKey);
            SoundOn = store.Read(SoundKey, 1) != 0;
            atlasRequest = assets.Load(AtlasFile);
            fontRequest = assets.Load(FontFile);
            menuRequest = assets.Load(MenuFile);
            effectRequest = assets.Load(EffectFile);
        }

        /// <inheritdoc/>
        public void FixedStep(World world, in InputState input, float deltaTime)
        {
            if (phase == PistiPhase.Loading)
            {
                if (atlasRequest.IsDone && fontRequest.IsDone && menuRequest.IsDone && effectRequest.IsDone) Build(world);
                return;
            }

            new SnapshotPositionsJob { Positions = positions.View(), Previous = previous.View() }.Run();
            if (transition.Update(deltaTime)) SwapBehindTheCover();
            if (command != Command.None && !transition.Active) BeginTransition();
            while (states.Apply(out var change)) Entered(change.To);

            phaseTime -= deltaTime;
            flash = math.max(flash - deltaTime, 0);
            shake.Step(deltaTime);
            RunPhase(input, deltaTime);
            Animate(deltaTime);
            new TweenJob { Tweens = tweens.View(), Positions = positions.View(), Sprites = sprites.View(), DeltaTime = deltaTime }.Run();
            ApplyDrag(input);
        }

        /// <inheritdoc/>
        public void Render(World world, RenderFrame frame)
        {
            aspect = frame.Screen.Aspect;
            if (phase == PistiPhase.Loading) return;
            // Wide screens show 13 units across at the least, and everything the height needs.
            var half = math.max(8.2f, 7.4f / math.max(aspect, 0.01f));
            frame.Camera = new Camera2D(0, half);
            Layout(frame);
            // After the layout: the cards keep their places while the camera moves.
            frame.Camera.Center = shake.OffsetAt(frame.Alpha);

            var view = frame.View;
            uiWidth = (frame.SafeView.Max.x - frame.SafeView.Min.x) / math.max(view.Max.y - view.Min.y, 1e-6f) * 100;
            ui.Begin(view, frame.SafeView, MenuInput(frame.Input));
            switch (phase)
            {
                case PistiPhase.Menu:
                    DrawMenu(frame);
                    break;
                case PistiPhase.Over:
                    DrawOver(view);
                    break;
                default:
                    DrawTable(view);
                    break;
            }

            particles.Update(frame.DeltaTime);
            particles.Draw(ui.Stream);
            // The cover goes into the same frame, over everything drawn so far.
            var covered = DrawCover(frame.View);
            ui.End();
            pointerOverUi = !covered && ui.PointerOverUi;
            shown = phase;
            frame.Sprites.Prepare(sprites, positions, library.Table, view, previous, frame.Alpha, ui.Stream);
        }

        /// <inheritdoc/>
        public void Dispose()
        {
            atlasRequest?.Dispose();
            fontRequest?.Dispose();
            menuRequest?.Dispose();
            effectRequest?.Dispose();
            ui?.Dispose();
            ui = null;
            particles?.Dispose();
            particles = null;
            font?.Dispose();
            font = null;
            library?.Dispose();
            library = null;
        }

        private void Build(World world)
        {
            foreach (var request in new[] { atlasRequest, fontRequest, menuRequest, effectRequest })
                if (!request.Succeeded) throw new InvalidOperationException($"The game could not be loaded: {request.Error}");
            library = new SpriteLibrary();
            library.AddAtlas(SpriteAtlas.Load(atlasRequest.GetBytes()));
            font = BitmapFont.Load(fontRequest.GetBytes(), library, "pisti");
            ui = new Ui(font, library, "pisti-pixel", 512);
            menu = new PistiMenuUi(UiScreen.Load(menuRequest.GetBytes()));
            particles = new ParticlePool(256);
            particles.Add(EffectAsset.Load(effectRequest.GetBytes()), library);
            pistiEffect = particles.Find("pisti");
            captureEffect = particles.Find("capture");
            back = library.Find("card-back");
            for (var card = 0; card < PistiCards.Count; card++)
            {
                faces[card] = library.Find(PistiCards.Sprite(card));
                var e = world.CreateEntity();
                entities[card] = e;
                positions.Add(e, default);
                previous.Add(e, default);
                sprites.Add(e, new Sprite2D { Sprite = back, Color = uint.MaxValue, Scale = 1, Layer = (short)card });
                tweens.Add(e, Tween2D.Move(0, 0, 1));
            }

            states.Push(StateMenu);
            while (states.Apply(out var change)) Entered(change.To);
        }

        // --- states

        private void Entered(int state)
        {
            if (state == StateMenu)
            {
                phase = PistiPhase.Menu;
                RestAllOnTheDeck(false);
            }
            else if (state == StatePlaying) StartGame();
            else if (state == StateOver)
            {
                phase = PistiPhase.Over;
                phaseTime = 0;
            }
        }

        private void BeginTransition()
        {
            // The press that asked for it is over; the cover hides what changes.
            transition.Start(0.6f);
        }

        private void SwapBehindTheCover()
        {
            var next = command;
            command = Command.None;
            if (next == Command.Menu) states.Reset(StateMenu);
            else if (next != Command.None) states.Reset(StatePlaying);
        }

        // --- the game

        private void StartGame()
        {
            games++;
            game.Start(games * 7919UL + 11);
            finishing = false;
            RestAllOnTheDeck(true);
            stackHeight[0] = stackHeight[1] = 0;
            gatheringCount = 0;
            hiddenInPile = 0;
            phase = PistiPhase.Shuffling;
            shuffleStage = 1;
            phaseTime = 0.7f;
            AssignDelays();
        }

        private void RestAllOnTheDeck(bool shuffled)
        {
            for (var card = 0; card < PistiCards.Count; card++)
            {
                place[card] = Place.Deck;
                owner[card] = 0;
                slot[card] = shuffled ? (int)(look.NextUInt() % 52) : card;
                wantsFaceUp[card] = false;
                if (shownFaceUp[card]) flip[card] = 0.0001f;
            }

            shuffleStage = 0;
            stackHeight[0] = stackHeight[1] = 0;
        }

        // Every card of the shuffle moves a little after the one before it.
        private void AssignDelays()
        {
            for (var card = 0; card < PistiCards.Count; card++) delay[card] = (slot[card] % 52) * 0.008f;
        }

        private void DealFirst()
        {
            var k = 0;
            for (var i = 0; i < game.PileCount; i++)
            {
                var card = game.PileAt(i);
                MoveTo(card, Place.Pile, 0, i, i == game.PileCount - 1, k++ * DealGap);
            }

            hiddenInPile = game.PileCount - 1;
            ArrangeHands(k, true);
            ArrangeDeck();
            phase = PistiPhase.Dealing;
            phaseTime = k * DealGap + 8 * DealGap + 0.6f;
        }

        private void DealMore()
        {
            game.Deal();
            ArrangeHands(0, true);
            ArrangeDeck();
            phase = PistiPhase.Dealing;
            phaseTime = 8 * DealGap + 0.6f;
        }

        // The cards of the hands, one after the other from the deck: the player at the bottom first.
        private void ArrangeHands(int first, bool deal)
        {
            var k = first;
            for (var player = 0; player < 2; player++)
                for (var i = 0; i < game.HandCount(player); i++)
                    MoveTo(game.Hand(player, i), Place.Hand, player, i, player == 0, deal ? k++ * DealGap : 0);
        }

        private void ArrangeDeck()
        {
            for (var i = 0; i < game.DeckCount; i++) MoveTo(game.DeckAt(i), Place.Deck, 0, i, false, 0);
        }

        private void MoveTo(int card, Place where, int who, int index, bool faceUp, float after)
        {
            place[card] = where;
            owner[card] = who;
            slot[card] = index;
            wantsFaceUp[card] = faceUp;
            delay[card] = after;
        }

        private void BeginTurn()
        {
            if (game.Over)
            {
                Finish();
                return;
            }

            if (game.NeedsDeal)
            {
                DealMore();
                return;
            }

            selected = math.min(selected, math.max(game.HandCount(0) - 1, 0));
            if (game.Turn == 0) phase = PistiPhase.YourTurn;
            else
            {
                phase = PistiPhase.TheirTurn;
                phaseTime = Think;
            }
        }

        private void Finish()
        {
            var last = game.LastCapturer;
            var leftover = game.PileCount;
            for (var i = 0; i < leftover; i++) gathering[i] = game.PileAt(i);
            gatheringCount = leftover;
            gatheringOwner = last < 0 ? 0 : last;
            game.Finish();
            GatherPile();
            lastResultPlayer = game.Winner;
            if (game.Winner == 0)
            {
                Wins++;
                store.Write(WinsKey, Wins);
            }

            phase = PistiPhase.Settling;
            phaseTime = Gather + 0.5f;
            finishing = true;
        }

        private void PlayCard(int player, int index)
        {
            var before = game.PileCount;
            for (var i = 0; i < before; i++) gathering[i] = game.PileAt(i);
            var result = game.Play(player, index);
            gathering[before] = result.Card;
            // The card lands on the pile face up.
            MoveTo(result.Card, Place.Pile, 0, before, true, 0);
            ArrangeHands(0, false);
            selected = math.min(selected, math.max(game.HandCount(0) - 1, 0));
            if (result.Captured)
            {
                gatheringCount = before + 1;
                gatheringOwner = player;
                phase = PistiPhase.Settling;
                phaseTime = Landing;
                captureArmed = true;
                if (result.Pisti)
                {
                    flashText = PistiCards.Rank(result.Card) == PistiCards.Jack ? "ÇİFTE PİŞTİ" : "PİŞTİ";
                    flash = 1.4f;
                    particles.Burst(pistiEffect, pileAt);
                    shake.Add(0.8f);
                    Play(burstSound, 0.7f);
                }
            }
            else
            {
                phase = PistiPhase.Settling;
                phaseTime = 0.5f;
                captureArmed = false;
            }
        }

        private bool captureArmed;
        // The game is decided; the result is shown once the last pile has been gathered.
        private bool finishing;

        private void RunPhase(in InputState input, float deltaTime)
        {
            switch (phase)
            {
                case PistiPhase.Shuffling:
                    if (phaseTime > 0) break;
                    if (shuffleStage == 1)
                    {
                        shuffleStage = 2;
                        phaseTime = 0.9f;
                        for (var card = 0; card < PistiCards.Count; card++) delay[card] = (slot[card] % 52) * 0.006f;
                    }
                    else
                    {
                        shuffleStage = 0;
                        DealFirst();
                    }

                    break;
                case PistiPhase.Dealing:
                    if (phaseTime <= 0) BeginTurn();
                    break;
                case PistiPhase.YourTurn:
                    HandleHand(input, deltaTime);
                    break;
                case PistiPhase.TheirTurn:
                    if (phaseTime <= 0) PlayCard(1, PistiOpponent.Choose(game, 1));
                    break;
                case PistiPhase.Settling:
                    if (phaseTime > 0) break;
                    if (captureArmed)
                    {
                        captureArmed = false;
                        GatherPile();
                        phaseTime = Gather;
                    }
                    else if (finishing)
                    {
                        finishing = false;
                        states.Replace(StateOver);
                    }
                    else if (states.Current != StateOver) BeginTurn();
                    break;
            }
        }

        // The pile goes to the stack of whoever took it, one card after the other.
        private void GatherPile()
        {
            for (var i = 0; i < gatheringCount; i++)
            {
                var card = gathering[i];
                MoveTo(card, Place.Stack, gatheringOwner, stackHeight[gatheringOwner]++, false, i * 0.05f);
            }

            if (gatheringCount > 0) particles.Burst(captureEffect, stackAt[gatheringOwner]);
            if (gatheringCount > 0) Play(pickupSound, 0.5f);
            gatheringCount = 0;
        }

        // --- your hand

        private void HandleHand(in InputState input, float deltaTime)
        {
            var count = game.HandCount(0);
            if (count == 0) return;
            var any = gestures.Update(input, deltaTime, aspect, out var gesture);
            var flickedUp = any && gesture.Kind == GestureKind.Swipe && gesture.Swipe == SwipeDirection.Up;

            if (dragging < 0 && input.WasPressed(InputButton.Pointer) && !pointerOverUi)
            {
                var hit = HandCardAt(input.PointerWorld);
                if (hit >= 0)
                {
                    dragging = hit;
                    var card = game.Hand(0, hit);
                    dragOffset = positions.Get(entities[card]).Value - input.PointerWorld;
                    dragStartAt = input.PointerWorld;
                    dragMoved = false;
                    selected = hit;
                }
            }

            if (dragging >= 0 && math.distance(input.PointerWorld, dragStartAt) > DragStart) dragMoved = true;
            if (dragging >= 0 && (input.WasReleased(InputButton.Pointer) || !input.IsHeld(InputButton.Pointer)))
            {
                var index = dragging;
                var card = game.Hand(0, index);
                var at = positions.Get(entities[card]).Value;
                dragging = -1;
                // Tapped, flicked upwards, or let go above the hand: it goes to the table.
                if (!dragMoved || flickedUp || at.y > handY0 + 1.5f) PlayCard(0, index);
                return;
            }

            if (input.WasPressed(InputButton.Left)) selected = (selected + count - 1) % count;
            if (input.WasPressed(InputButton.Right)) selected = (selected + 1) % count;
            if (dragging < 0 && (input.WasPressed(InputButton.Primary) || input.WasPressed(InputButton.Up)) && !pointerOverUi) PlayCard(0, selected);
        }

        private int HandCardAt(float2 world)
        {
            // The one drawn on top is the one with the highest slot.
            for (var i = game.HandCount(0) - 1; i >= 0; i--)
            {
                var card = game.Hand(0, i);
                var at = positions.Get(entities[card]).Value;
                if (math.abs(world.x - at.x) <= CardWidth * 0.5f && math.abs(world.y - at.y) <= CardHeight * 0.5f) return i;
            }

            return -1;
        }

        private void ApplyDrag(in InputState input)
        {
            if (dragging < 0 || dragging >= game.HandCount(0)) return;
            var card = game.Hand(0, dragging);
            var at = input.PointerWorld + dragOffset;
            tweens.Get(entities[card]) = Tween2D.Move(at, at, 1);
            positions.Get(entities[card]).Value = at;
        }

        // --- animation of the cards

        private void Animate(float deltaTime)
        {
            for (var card = 0; card < PistiCards.Count; card++)
            {
                var e = entities[card];
                var isDragged = dragging >= 0 && dragging < game.HandCount(0) && game.Hand(0, dragging) == card && place[card] == Place.Hand;
                Target(card, out var at, out var rotation, out var layer);
                ref var sprite = ref sprites.Get(e);
                if (!isDragged)
                {
                    if (math.distancesq(at, goal[card]) > 1e-6f)
                    {
                        goal[card] = at;
                        wait[card] = delay[card];
                        delay[card] = 0;
                        moving[card] = true;
                    }

                    if (moving[card])
                    {
                        wait[card] -= deltaTime;
                        if (wait[card] <= 0)
                        {
                            var from = positions.Get(e).Value;
                            var seconds = math.clamp(0.22f + 0.025f * math.distance(from, at), 0.22f, 0.55f);
                            tweens.Get(e) = Tween2D.Move(from, at, seconds, Ease.QuadOut);
                            moving[card] = false;
                            wait[card] = 0;
                        }
                    }
                }

                var flying = moving[card] || !tweens.Get(e).Finished;
                sprite.Layer = (short)(layer + (flying || isDragged ? 300 : 0));
                sprite.Rotation += (rotation - sprite.Rotation) * math.min(1, 12 * deltaTime);
                var baseScale = isDragged ? 1.12f : 1;
                var needsFlip = wantsFaceUp[card] != shownFaceUp[card];
                if (needsFlip && flip[card] == 0 && wait[card] <= 0 && !moving[card]) flip[card] = 0.0001f;
                if (flip[card] > 0)
                {
                    flip[card] += deltaTime / 0.22f;
                    if (flip[card] >= 0.5f && shownFaceUp[card] != wantsFaceUp[card])
                    {
                        shownFaceUp[card] = wantsFaceUp[card];
                        sprite.Sprite = shownFaceUp[card] ? faces[card] : back;
                    }

                    if (flip[card] >= 1) flip[card] = 0;
                }

                sprite.Scale = new float2(baseScale * (flip[card] > 0 ? math.abs(math.cos(math.PI * flip[card])) : 1), baseScale);
            }
        }

        // Where a card belongs: its place, a slight turn, and its layer.
        private void Target(int card, out float2 at, out float rotation, out short layer)
        {
            var jitter = new float2(((card * 37) % 7 - 3) * 0.06f, ((card * 53) % 5 - 2) * 0.06f);
            switch (place[card])
            {
                case Place.Hand:
                {
                    var count = math.max(game.HandCount(owner[card]), 1);
                    var x = centerX + (slot[card] - (count - 1) * 0.5f) * spread;
                    var y = owner[card] == 0 ? handY0 : handY1;
                    if (owner[card] == 0 && slot[card] == selected && phase == PistiPhase.YourTurn) y += Lift;
                    at = new float2(x, y);
                    rotation = owner[card] == 0 ? 0 : math.PI;
                    layer = (short)(100 + slot[card]);
                    break;
                }
                case Place.Pile:
                    at = pileAt + jitter;
                    rotation = jitter.x * 1.6f;
                    layer = (short)(200 + slot[card]);
                    break;
                case Place.Stack:
                    at = stackAt[owner[card]] + new float2(0, slot[card] * 0.012f);
                    rotation = 0.05f * ((card * 13) % 5 - 2);
                    layer = (short)(10 + slot[card]);
                    break;
                default:
                {
                    var spreadOut = shuffleStage == 1 ? ((slot[card] % 2 == 0 ? -1 : 1) * (1.8f + (slot[card] % 5) * 0.25f)) : 0;
                    at = (shuffleStage == 1 ? pileAt : deckAt) + new float2(spreadOut, shuffleStage == 1 ? ((slot[card] % 3) - 1) * 0.5f : slot[card] * 0.004f);
                    rotation = shuffleStage == 1 ? spreadOut * 0.08f : 0;
                    layer = (short)slot[card];
                    break;
                }
            }
        }

        private void Layout(RenderFrame frame)
        {
            var safe = frame.SafeView;
            centerX = 0;
            handY0 = safe.Min.y + 1.5f;
            handY1 = safe.Max.y - 1.5f - 2.2f;
            var width = safe.Max.x - safe.Min.x;
            spread = math.clamp((width - 6f) / 4f, 1.0f, HandSpread);
            deckAt = new float2(safe.Min.x + 1.3f, phase == PistiPhase.Menu ? -40f : 0.2f);
            pileAt = new float2(0.8f, 0.2f);
            stackAt[0] = new float2(safe.Max.x - 1.3f, handY0 + 0.4f);
            stackAt[1] = new float2(safe.Max.x - 1.3f, handY1 - 0.4f);
            promptY = handY0 + 2.15f;
        }

        // --- drawing the interface

        private InputState MenuInput(InputState input)
        {
            // Presses made for another screen are dropped.
            if (phase != shown) input.Pressed = 0;
            return input;
        }

        // snippet:ui-screen
        // menu = new PistiMenuUi(UiScreen.Load(bytes)); called between ui.Begin and ui.End.
        private void DrawMenu(RenderFrame frame)
        {
            menu.Wins.SetNumber(Wins);
            menu.Sound.Value = SoundOn ? 1 : 0;
            menu.Screen.Draw(ui, frame.Screen.Size, frame.DeltaTime);
            if (menu.Play.Clicked) command = Command.Start;
            if (!menu.Sound.Changed) return;
            SoundOn = menu.Sound.Value > 0.5f;
            store.Write(SoundKey, SoundOn ? 1 : 0);
        }
        // endsnippet

        private void DrawTable(in Rect2D view)
        {
            viewUnit = (view.Max.y - view.Min.y) / 100;
            // The scores beside the stacks, and what is left in the deck.
            Counter(stackAt[1] + new float2(-1.3f, 1.7f), "RAKİP", game.Score(1), 2.4f);
            Counter(stackAt[0] + new float2(-1.3f, 1.9f), "SEN", game.Score(0), 2.4f);
            Text(deckAt + new float2(-0.6f, -1.8f), "DESTE", 2.2f, TextAlign.Left);
            Number(deckAt + new float2(1.9f, -1.8f), game.DeckCount, 2.2f);
            if (phase == PistiPhase.YourTurn) TextC(new float2(centerX, promptY), dragging >= 0 ? "KARTI MASAYA BIRAK" : "SIRA SENDE", 2.4f);
            else if (phase == PistiPhase.TheirTurn) TextC(new float2(centerX, promptY), "DÜŞÜNÜYOR", 2.4f);
            if (flash > 0) TextC(pileAt + new float2(0, 2.8f), flashText, 3.4f + math.sin(flash * 9) * 0.3f, 0xFF5AD6FF);
            var back = ui.Place(UiAnchor.TopRight, new float2(16, 6), new float2(-2, -1.5f));
            if (ui.Button(40, back, "MENÜ")) command = Command.Menu;
        }

        private void DrawOver(in Rect2D view)
        {
            var width = math.min(84, uiWidth - 6);
            ui.Panel(ui.Place(UiAnchor.Center, new float2(width, 84)), 0xD0140E10);
            var title = lastResultPlayer == 0 ? "KAZANDIN" : lastResultPlayer == 1 ? "KAYBETTİN" : "BERABERE";
            ui.Label(ui.Place(UiAnchor.Center, new float2(width - 4, 14), new float2(0, 30)), title, 9, TextAlign.Center, lastResultPlayer == 0 ? 0xFF5AD6FFu : uint.MaxValue);
            Row("SEN", game.Score(0), 18, 5, uint.MaxValue);
            Row("RAKİP", game.Score(1), 10, 5, uint.MaxValue);
            Row("PİŞTİ", game.Pistis(0), 2, 3.5f, 0xFFC8DCCB);
            if (ui.Button(41, ui.Place(UiAnchor.Center, new float2(math.min(40, width - 8), 10), new float2(0, -14)), "TEKRAR")) command = Command.Again;
            if (ui.Button(42, ui.Place(UiAnchor.Center, new float2(math.min(40, width - 8), 10), new float2(0, -27)), "MENÜ")) command = Command.Menu;
        }

        private void Row(string name, long value, float y, float height, uint color)
        {
            ui.Label(ui.Place(UiAnchor.Center, new float2(40, height + 1), new float2(-22, y)), name, height, TextAlign.Right, color);
            ui.Number(ui.Place(UiAnchor.Center, new float2(20, height + 1), new float2(12, y)), value, height, TextAlign.Left, color);
        }

        private bool DrawCover(in Rect2D view)
        {
            if (!transition.Active) return false;
            var alpha = (uint)(transition.Cover * 255) << 24;
            ui.Panel(new Rect2D(view.Min, view.Max), 0x00140E10 | alpha);
            return true;
        }

        private void Counter(float2 at, string name, int value, float height)
        {
            Text(at + new float2(-1.2f, 0), name, height, TextAlign.Left);
            Number(at + new float2(1.4f, 0), value, height);
        }

        // Text at a world position, sized in world units, through the interface so it measures like every other text.
        private void Text(float2 at, string text, float height, TextAlign align, uint? color = null)
        {
            height *= TextScale;
            var wide = height * 12;
            var x = align == TextAlign.Left ? at.x : align == TextAlign.Right ? at.x - wide : at.x - wide * 0.5f;
            var rect = new Rect2D(new float2(x, at.y - height * 0.6f), new float2(x + wide, at.y + height * 0.6f));
            ui.Label(rect, text, height / viewUnit, align, color);
        }

        private void TextC(float2 at, string text, float height, uint color = uint.MaxValue) =>
            Text(at, text, height, TextAlign.Center, color);

        private void Number(float2 at, long value, float height)
        {
            height *= TextScale;
            var rect = new Rect2D(new float2(at.x, at.y - height * 0.6f), new float2(at.x + height * 6, at.y + height * 0.6f));
            ui.Number(rect, value, height / viewUnit, TextAlign.Left);
        }

        private const float TextScale = 0.42f;
        private float viewUnit = 0.1f;
        private float uiWidth = 56;

        private void Play(SoundId sound, float volume)
        {
            if (SoundOn) audio?.Play(sound, volume);
        }
    }
}
