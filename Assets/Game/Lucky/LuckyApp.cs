using System;
using Flint.Core;
using Flint.Host;
using Unity.Mathematics;

namespace Game.Lucky
{
    /// <summary>The screens of the game.</summary>
    public enum LuckyScreen
    {
        /// <summary>The content is loading.</summary>
        Loading,
        /// <summary>The title.</summary>
        Menu,
        /// <summary>A blind is being played.</summary>
        Playing,
        /// <summary>A played hand is being counted.</summary>
        Scoring,
        /// <summary>The shop between blinds.</summary>
        Shop,
        /// <summary>The run is over.</summary>
        Over,
    }

    /// <summary>
    /// Lucky Hands, a poker roguelike: eight antes of three blinds, play up to five of eight cards, buy jokers. Every
    /// picture, card, joker, panel and number, is a sprite that <see cref="Ui"/> puts in one stream, so a frame is one draw
    /// and no Canvas exists. The rules are <see cref="LuckyRun"/>.
    /// </summary>
    public sealed class LuckyApp : IFlintApp, IAudioApp, IRestingApp, IDisposable
    {
        /// <summary>The compiled atlas.</summary>
        public const string AtlasFile = "lucky.atlas.bytes";
        /// <summary>The compiled font.</summary>
        public const string FontFile = "lucky.font.bytes";
        /// <summary>The compiled particle effects.</summary>
        public const string EffectFile = "lucky.fx.bytes";
        /// <summary>Save key of the best ante reached.</summary>
        public const string BestKey = "lucky.best";
        /// <summary>Save key of the sound switch.</summary>
        public const string SoundKey = "lucky.sound";
        /// <summary>Save key of the language.</summary>
        public const string LanguageKey = "lucky.turkish";

        private const float MenuBobSeconds = 4f;
        private const float CardRatio = 124f / 88f;
        private const float TallyChips = 0.5f, TallyMult = 0.9f, TallyEnd = 1.7f;
        private const uint Gold = 0xFF40BEEC, Chips = 0xFFE0A040, Mult = 0xFF4040F0, Muted = 0xFFC8D0C0;

        private readonly IAssetProvider assets;
        private readonly ISaveStore store;
        private LuckyRun run;
        private ulong runs = 1;
        private bool turkish;
        private AssetRequest atlasRequest, fontRequest, effectRequest;
        private SpriteLibrary library;
        private BitmapFont font;
        private Ui ui;
        private ParticlePool particles;
        private EffectId scoreEffect, coinEffect;
        private AudioQueue audio;
        private SoundId pickupSound, burstSound;
        private ComponentStore<Position2D> positions;
        private ComponentStore<PreviousPosition2D> previous;
        private ComponentStore<Sprite2D> sprites;
        private readonly SpriteId[] faces = new SpriteId[LuckyCards.Count];
        private readonly SpriteId[] jokerSprites = new SpriteId[10];
        private SpriteId back, chipSign, multSign, coinSign;
        private readonly SpriteId[] blindSigns = new SpriteId[3];

        private LuckyScreen screen;
        private LuckyScreen shown;
        private readonly bool[] selected = new bool[LuckyRun.HandSize];
        private int selectedCount;
        private readonly float[] lift = new float[LuckyRun.HandSize];
        private readonly Rect2D[] handSlots = new Rect2D[LuckyRun.HandSize];
        private Rect2D playRect, discardRect, startRect, view;
        private HandKind previewKind;
        private bool previewValid;
        private float uiWidth = 56;
        private float time;
        private float2 lastPointer;
        private float awakeUntil, bobTime;
        private bool awake = true, lifting;

        // The hand that was played and how its count goes.
        private PlayOutcome outcome;
        private readonly int[] playedCards = new int[LuckyRun.MostPlayed];
        private int playedCount;
        private float tally;
        private bool tallyBurst;
        private readonly int[] indices = new int[LuckyRun.MostPlayed];

        /// <summary>Creates the game over the compiled content and a save store.</summary>
        public LuckyApp(IAssetProvider assets, ISaveStore store)
        {
            this.assets = assets ?? throw new ArgumentNullException(nameof(assets));
            this.store = store ?? throw new ArgumentNullException(nameof(store));
        }

        /// <summary>What is on the screen.</summary>
        public LuckyScreen Screen => screen;

        /// <summary>The run being played, or null in the menu.</summary>
        public LuckyRun Run => run;

        /// <summary>The best ante reached, as saved.</summary>
        public int Best { get; private set; }

        /// <summary>Whether sounds play.</summary>
        public bool SoundOn { get; private set; } = true;

        /// <summary>Whether the words are Turkish.</summary>
        public bool Turkish => turkish;

        /// <summary>The cards of the hand that are chosen.</summary>
        public int SelectedCount => selectedCount;

        /// <summary>Particles alive now.</summary>
        public int Particles => particles?.Count ?? 0;

        /// <summary>The sprites drawn in the latest frame.</summary>
        public int DrawnSprites => ui?.Stream.Count ?? 0;

        /// <summary>
        /// True when nothing moves: no count running, no particles, no card still lifting, and no pointer movement or press
        /// for a moment. The host then draws less often (see <c>FlintHost.RestingFrameInterval</c>).
        /// </summary>
        public bool Resting => screen != LuckyScreen.Loading && screen != LuckyScreen.Scoring && !awake && (particles?.Count ?? 0) == 0;

        /// <summary>Where a card of the hand is shown, in world units, for tests and tools.</summary>
        public Rect2D HandSlot(int index) => handSlots[index];

        /// <summary>The Play Hand button.</summary>
        public Rect2D PlayRect => playRect;

        /// <summary>The Discard button.</summary>
        public Rect2D DiscardRect => discardRect;

        /// <summary>The first button of the screen: Play in the menu, Next Blind in the shop, New Run when over.</summary>
        public Rect2D StartRect => startRect;

        /// <summary>The pointer position (0..1 of the screen) that is over a world rectangle.</summary>
        public float2 ScreenPoint(in Rect2D rect) => ((rect.Min + rect.Max) * 0.5f - view.Min) / (view.Max - view.Min);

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
            schema.RegisterStores(world, 8);
            positions = world.Store<Position2D>();
            previous = world.Store<PreviousPosition2D>();
            sprites = world.Store<Sprite2D>();
            Best = store.Read(BestKey);
            SoundOn = store.Read(SoundKey, 1) != 0;
            turkish = store.Read(LanguageKey) != 0;
            atlasRequest = assets.Load(AtlasFile);
            fontRequest = assets.Load(FontFile);
            effectRequest = assets.Load(EffectFile);
        }

        /// <inheritdoc/>
        public void FixedStep(World world, in InputState input, float deltaTime)
        {
            if (screen == LuckyScreen.Loading && atlasRequest.IsDone && fontRequest.IsDone && effectRequest.IsDone) Build();
        }

        /// <inheritdoc/>
        public void Render(World world, RenderFrame frame)
        {
            if (screen == LuckyScreen.Loading) return;
            frame.Camera = new Camera2D(0, 50);
            view = frame.View;
            uiWidth = (frame.SafeView.Max.x - frame.SafeView.Min.x) / math.max(view.Max.y - view.Min.y, 1e-6f) * 100;
            time += frame.DeltaTime;
            // Any pointer movement or key wakes the game for a moment, and cards still lifting keep it awake.
            var moved = math.any(frame.Input.Pointer != lastPointer) || frame.Input.Pressed != 0 || frame.Input.Held != 0;
            lastPointer = frame.Input.Pointer;
            if (moved) awakeUntil = time + 0.6f;
            // The title's cards bob for a few seconds after the last touch, then hold still.
            awake = time < awakeUntil || lifting || (screen == LuckyScreen.Menu && time < awakeUntil + MenuBobSeconds);
            if (awake) bobTime += frame.DeltaTime;
            lifting = false;
            ui.Begin(view, frame.SafeView, MenuInput(frame.Input));
            shownNow = screen;
            switch (screen)
            {
                case LuckyScreen.Menu:
                    DrawMenu();
                    break;
                case LuckyScreen.Playing:
                case LuckyScreen.Scoring:
                    DrawPlaying(frame);
                    break;
                case LuckyScreen.Shop:
                    DrawShop();
                    break;
                default:
                    DrawOver();
                    break;
            }

            particles.Update(frame.DeltaTime);
            particles.Draw(ui.Stream);
            ui.End();
            shown = shownNow;
            frame.Sprites.Prepare(sprites, positions, library.Table, view, previous, frame.Alpha, ui.Stream);
        }

        /// <inheritdoc/>
        public void Dispose()
        {
            atlasRequest?.Dispose();
            fontRequest?.Dispose();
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

        private LuckyScreen shownNow;

        private void Build()
        {
            foreach (var request in new[] { atlasRequest, fontRequest, effectRequest })
                if (!request.Succeeded) throw new InvalidOperationException($"The game could not be loaded: {request.Error}");
            library = new SpriteLibrary();
            library.AddAtlas(SpriteAtlas.Load(atlasRequest.GetBytes()));
            font = BitmapFont.Load(fontRequest.GetBytes(), library, "lucky");
            ui = new Ui(font, library, "lucky-pixel", 512)
            {
                Colors = new UiColors
                {
                    Panel = 0xE0302418, Button = 0xFF6B3A5A, Hover = 0xFF9A5C82, Pressed = 0xFF4A2840, Disabled = 0x804A3F3A,
                    Text = 0xFFFFFFFF, Accent = Gold,
                },
            };
            particles = new ParticlePool(256);
            particles.Add(EffectAsset.Load(effectRequest.GetBytes()), library);
            scoreEffect = particles.Find("score");
            coinEffect = particles.Find("coin");
            back = library.Find("lucky-card-back");
            for (var card = 0; card < LuckyCards.Count; card++) faces[card] = library.Find(LuckyCards.Sprite(card));
            for (var joker = 0; joker < jokerSprites.Length; joker++)
                jokerSprites[joker] = library.Find("joker-" + ((JokerKind)joker).ToString().ToLowerInvariant());
            chipSign = library.Find("sign-chip");
            multSign = library.Find("sign-mult");
            coinSign = library.Find("sign-coin");
            blindSigns[0] = library.Find("sign-blind-small");
            blindSigns[1] = library.Find("sign-blind-big");
            blindSigns[2] = library.Find("sign-blind-boss");
            screen = LuckyScreen.Menu;
        }

        // --- state changes

        private void StartRun()
        {
            runs++;
            run = new LuckyRun(runs * 7919UL + 11);
            ClearSelection();
            screen = LuckyScreen.Playing;
        }

        private void ClearSelection()
        {
            Array.Clear(selected, 0, selected.Length);
            selectedCount = 0;
            previewValid = false;
        }

        private void Toggle(int index)
        {
            if (selected[index]) selectedCount--;
            else if (selectedCount < LuckyRun.MostPlayed) selectedCount++;
            else return;
            selected[index] = !selected[index];
            previewValid = false;
            Sound(pickupSound, 0.4f);
        }

        private int Gather()
        {
            var count = 0;
            for (var i = 0; i < selected.Length && i < run.Hand.Count; i++)
                if (selected[i]) indices[count++] = i;
            return count;
        }

        private int[] Chosen()
        {
            var count = Gather();
            var result = new int[count];
            Array.Copy(indices, result, count);
            return result;
        }

        private void PlayHand()
        {
            var chosen = Chosen();
            if (chosen.Length == 0) return;
            playedCount = chosen.Length;
            for (var i = 0; i < chosen.Length; i++) playedCards[i] = run.Hand[chosen[i]];
            outcome = run.Play(chosen);
            tally = 0;
            tallyBurst = false;
            ClearSelection();
            screen = LuckyScreen.Scoring;
        }

        private void DiscardHand()
        {
            var chosen = Chosen();
            if (chosen.Length == 0 || !run.Discard(chosen)) return;
            ClearSelection();
            Sound(pickupSound, 0.5f);
        }

        private void AfterScoring()
        {
            switch (run.Phase)
            {
                case RunPhase.Playing:
                    screen = LuckyScreen.Playing;
                    break;
                case RunPhase.Shop:
                    screen = LuckyScreen.Shop;
                    break;
                default:
                    Best = Math.Max(Best, run.Ante);
                    store.Write(BestKey, Best);
                    screen = LuckyScreen.Over;
                    break;
            }
        }

        // --- drawing

        private InputState MenuInput(InputState input)
        {
            // Presses made for another screen are dropped.
            if (screen != shown) input.Pressed = 0;
            return input;
        }

        private string T(string english, string turkishText) => LuckyText.T(turkish, english, turkishText);

        private Rect2D Row(UiAnchor anchor, float width, float height, float x, float y) =>
            ui.Place(anchor, new float2(width, height), new float2(x, y));

        private void Text(UiAnchor anchor, float y, string text, float height, uint color = uint.MaxValue, float x = 0) =>
            ui.Label(Row(anchor, uiWidth - 4, height + 1.5f, x, y), text, height, TextAlign.Center, color);

        private void DrawMenu()
        {
            ui.Panel(Row(UiAnchor.Center, math.min(uiWidth - 6, 80), 70, 0, 4), 0xC0201810);
            var bob = math.sin(bobTime * 1.5f) * 1.2f;
            var cw = math.min(12f, uiWidth * 0.2f);
            // The four aces fanned over the title.
            for (var i = 0; i < 4; i++)
            {
                var rect = ui.Place(UiAnchor.Center, new float2(cw, cw * CardRatio), new float2((i - 1.5f) * cw * 0.85f, 24 + bob + (i == 1 || i == 2 ? 1.5f : 0)));
                ui.Image(rect, faces[i * 13]);
            }

            Text(UiAnchor.Center, 12, "LUCKY HANDS", 9, Gold);
            Text(UiAnchor.Center, 5, T("A POKER ROGUELIKE", "BİR POKER ROGUELIKE"), 3, Muted);
            startRect = Row(UiAnchor.Center, math.min(uiWidth - 14, 44), 9, 0, -6);
            if (ui.Button(1, startRect, T("PLAY", "OYNA"))) StartRun();
            var small = math.min((uiWidth - 16) * 0.5f, 22);
            if (ui.Button(2, Row(UiAnchor.Center, small, 7, -small * 0.55f, -17), turkish ? "TÜRKÇE" : "ENGLISH"))
            {
                turkish = !turkish;
                store.Write(LanguageKey, turkish ? 1 : 0);
            }

            if (ui.Button(3, Row(UiAnchor.Center, small, 7, small * 0.55f, -17), SoundOn ? T("SOUND ON", "SES AÇIK") : T("SOUND OFF", "SES KAPALI")))
            {
                SoundOn = !SoundOn;
                store.Write(SoundKey, SoundOn ? 1 : 0);
            }

            ui.Label(Row(UiAnchor.Center, 40, 4, -22, -27), T("BEST ANTE", "EN İYİ KADEME"), 3, TextAlign.Right, Muted);
            ui.Number(Row(UiAnchor.Center, 20, 4, 12, -27), Best, 3, TextAlign.Left, Gold);
        }

        private float CardWidth() => math.min(11f, (uiWidth - 6) / (LuckyRun.HandSize * 1.04f));

        private void DrawHeader()
        {
            var width = uiWidth - 4;
            ui.Panel(Row(UiAnchor.Top, width, 30, 0, -1), 0xB0201810);
            var blind = run.BlindIndex;
            ui.Image(Row(UiAnchor.TopLeft, 6.5f, 6.5f, 3, -2), blindSigns[blind]);
            ui.Label(Row(UiAnchor.TopLeft, width - 10, 4.4f, 11, -2), LuckyText.Blind(turkish, blind), 3.4f, TextAlign.Left, Gold);
            ui.Label(Row(UiAnchor.TopLeft, 22, 3.6f, 11, -6.2f), T("ANTE", "KADEME"), 2.6f, TextAlign.Left, Muted);
            ui.Number(Row(UiAnchor.TopLeft, 12, 3.6f, 27, -6.2f), run.Ante, 2.6f, TextAlign.Left, Muted);
            ui.Label(Row(UiAnchor.TopRight, 24, 4, -3, -2), T("TARGET", "HEDEF"), 2.6f, TextAlign.Right, Muted);
            ui.Number(Row(UiAnchor.TopRight, 30, 5, -3, -5.4f), run.Target, 3.8f, TextAlign.Right, Gold);
            ui.Label(Row(UiAnchor.TopLeft, 24, 4, 3, -10), T("SCORE", "PUAN"), 2.6f, TextAlign.Left, Muted);
            ui.Number(Row(UiAnchor.TopLeft, 40, 7, 3, -12), run.Score, 5.5f, TextAlign.Left);
            ui.Bar(Row(UiAnchor.Top, width - 4, 1.4f, 0, -19.5f), math.saturate((float)run.Score / math.max(run.Target, 1)), Gold);
            Counter(UiAnchor.TopLeft, 2, T("HANDS", "EL"), run.HandsLeft, Chips);
            Counter(UiAnchor.Top, 0, T("DISCARDS", "ATIŞ"), run.DiscardsLeft, Mult);
            Counter(UiAnchor.TopRight, -2, T("MONEY", "PARA"), run.Money, Gold);
            if (run.Debuffed is LuckySuit suit)
                ui.Label(Row(UiAnchor.Top, width, 3.4f, 0, -27.5f), LuckyText.Debuff(turkish, suit), 2.2f, TextAlign.Center, 0xFF6060FF);
            DrawJokers(UiAnchor.Top, -32, false);
        }

        private void Counter(UiAnchor anchor, float x, string name, long value, uint color)
        {
            var width = (uiWidth - 4) / 3;
            ui.Label(Row(anchor, width, 3, x, -21.2f), name, 2f, TextAlign.Center, Muted);
            ui.Number(Row(anchor, width, 4, x, -23.4f), value, 3f, TextAlign.Center, color);
        }

        // The jokers held, in the order that they act; in the shop a tap sells one.
        private void DrawJokers(UiAnchor anchor, float y, bool sell)
        {
            var count = run.Jokers.Count;
            var jw = math.min(7.2f, (uiWidth - 6) / LuckyRun.JokerSlots);
            var gap = jw * 1.08f;
            for (var slot = 0; slot < LuckyRun.JokerSlots; slot++)
            {
                var x = (slot - (LuckyRun.JokerSlots - 1) * 0.5f) * gap;
                var rect = Row(anchor, jw, jw * CardRatio, x, y);
                if (slot >= count)
                {
                    ui.Panel(rect, 0x60302418);
                    continue;
                }

                var joker = run.Jokers[slot];
                var touch = ui.Interact(30 + slot, rect);
                var hover = touch.Hovered ? 0.8f : 0;
                ui.Image(new Rect2D(rect.Min + new float2(0, hover), rect.Max + new float2(0, hover)), jokerSprites[(int)joker]);
                if (sell && touch.Clicked && run.Sell(slot))
                {
                    Sound(burstSound, 0.3f);
                    particles.Burst(coinEffect, (rect.Min + rect.Max) * 0.5f);
                }
            }
        }

        private void DrawPlaying(RenderFrame frame)
        {
            var scoring = screen == LuckyScreen.Scoring;
            DrawHeader();
            if (scoring) DrawTally(frame);
            else DrawPreview();
            // The hand.
            var cw = CardWidth();
            var ch = cw * CardRatio;
            var count = run.Hand.Count;
            var spacing = cw * 1.04f;
            for (var i = 0; i < LuckyRun.HandSize; i++)
            {
                if (i >= count) continue;
                var x = (i - (count - 1) * 0.5f) * spacing;
                var target = selected[i] ? 1f : 0f;
                lift[i] = math.lerp(lift[i], target, math.saturate(frame.DeltaTime * 18));
                if (math.abs(lift[i] - target) > 0.01f) lifting = true;
                var rect = Row(UiAnchor.Bottom, cw, ch, x, 15 + lift[i] * 3.5f);
                handSlots[i] = rect;
                var slot = Row(UiAnchor.Bottom, spacing, ch + 4, x, 15);
                var touch = ui.Interact(10 + i, slot, !scoring);
                if (touch.Clicked) Toggle(i);
                if (selected[i]) ui.Panel(new Rect2D(rect.Min - 0.5f, rect.Max + 0.5f), Gold);
                ui.Image(rect, faces[run.Hand[i]], scoring ? 0xFF909090 : uint.MaxValue);
            }

            ui.Label(Row(UiAnchor.BottomLeft, 14, 3, 3, 11.5f), T("DECK", "DESTE"), 2.2f, TextAlign.Left, Muted);
            ui.Number(Row(UiAnchor.BottomLeft, 12, 3, 12, 11.5f), run.DeckLeft, 2.2f, TextAlign.Left, Muted);
            var half = math.min(26, (uiWidth - 10) * 0.5f);
            playRect = Row(UiAnchor.Bottom, half, 8, -half * 0.55f, 2.5f);
            discardRect = Row(UiAnchor.Bottom, half, 8, half * 0.55f, 2.5f);
            var can = !scoring && selectedCount > 0;
            if (ui.Button(20, playRect, T("PLAY HAND", "EL OYNA"), can)) PlayHand();
            if (ui.Button(21, discardRect, T("DISCARD", "ATIŞ YAP"), can && run.DiscardsLeft > 0)) DiscardHand();
            if (scoring && frame.Input.WasPressed(InputButton.Pointer) && shown == screen) tally = math.max(tally, TallyEnd);
        }

        // What the chosen cards would be, before they are played.
        private void DrawPreview()
        {
            if (selectedCount == 0)
            {
                Text(UiAnchor.Top, -52, T("CHOOSE UP TO 5 CARDS", "EN FAZLA 5 KART SEÇ"), 2.6f, Muted);
                return;
            }

            if (!previewValid)
            {
                previewKind = LuckyHands.Evaluate(Chosen()).Kind;
                previewValid = true;
            }

            Text(UiAnchor.Top, -48, LuckyText.Kind(turkish, previewKind), 4.2f, Gold);
            var chips = LuckyHands.BaseChips(previewKind);
            var mult = LuckyHands.BaseMult(previewKind);
            var half = 14f;
            ui.Image(Row(UiAnchor.Top, 5, 5, -half - 3, -55), chipSign);
            ui.Number(Row(UiAnchor.Top, half, 5, -half * 0.5f + 2, -55), chips, 3.4f, TextAlign.Left, Chips);
            ui.Image(Row(UiAnchor.Top, 5, 5, 3, -55), multSign);
            ui.Number(Row(UiAnchor.Top, half, 5, half * 0.5f + 8, -55), mult, 3.4f, TextAlign.Left, Mult);
        }

        // The played cards, lit when they score, and the count of chips, mult and the total.
        private void DrawTally(RenderFrame frame)
        {
            tally += frame.DeltaTime;
            var cw = math.min(6f, (uiWidth - 8) / 5);
            for (var i = 0; i < playedCount; i++)
            {
                var scoringCard = (outcome.Hand.Scoring & (1 << i)) != 0;
                var rise = scoringCard && tally > 0.1f + i * 0.08f ? 2.5f : 0;
                var rect = Row(UiAnchor.Top, cw, cw * CardRatio, (i - (playedCount - 1) * 0.5f) * cw * 1.08f, -45 + rise);
                ui.Image(rect, faces[playedCards[i]], scoringCard ? uint.MaxValue : 0xFF808080);
            }

            Text(UiAnchor.Top, -54.5f, LuckyText.Kind(turkish, outcome.Score.Kind), 3.8f, Gold);
            var chips = tally >= TallyChips ? outcome.Score.Chips : (int)(outcome.Score.Chips * tally / TallyChips);
            ui.Image(Row(UiAnchor.Top, 5, 5, -21, -60), chipSign);
            ui.Number(Row(UiAnchor.Top, 14, 5, -10.5f, -60), chips, 3.4f, TextAlign.Left, Chips);
            if (tally >= TallyChips)
            {
                ui.Image(Row(UiAnchor.Top, 5, 5, 3, -60), multSign);
                ui.Number(Row(UiAnchor.Top, 14, 5, 13.5f, -60), (long)math.round(outcome.Score.Mult), 3.4f, TextAlign.Left, Mult);
            }

            if (tally >= TallyMult)
            {
                ui.Number(Row(UiAnchor.Top, uiWidth - 4, 7, 0, -65.5f), outcome.Score.Total, 5.5f, TextAlign.Center, Gold);
                if (!tallyBurst)
                {
                    tallyBurst = true;
                    particles.Burst(scoreEffect, new float2(0, -15f));
                    Sound(burstSound, 0.6f);
                }
            }

            if (tally >= TallyEnd) AfterScoring();
        }

        private void DrawShop()
        {
            ui.Panel(Row(UiAnchor.Top, uiWidth - 4, 14, 0, -1), 0xB0201810);
            ui.Label(Row(UiAnchor.TopLeft, 40, 6, 3, -3), T("SHOP", "DÜKKAN"), 5, TextAlign.Left, Gold);
            ui.Image(Row(UiAnchor.TopRight, 5, 5, -22, -3.5f), coinSign);
            ui.Number(Row(UiAnchor.TopRight, 16, 6, -4, -3), run.Money, 5, TextAlign.Left, Gold);
            ui.Label(Row(UiAnchor.TopLeft, uiWidth - 8, 3.6f, 3, -9.5f), T("BLIND CLEARED", "KÖR GEÇİLDİ"), 2.6f, TextAlign.Left, Muted);

            var jw = math.min(14f, (uiWidth - 10) * 0.36f);
            var jh = jw * CardRatio;
            var offers = run.Offers;
            for (var i = 0; i < offers.Count; i++)
            {
                var x = (i - (offers.Count - 1) * 0.5f) * (jw * 1.35f);
                var joker = offers[i];
                var rect = Row(UiAnchor.Top, jw, jh, x, -20);
                ui.Image(rect, jokerSprites[(int)joker]);
                ui.Label(Row(UiAnchor.Top, jw * 1.3f, 3.4f, x, -20 - jh - 1.5f), LuckyText.Joker(turkish, joker), 2.2f, TextAlign.Center, Gold);
                ui.Label(Row(UiAnchor.Top, jw * 1.34f, 3, x, -20 - jh - 4.6f), LuckyText.Hint(turkish, joker), 1.6f, TextAlign.Center, Muted);
                var priced = LuckyRun.PriceOf(joker);
                var buy = Row(UiAnchor.Top, jw, 6.5f, x, -20 - jh - 8.5f);
                if (ui.Button(40 + i, buy, T("BUY", "AL"), run.Money >= priced && run.Jokers.Count < LuckyRun.JokerSlots) && run.Buy(i))
                {
                    Sound(burstSound, 0.4f);
                    particles.Burst(coinEffect, (rect.Min + rect.Max) * 0.5f);
                    break;
                }

                ui.Image(Row(UiAnchor.Top, 3.4f, 3.4f, x - 3, -20 - jh - 16), coinSign);
                ui.Number(Row(UiAnchor.Top, 8, 3.6f, x + 3.5f, -20 - jh - 15.8f), priced, 2.8f, TextAlign.Left, Gold);
            }

            ui.Label(Row(UiAnchor.Bottom, uiWidth - 4, 3.6f, 0, 36.5f), T("YOUR JOKERS (TAP TO SELL)", "JOKERLERİN (SATMAK İÇİN DOKUN)"), 2.4f, TextAlign.Center, Muted);
            DrawJokers(UiAnchor.Bottom, 25, true);
            var half = math.min(26, (uiWidth - 10) * 0.5f);
            if (ui.Button(50, Row(UiAnchor.Bottom, half, 7.5f, -half * 0.55f, 14), T("REROLL", "YENİLE") + " " + run.RerollCost + "$", run.Money >= run.RerollCost)
                && run.Reroll()) Sound(pickupSound, 0.5f);
            startRect = Row(UiAnchor.Bottom, half, 7.5f, half * 0.55f, 14);
            if (ui.Button(51, startRect, T("NEXT BLIND", "SONRAKİ")))
            {
                run.NextBlind();
                ClearSelection();
                screen = LuckyScreen.Playing;
            }
        }

        private void DrawOver()
        {
            var won = run.Phase == RunPhase.Won;
            ui.Panel(Row(UiAnchor.Center, math.min(uiWidth - 6, 80), 60, 0, 4), 0xD0201810);
            Text(UiAnchor.Center, 22, won ? T("YOU WON", "KAZANDIN") : T("RUN OVER", "BİTTİ"), 8, won ? Gold : 0xFF6060FF);
            ui.Label(Row(UiAnchor.Center, 40, 4.5f, -22, 12), T("ANTE", "KADEME"), 3.4f, TextAlign.Right, Muted);
            ui.Number(Row(UiAnchor.Center, 20, 4.5f, 12, 12), run.Ante, 3.4f, TextAlign.Left, Gold);
            ui.Label(Row(UiAnchor.Center, 40, 4.5f, -22, 6), T("SCORE", "PUAN"), 3.4f, TextAlign.Right, Muted);
            ui.Number(Row(UiAnchor.Center, 20, 4.5f, 12, 6), run.Score, 3.4f, TextAlign.Left);
            ui.Label(Row(UiAnchor.Center, 40, 4.5f, -22, 0), T("BEST ANTE", "EN İYİ KADEME"), 3.4f, TextAlign.Right, Muted);
            ui.Number(Row(UiAnchor.Center, 20, 4.5f, 12, 0), Best, 3.4f, TextAlign.Left, Gold);
            startRect = Row(UiAnchor.Center, math.min(uiWidth - 14, 44), 9, 0, -9);
            if (ui.Button(60, startRect, T("NEW RUN", "YENİ OYUN"))) StartRun();
            if (ui.Button(61, Row(UiAnchor.Center, math.min(uiWidth - 14, 44), 8, 0, -20), T("MENU", "MENÜ"))) screen = LuckyScreen.Menu;
        }

        private void Sound(SoundId sound, float volume)
        {
            if (SoundOn) audio?.Play(sound, volume);
        }
    }
}
