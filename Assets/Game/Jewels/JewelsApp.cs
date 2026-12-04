using System;
using Flint.Core;
using Flint.Host;
using Unity.Jobs;
using Unity.Mathematics;

namespace Game.Jewels
{
    /// <summary>What the game is doing.</summary>
    public enum JewelsPhase
    {
        /// <summary>The content is loading.</summary>
        Loading,
        /// <summary>The player's turn.</summary>
        Waiting,
        /// <summary>Two tiles change places.</summary>
        Swapping,
        /// <summary>Two tiles try to change places and come back.</summary>
        Returning,
        /// <summary>Matched tiles disappear.</summary>
        Popping,
        /// <summary>Tiles fall into the holes.</summary>
        Falling,
        /// <summary>No moves are left.</summary>
        Over,
    }

    /// <summary>
    /// A match three game: swap neighbouring tiles to make lines of three or more, with a limited number of moves.
    /// Drag a tile onto its neighbour, tap one and then the other, or move the cursor with the arrows, grab with the
    /// primary button and press the arrow to swap. The rules are <see cref="MatchBoard"/>; one entity stands for each
    /// cell and is drawn away from it while its tile travels.
    /// </summary>
    public sealed class JewelsApp : IFlintApp, IAudioApp, IDisposable
    {
        /// <summary>The compiled atlas.</summary>
        public const string AtlasFile = "jewels.atlas.bytes";
        /// <summary>The compiled font.</summary>
        public const string FontFile = "jewels.font.bytes";
        /// <summary>The compiled particle effects.</summary>
        public const string EffectFile = "jewels.fx.bytes";
        /// <summary>Save key of the best score.</summary>
        public const string BestKey = "jewels.best";
        /// <summary>Moves of a game.</summary>
        public const int Moves = 20;

        private const int Columns = 7;
        private const int Rows = 8;
        private const int Cells = Columns * Rows;
        private const float SwapTime = 0.16f;
        private const float PopTime = 0.2f;
        private const float FallTime = 0.12f;
        private const float DragStart = 0.45f;
        private const float HintAfter = 5;
        private const float RestingScale = 0.94f;
        private static readonly string[] Kinds = { "ruby", "amber", "topaz", "emerald", "sapphire" };
        // The middle of cell (0, 0).
        private static readonly float2 Origin = new float2(-(Columns - 1) * 0.5f, -4.4f);

        private readonly IAssetProvider assets;
        private readonly ISaveStore store;
        private readonly ulong seed;
        // Who draws the board when the game itself does not.
        private readonly IJewelsView elsewhere;
        private readonly float[] sizes = new float[Cells];
        private AssetRequest atlasRequest, fontRequest, effectRequest;
        private SpriteLibrary library;
        private BitmapFont font;
        private Ui ui;
        private ParticlePool particles;
        private EffectId pop, special;
        private AudioQueue audio;
        private SoundId pickupSound, burstSound;
        private CameraShake shake = CameraShake.Create(0.3f, seed: 11);
        private MatchBoard board;

        private ComponentStore<Position2D> positions;
        private ComponentStore<PreviousPosition2D> previous;
        private ComponentStore<Sprite2D> sprites;
        private readonly Entity[] gems = new Entity[Cells];
        private Entity frameMark;
        private readonly SpriteId[] faces = new SpriteId[Kinds.Length + 1];

        // How the tile of each cell travels: it starts this far from home and arrives after its time.
        private readonly float2[] from = new float2[Cells];
        private readonly float[] time = new float[Cells];
        private readonly float[] duration = new float[Cells];

        private JewelsPhase phase;
        private float phaseTime;
        private int2 swapA, swapB;
        private int2 pressed = -1;
        private float2 pressedAt;
        private bool grabbed;
        private int chain;
        private float idle;
        private int2 hintA, hintB;
        private float shuffledFor;
        private Rect2D view;
        private ulong games;

        /// <summary>Creates the game over the compiled content and a save store.</summary>
        public JewelsApp(IAssetProvider assets, ISaveStore store, ulong seed = 1, IJewelsView view = null)
        {
            elsewhere = view;
            this.assets = assets ?? throw new ArgumentNullException(nameof(assets));
            this.store = store ?? throw new ArgumentNullException(nameof(store));
            this.seed = seed;
        }

        /// <summary>What the game is doing.</summary>
        public JewelsPhase Phase => phase;
        /// <summary>The tiles.</summary>
        public MatchBoard Board => board;
        /// <summary>Points of this game.</summary>
        public int Score { get; private set; }
        /// <summary>The most points of any game, as saved.</summary>
        public int Best { get; private set; }
        /// <summary>Swaps left.</summary>
        public int MovesLeft { get; private set; }
        /// <summary>The chosen cell, or (-1, -1).</summary>
        public int2 Selected { get; private set; } = -1;
        /// <summary>Where the keys are.</summary>
        public int2 Cursor { get; private set; } = new int2(Columns / 2, Rows / 2);
        /// <summary>Whether a possible move is being pointed out.</summary>
        public bool Hinting => phase == JewelsPhase.Waiting && idle >= HintAfter;

        /// <summary>Where a cell is on the screen of the latest frame, from (0,0) bottom left to (1,1).</summary>
        public float2 ScreenOf(int2 cell) => (Shown(Home(cell)) - view.Min) / (view.Max - view.Min);
        /// <summary>Columns and rows of the board.</summary>
        public static int2 Size => new int2(Columns, Rows);
        /// <summary>The middle of a cell on the board.</summary>
        public static float2 MiddleOf(int2 cell) => Home(cell);
        /// <summary>The cell the frame is on: the chosen one, or where the keys are.</summary>
        public int2 Marked => grabbed || Selected.x < 0 ? Cursor : Selected;

        /// <summary>The tile of a cell; only once the content has loaded.</summary>
        public JewelsTile Tile(int2 cell)
        {
            if (!Inside(cell) || phase == JewelsPhase.Loading) throw new ArgumentOutOfRangeException(nameof(cell));
            var i = cell.y * Columns + cell.x;
            return new JewelsTile(board[cell], positions.Get(gems[i]).Value, previous.Get(gems[i]).Value, sizes[i] / RestingScale);
        }

        /// <inheritdoc />
        public void BindAudio(AudioQueue queue, SoundCatalog sounds)
        {
            audio = queue;
            sounds.TryFind("pickup", out pickupSound);
            sounds.TryFind("burst", out burstSound);
        }

        /// <inheritdoc />
        public void Initialize(World world)
        {
            ComponentSchema.CreateStandard().RegisterStores(world, Cells * 2 + 4);
            positions = world.Store<Position2D>();
            previous = world.Store<PreviousPosition2D>();
            sprites = world.Store<Sprite2D>();
            Best = store.Read(BestKey);
            atlasRequest = assets.Load(AtlasFile);
            fontRequest = assets.Load(FontFile);
            effectRequest = assets.Load(EffectFile);
        }

        /// <inheritdoc />
        public void FixedStep(World world, in InputState input, float deltaTime)
        {
            if (phase == JewelsPhase.Loading)
            {
                if (atlasRequest.IsDone && fontRequest.IsDone && effectRequest.IsDone) Build(world);
                return;
            }

            new SnapshotPositionsJob { Positions = positions.View(), Previous = previous.View() }.Run();
            shake.Step(deltaTime);
            shuffledFor = math.max(shuffledFor - deltaTime, 0);
            phaseTime += deltaTime;
            var arrived = Travel(deltaTime);
            switch (phase)
            {
                case JewelsPhase.Waiting:
                    idle += deltaTime;
                    Read(input);
                    break;
                case JewelsPhase.Swapping:
                    if (arrived) Pop();
                    break;
                case JewelsPhase.Returning:
                    if (arrived) Rest();
                    break;
                case JewelsPhase.Popping:
                    if (phaseTime >= PopTime) Collapse();
                    break;
                case JewelsPhase.Falling:
                    if (!arrived) break;
                    if (board.FindMatches() > 0)
                    {
                        chain++;
                        Score += Worth();
                        Enter(JewelsPhase.Popping);
                    }
                    else EndTurn();

                    break;
                case JewelsPhase.Over:
                    if (input.WasPressed(InputButton.Start)) NewGame();
                    break;
            }

            Show();
        }

        /// <inheritdoc />
        public void Render(World world, RenderFrame frame)
        {
            if (phase == JewelsPhase.Loading) return;
            // Tall screens show the whole width of the board and wide ones its whole height.
            var half = math.max(7.4f, 3.9f / math.max(frame.Screen.Aspect, 0.01f));
            frame.Camera = new Camera2D(0, half);
            view = frame.View;
            frame.Camera.Center = shake.OffsetAt(frame.Alpha);

            ui.Begin(view, frame.SafeView, frame.Input);
            ui.Label(ui.Place(UiAnchor.Top, new float2(40, 4), new float2(0, -3)), "SKOR", 3, TextAlign.Center, 0xFFB9C4D6u);
            ui.Number(ui.Place(UiAnchor.Top, new float2(40, 7), new float2(0, -7)), Score, 6);
            ui.Label(ui.Place(UiAnchor.TopLeft, new float2(20, 3), new float2(2, -3)), "HAMLE", 2.4f, TextAlign.Left, 0xFFB9C4D6u);
            ui.Number(ui.Place(UiAnchor.TopLeft, new float2(20, 5), new float2(2, -7)), MovesLeft, 4, TextAlign.Left);
            ui.Label(ui.Place(UiAnchor.TopRight, new float2(20, 3), new float2(-2, -3)), "EN İYİ", 2.4f, TextAlign.Right, 0xFFB9C4D6u);
            ui.Number(ui.Place(UiAnchor.TopRight, new float2(20, 5), new float2(-2, -7)), Best, 4, TextAlign.Right);
            if (shuffledFor > 0) ui.Label(ui.Place(UiAnchor.Bottom, new float2(50, 5), new float2(0, 4)), "KARIŞTIRILDI", 3.4f);
            if (phase == JewelsPhase.Over)
            {
                ui.Panel(ui.Place(UiAnchor.Center, new float2(48, 34)), 0xE8201418);
                ui.Label(ui.Place(UiAnchor.Center, new float2(44, 8), new float2(0, 10)), "BİTTİ", 6);
                ui.Number(ui.Place(UiAnchor.Center, new float2(44, 7), new float2(0, 1)), Score, 5, TextAlign.Center, 0xFF5AD6FFu);
                if (ui.Button(1, ui.Place(UiAnchor.Center, new float2(34, 8), new float2(0, -9)), "TEKRAR")) NewGame();
            }

            particles.Update(frame.DeltaTime);
            particles.Draw(ui.Stream);
            ui.End();
            frame.Sprites.Prepare(sprites, positions, library.Table, frame.View, previous, frame.Alpha, ui.Stream);
        }

        /// <inheritdoc />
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
            board?.Dispose();
            board = null;
        }

        private void Build(World world)
        {
            foreach (var request in new[] { atlasRequest, fontRequest, effectRequest })
                if (!request.Succeeded) throw new InvalidOperationException($"The game could not be loaded: {request.Error}");
            library = new SpriteLibrary();
            library.AddAtlas(SpriteAtlas.Load(atlasRequest.GetBytes()));
            font = BitmapFont.Load(fontRequest.GetBytes(), library, "jewels");
            ui = new Ui(font, library, "jewel-pixel", 256);
            particles = new ParticlePool(512);
            particles.Add(EffectAsset.Load(effectRequest.GetBytes()), library);
            pop = particles.Find("pop");
            special = particles.Find("special");
            for (var kind = 0; kind < Kinds.Length; kind++) faces[kind + 1] = library.Find("jewel-" + Kinds[kind]);
            var cell = library.Find("jewel-cell");
            for (var i = 0; i < Cells; i++)
            {
                if (elsewhere != null)
                {
                    gems[i] = Place(world, Home(CellOf(i)));
                    continue;
                }

                Make(world, Home(CellOf(i)), new Sprite2D { Sprite = cell, Color = uint.MaxValue, Scale = 1 });
                gems[i] = Make(world, Home(CellOf(i)), new Sprite2D { Sprite = faces[1], Color = uint.MaxValue, Scale = RestingScale, Layer = 10 });
            }

            if (elsewhere == null)
                frameMark = Make(world, 0, new Sprite2D { Sprite = library.Find("jewel-frame"), Color = 0, Scale = 1, Layer = 20 });
            NewGame();
        }

        private Entity Place(World world, float2 at)
        {
            var e = world.CreateEntity();
            positions.Add(e, new Position2D { Value = at });
            previous.Add(e, new PreviousPosition2D { Value = at });
            return e;
        }

        private Entity Make(World world, float2 at, in Sprite2D sprite)
        {
            var e = Place(world, at);
            sprites.Add(e, sprite);
            return e;
        }

        private void NewGame()
        {
            board?.Dispose();
            board = new MatchBoard(new int2(Columns, Rows), Kinds.Length, seed + games++ * 7919);
            board.Deal();
            Score = 0;
            MovesLeft = Moves;
            // The tiles of a new game drop in from above, column after column.
            for (var i = 0; i < Cells; i++) Send(CellOf(i), new float2(0, Rows + 1 + CellOf(i).x * 0.35f), 0.45f);
            Enter(JewelsPhase.Falling);
            Show();
        }

        private void Read(in InputState input)
        {
            var step = new int2(
                (input.WasPressed(InputButton.Right) ? 1 : 0) - (input.WasPressed(InputButton.Left) ? 1 : 0),
                (input.WasPressed(InputButton.Up) ? 1 : 0) - (input.WasPressed(InputButton.Down) ? 1 : 0));
            if (math.any(step != 0))
            {
                idle = 0;
                var next = math.clamp(Cursor + step, 0, new int2(Columns - 1, Rows - 1));
                if (grabbed && math.any(next != Cursor)) Swap(Cursor, next);
                Cursor = next;
                return;
            }

            if (input.WasPressed(InputButton.Primary))
            {
                idle = 0;
                grabbed = !grabbed;
                Selected = grabbed ? Cursor : -1;
                return;
            }

            if (input.WasPressed(InputButton.Pointer))
            {
                idle = 0;
                pressedAt = OnBoard(input.PointerWorld);
                pressed = CellAt(pressedAt);
            }

            if (pressed.x < 0) return;
            var drag = OnBoard(input.PointerWorld) - pressedAt;
            if (math.cmax(math.abs(drag)) > DragStart)
            {
                var way = math.abs(drag.x) > math.abs(drag.y) ? new int2((int)math.sign(drag.x), 0) : new int2(0, (int)math.sign(drag.y));
                var target = pressed + way;
                if (Inside(target)) Swap(pressed, target);
                pressed = -1;
            }
            else if (input.WasReleased(InputButton.Pointer))
            {
                Tapped(pressed);
                pressed = -1;
            }
        }

        private void Tapped(int2 cell)
        {
            grabbed = false;
            Cursor = cell;
            if (Selected.x >= 0 && math.csum(math.abs(cell - Selected)) == 1) Swap(Selected, cell);
            else Selected = math.all(cell == Selected) ? new int2(-1, -1) : cell;
        }

        // snippet:match-turn
        private void Swap(int2 a, int2 b)
        {
            Selected = -1;
            grabbed = false;
            swapA = a;
            swapB = b;
            var apart = Home(b) - Home(a);
            if (board.TrySwap(a, b))
            {
                MovesLeft--;
                chain = 0;
                // The tiles are already exchanged: each one still stands where the other cell is.
                Send(a, apart, SwapTime);
                Send(b, -apart, SwapTime);
                Enter(JewelsPhase.Swapping);
                Play(pickupSound, 0.7f);
            }
            else
            {
                Send(a, apart * 0.45f, SwapTime);
                Send(b, -apart * 0.45f, SwapTime);
                Enter(JewelsPhase.Returning);
            }
        }

        private void Pop()
        {
            chain = 1;
            board.FindMatches();
            Score += Worth();
            Enter(JewelsPhase.Popping);
        }

        // What the lines just found are worth, with their bursts; later lines of one move are worth more.
        private int Worth()
        {
            var points = 0;
            var big = false;
            var count = board.FindMatches();
            for (var g = 0; g < count; g++)
            {
                var group = board.Group(g);
                var bonus = group.Shape == MatchShape.Five ? 60 : group.Shape == MatchShape.Corner ? 40 : group.Shape == MatchShape.Four ? 20 : 0;
                points += group.Count * 10 + bonus;
                for (var i = 0; i < group.Count; i++) particles.Burst(pop, Shown(Home(board.MatchedCell(group.First + i))));
                if (bonus == 0) continue;
                particles.Burst(special, Shown(Home(group.Pivot)));
                big = true;
            }

            if (big || chain > 1) shake.Add(big ? 0.55f : 0.3f);
            Play(burstSound, big ? 0.9f : 0.55f);
            return points * chain;
        }

        private void Collapse()
        {
            board.Clear();
            var falls = board.Collapse();
            for (var i = 0; i < falls; i++)
            {
                var fall = board.Fall(i);
                var height = (float)(fall.From.y - fall.To.y);
                Send(fall.To, new float2(0, height), FallTime * math.sqrt(math.max(height, 1)) + 0.05f);
            }

            Enter(JewelsPhase.Falling);
        }

        private void EndTurn()
        {
            if (MovesLeft <= 0)
            {
                if (Score > Best)
                {
                    Best = Score;
                    store.Write(BestKey, Best);
                }

                Enter(JewelsPhase.Over);
                return;
            }

            if (!board.TryFindMove(out _, out _))
            {
                if (!board.Shuffle()) board.Deal();
                shuffledFor = 1.5f;
                for (var i = 0; i < Cells; i++) Send(CellOf(i), new float2(0, 0.5f), 0.3f);
            }

            Rest();
        }

        // endsnippet

        private void Rest()
        {
            idle = 0;
            Enter(JewelsPhase.Waiting);
        }

        private void Enter(JewelsPhase next)
        {
            phase = next;
            phaseTime = 0;
        }

        private void Send(int2 cell, float2 offset, float seconds)
        {
            var i = cell.y * Columns + cell.x;
            from[i] = offset;
            time[i] = 0;
            duration[i] = seconds;
            // Nothing is drawn gliding from where the tile was before.
            positions.Get(gems[i]).Value = Home(cell) + offset;
            previous.Get(gems[i]).Value = Home(cell) + offset;
        }

        // Moves every travelling tile on; true when all have arrived.
        private bool Travel(float deltaTime)
        {
            var arrived = true;
            for (var i = 0; i < Cells; i++)
            {
                if (duration[i] <= 0) continue;
                time[i] += deltaTime;
                var t = math.min(time[i] / duration[i], 1);
                var offset = phase == JewelsPhase.Returning ? from[i] * math.sin(t * math.PI)
                    : from[i] * (1 - Easing.Apply(phase == JewelsPhase.Falling ? Ease.QuadIn : Ease.QuadOut, t));
                positions.Get(gems[i]).Value = Home(CellOf(i)) + offset;
                if (t >= 1) duration[i] = 0;
                else arrived = false;
            }

            return arrived;
        }

        // The look of every cell follows the board.
        private void Show()
        {
            if (Hinting && !board.TryFindMove(out hintA, out hintB)) idle = 0;
            var shrink = phase == JewelsPhase.Popping ? math.saturate(1 - phaseTime / PopTime) : 1;
            for (var i = 0; i < Cells; i++)
            {
                var cell = CellOf(i);
                var scale = RestingScale;
                if (phase == JewelsPhase.Popping && board.IsMatched(cell)) scale *= shrink;
                else if (Hinting && (math.all(cell == hintA) || math.all(cell == hintB))) scale *= 1 + 0.12f * math.sin(idle * 9);
                else if (math.all(cell == Selected)) scale *= 1.1f;
                sizes[i] = scale;
                if (elsewhere != null) continue;
                ref var sprite = ref sprites.Get(gems[i]);
                var kind = board[cell];
                sprite.Sprite = faces[kind == MatchBoard.Empty ? 1 : kind];
                sprite.Color = kind == MatchBoard.Empty ? 0 : uint.MaxValue;
                sprite.Scale = scale;
            }

            if (elsewhere != null) return;
            positions.Get(frameMark).Value = Home(Marked);
            previous.Get(frameMark).Value = Home(Marked);
            sprites.Get(frameMark).Color = phase == JewelsPhase.Over ? 0 : Selected.x >= 0 ? uint.MaxValue : 0x60FFFFFFu;
        }

        private float2 OnBoard(float2 shown) => elsewhere?.BoardAt(shown) ?? shown;

        private float2 Shown(float2 onBoard) => elsewhere?.ShownAt(onBoard) ?? onBoard;

        private void Play(SoundId sound, float volume) => audio?.Play(sound, volume);

        private static float2 Home(int2 cell) => Origin + cell;

        private static int2 CellOf(int index) => new int2(index % Columns, index / Columns);

        private static bool Inside(int2 cell) => math.all(cell >= 0 & cell < new int2(Columns, Rows));

        // The cell under a point, or (-1, -1).
        private static int2 CellAt(float2 world)
        {
            var cell = (int2)math.floor(world - Origin + 0.5f);
            return Inside(cell) ? cell : new int2(-1, -1);
        }
    }
}
