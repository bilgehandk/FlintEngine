using Flint.Core;
using Game.Pisti;
using Unity.Mathematics;

namespace Game.Duel
{
    /// <summary>The screen the game is on.</summary>
    public enum DuelPhase
    {
        /// <summary>Waiting to start.</summary>
        Menu,
        /// <summary>The player moves.</summary>
        YourTurn,
        /// <summary>The computer moves.</summary>
        TheirTurn,
        /// <summary>The duel is over.</summary>
        Over,
    }

    /// <summary>
    /// Runs a duel: takes the player's drags and taps, plays the computer's turns, moves the cards to where the state
    /// says they are and draws the numbers and menus.
    /// </summary>
    public sealed class DuelDirector : FlintBehaviour
    {
        /// <summary>Seconds the computer waits before each of its moves.</summary>
        public const float Think = 0.7f;
        private const float Glide = 14;
        private const uint Shade = 0xFA102016;
        private const uint Badge = 0xE0101010;
        private const uint Open = 0x38FFFFFF;
        private const uint Aimed = 0x7060E0FF;
        private const uint Waiting = 0xFFA8A8A8;
        private const int Cards = PistiCards.Count;

        private enum Request { None, Undo, EndTurn }

        private readonly PointerDrag drag = new PointerDrag();
        private readonly UndoHistory<DuelState> history = new UndoHistory<DuelState>(8);
        private readonly Entity[] cards = new Entity[Cards];
        private readonly Entity[] marks = new Entity[DuelRules.Columns];
        private readonly SpriteId[] faces = new SpriteId[Cards];
        private SpriteId back;
        private DuelState state;
        private Request request;
        private float thinking;

        /// <summary>The screen the game is on.</summary>
        public DuelPhase Phase { get; private set; }
        /// <summary>The duel as it stands.</summary>
        public DuelState State => state;
        /// <summary>The chosen card of the hand, or -1.</summary>
        public int Selected { get; private set; }
        /// <summary>How many moves can be taken back.</summary>
        public int Undoable => history.Count;
        /// <summary>Duels won, as saved.</summary>
        public int Wins => Duel.Data.GetInt("wins");

        private DuelGame Duel => Game<DuelGame>();

        internal void Begin(bool play)
        {
            Phase = play ? DuelPhase.YourTurn : DuelPhase.Menu;
            state = DuelRules.New((ulong)Random.Range(1, int.MaxValue) + (ulong)Duel.Games);
            Selected = -1;
            request = Request.None;
            history.Clear();
            drag.Cancel();
            back = Scene.NewSprite("card-back").Sprite;
            var sprite = Scene.NewSprite("card-back", 1);
            for (var card = 0; card < Cards; card++) faces[card] = Scene.NewSprite(PistiCards.Sprite(card)).Sprite;
            for (var card = 0; card < Cards; card++)
            {
                cards[card] = Scene.Create(Parked(card));
                Scene.World.Store<Sprite2D>().Add(cards[card], sprite);
            }

            // Lit places under the cards, shown where the chosen card may go.
            var mark = Scene.NewSprite("pisti-pixel");
            mark.Scale = DuelLayout.Card * 1.15f / Scene.Sprites.Table.Info(mark.Sprite).Size;
            for (var column = 0; column < DuelRules.Columns; column++)
            {
                marks[column] = Scene.Create(new float2(14, 0));
                Scene.World.Store<Sprite2D>().Add(marks[column], mark);
            }
        }

        protected override void Update()
        {
            var asked = request;
            request = Request.None;
            if (Phase == DuelPhase.YourTurn) Turn(asked);
            else if (Phase == DuelPhase.TheirTurn) Answer();
            Arrange(Time.deltaTime);
            Mark();
        }

        private void Turn(Request asked)
        {
            var hand = state.Bottom.Hand;
            if (asked == Request.Undo || Input.GetButtonDown(InputButton.Back))
            {
                if (history.TryUndo(ref state))
                {
                    Selected = -1;
                    drag.Cancel();
                    PlaySound("pickup", 0.3f);
                }

                return;
            }

            if (asked == Request.EndTurn || Input.GetButtonDown(InputButton.Start))
            {
                Selected = -1;
                drag.Cancel();
                history.Clear();
                Finish();
                return;
            }

            if (Input.GetButtonDown(InputButton.Left)) Step(-1);
            if (Input.GetButtonDown(InputButton.Right)) Step(1);
            if (Input.GetButtonDown(InputButton.Primary))
                for (var column = 0; column < DuelRules.Columns && !TryPlay(Selected, column); column++)
                {
                }

            // snippet:duel-drag
            var held = drag.Item;
            drag.Begin(Input.State);
            for (var i = 0; i < hand.Length; i++) drag.Source(i, DuelLayout.Around(DuelLayout.Hand(i, hand.Length)));
            for (var column = 0; column < DuelRules.Columns; column++)
                drag.Target(column, DuelLayout.Board.CellRect(new int2(column, 0)));
            var result = drag.End();
            if (result.Outcome == DragOutcome.Dropped) TryPlay(result.Item, result.Target);
            else if (result.Outcome == DragOutcome.Tapped) Selected = Selected == result.Item ? -1 : result.Item;
            else if (held < 0 && drag.Item < 0 && Input.GetButtonDown(InputButton.Pointer)
                     && DuelLayout.Board.TryCell(Input.mousePosition, out var cell) && cell.y == 0)
                TryPlay(Selected, cell.x);
            // endsnippet
        }

        private void Step(int by)
        {
            var count = state.Bottom.Hand.Length;
            if (count > 0) Selected = Selected < 0 ? 0 : (Selected + by + count) % count;
        }

        // snippet:duel-undo
        private bool TryPlay(int hand, int column)
        {
            if (!DuelRules.CanPlay(state, hand, column)) return false;
            history.Push(state);
            DuelRules.Play(ref state, hand, column);
            Selected = -1;
            Landed(column, 0);
            return true;
        }
        // endsnippet

        private void Answer()
        {
            thinking -= Time.deltaTime;
            if (thinking > 0) return;
            thinking = Think;
            if (DuelOpponent.TryChoose(state, out var hand, out var column))
            {
                DuelRules.Play(ref state, hand, column);
                Landed(column, 1);
            }
            else Finish();
        }

        private void Landed(int column, int row)
        {
            PlaySound("pickup", 0.5f);
            Burst("capture", DuelLayout.Board.Center(new int2(column, row)));
            Scene.Vibrate(Haptic.Light);
        }

        // Ends the turn of whoever moves, shows what was struck and gives the other side its turn.
        private void Finish()
        {
            var before = state;
            DuelRules.EndTurn(ref state);
            var struck = false;
            for (var column = 0; column < DuelRules.Columns; column++)
            for (var row = 0; row < 2; row++)
            {
                var was = (row == 0 ? before.Bottom : before.Top).Units[column];
                var now = (row == 0 ? state.Bottom : state.Top).Units[column];
                if (was.Strength == now.Strength) continue;
                Burst("capture", DuelLayout.Board.Center(new int2(column, row)));
                struck = true;
            }

            var hurt = state.Bottom.Life < before.Bottom.Life;
            if (struck || hurt || state.Top.Life < before.Top.Life)
            {
                PlaySound("burst", 0.6f);
                Scene.ShakeCamera(hurt ? 0.7f : 0.35f);
            }

            if (hurt) Scene.Vibrate(Haptic.Heavy);
            var winner = DuelRules.Winner(state);
            if (winner != DuelRules.Running)
            {
                Phase = DuelPhase.Over;
                if (winner != 0) return;
                Burst("pisti", float2.zero);
                Duel.Data.SetInt("wins", Wins + 1);
                Duel.Store();
                return;
            }

            Phase = state.Active == 0 ? DuelPhase.YourTurn : DuelPhase.TheirTurn;
            thinking = Think;
        }

        private static float2 Parked(int card) => new float2(card / 13 == 1 || card / 13 == 2 ? 14 : -14, 0);

        // Every card glides to where the state has it.
        private void Arrange(float deltaTime)
        {
            var positions = Scene.World.Store<Position2D>();
            var sprites = Scene.World.Store<Sprite2D>();
            for (var card = 0; card < Cards; card++)
            {
                var goal = Parked(card);
                var face = back;
                var color = uint.MaxValue;
                var scale = 1f;
                short layer = 1;
                var follow = false;
                if (Phase != DuelPhase.Menu)
                {
                    for (var i = 0; i < state.Bottom.Hand.Length; i++)
                    {
                        if (state.Bottom.Hand[i] != card) continue;
                        goal = DuelLayout.Hand(i, state.Bottom.Hand.Length);
                        face = faces[card];
                        layer = (short)(10 + i);
                        if (Phase == DuelPhase.YourTurn && DuelRules.Cost(card) > state.Bottom.Energy) color = Waiting;
                        if (i == Selected) goal.y += 0.45f;
                        if (i != drag.Item || !drag.IsDragging) continue;
                        goal = drag.Center;
                        layer = 100;
                        scale = 1.12f;
                        follow = true;
                    }

                    for (var i = 0; i < state.Top.Hand.Length; i++)
                    {
                        if (state.Top.Hand[i] != card) continue;
                        goal = DuelLayout.TheirHand(i, state.Top.Hand.Length);
                        scale = 0.7f;
                        layer = (short)(10 + i);
                    }

                    for (var column = 0; column < DuelRules.Columns; column++)
                    for (var row = 0; row < 2; row++)
                    {
                        var unit = (row == 0 ? state.Bottom : state.Top).Units[column];
                        if (unit.Strength == 0 || unit.Card != card) continue;
                        goal = DuelLayout.Board.Center(new int2(column, row));
                        face = faces[card];
                        if (!unit.Ready) color = Waiting;
                    }
                }

                ref var at = ref positions.Get(cards[card]).Value;
                at = follow ? goal : math.lerp(at, goal, math.min(1, Glide * deltaTime));
                ref var sprite = ref sprites.Get(cards[card]);
                sprite.Sprite = face;
                sprite.Color = color;
                sprite.Scale = scale;
                sprite.Layer = layer;
            }
        }

        private void Mark()
        {
            var chosen = drag.IsDragging ? drag.Item : Selected;
            for (var column = 0; column < DuelRules.Columns; column++)
            {
                var shown = Phase == DuelPhase.YourTurn && DuelRules.CanPlay(state, chosen, column);
                Scene.World.Store<Position2D>().Get(marks[column]).Value =
                    shown ? DuelLayout.Board.Center(new int2(column, 0)) : new float2(14, 0);
                Scene.World.Store<Sprite2D>().Get(marks[column]).Color = drag.Over == column ? Aimed : Open;
            }
        }

        protected override void OnRender(float alpha)
        {
            // The whole table fits on a narrow screen, and a wide one shows the same height.
            Scene.Camera = new Camera2D(0, math.max(9, 4.4f / Scene.Aspect));
            Scene.GuiTakesKeys = Phase == DuelPhase.Menu || Phase == DuelPhase.Over;
        }

        protected override void OnGUI(Ui ui)
        {
            var texts = Duel.Texts;
            if (Phase == DuelPhase.Menu)
            {
                Board(ui, texts["title"]);
                Line(ui, 13, texts["wins"], Wins);
                if (ui.Button(1, Row(ui, 0), texts["play"]) || Input.GetButtonDown(InputButton.Start)) Duel.Load(true);
                if (ui.Button(2, Row(ui, -11), texts["other"])) Duel.SwitchLanguage();
                var sound = Scene.SoundOn;
                if (ui.Toggle(3, Row(ui, -22), texts["sound"], ref sound)) Duel.SetSound(sound);
                return;
            }

            Table(ui, texts);
            if (Phase != DuelPhase.Over) return;
            var winner = DuelRules.Winner(state);
            Board(ui, texts[winner == 0 ? "win" : winner == 1 ? "lose" : "tie"]);
            Line(ui, 13, texts["wins"], Wins);
            if (ui.Button(30, Row(ui, -9), texts["again"])) Duel.Load(true);
            if (ui.Button(31, Row(ui, -20), texts["menu"])) Duel.Load(false);
        }

        private void Table(Ui ui, TextTable texts)
        {
            var scale = 50 / Scene.Camera.HalfHeight;
            var mine = Phase == DuelPhase.YourTurn;
            // The numbers of the cards belong to the table, not to the result panel that covers it.
            for (var column = 0; column < DuelRules.Columns && Phase != DuelPhase.Over; column++)
            for (var row = 0; row < 2; row++)
            {
                var unit = (row == 0 ? state.Bottom : state.Top).Units[column];
                if (unit.Strength == 0) continue;
                // The numbers sit on the outer corners, so that facing cards do not run their numbers together.
                var corner = DuelLayout.Board.Center(new int2(column, row)) + new float2(0.65f, row == 0 ? -0.95f : 0.95f);
                var badge = At(ui, corner, new float2(0.8f, 0.8f), scale);
                ui.Panel(badge, Badge);
                ui.Number(badge, unit.Strength, 0.65f * scale, TextAlign.Center);
            }

            Line(ui, 44, texts["foe"], math.max(0, state.Top.Life));
            Line(ui, -34, texts["you"], math.max(0, state.Bottom.Life));
            if (Phase == DuelPhase.Over) return;
            Corner(ui, UiAnchor.TopLeft, texts["turn"], (state.Turn + 1) / 2);
            Corner(ui, UiAnchor.TopRight, texts["energy"], (state.Active == 0 ? state.Bottom : state.Top).Energy);
            var width = math.min(24, Scene.Aspect * 50 - 3);
            if (ui.Button(10, ui.Place(UiAnchor.Bottom, new float2(width, 7), new float2(-width * 0.55f, 2)), texts["undo"],
                    mine && history.Count > 0)) request = Request.Undo;
            if (ui.Button(11, ui.Place(UiAnchor.Bottom, new float2(width, 7), new float2(width * 0.55f, 2)),
                    texts[mine ? "end" : "wait"], mine)) request = Request.EndTurn;
        }

        // A rectangle of the interface over a place of the table.
        private static Rect2D At(Ui ui, float2 world, float2 size, float scale) =>
            ui.Place(UiAnchor.Center, size * scale, world * scale);

        private float Width => Scene.Aspect * 100;

        private void Board(Ui ui, string title)
        {
            ui.Panel(ui.Place(UiAnchor.Center, new float2(math.min(52, Width - 4), 62), new float2(0, 1)), Shade);
            ui.Label(ui.Place(UiAnchor.Center, new float2(math.min(50, Width - 5), 9), new float2(0, 24)), title,
                math.min(5.5f, (Width - 6) / 9));
        }

        private Rect2D Row(Ui ui, float height) => ui.Place(UiAnchor.Center, new float2(math.min(36, Width - 12), 8.5f), new float2(0, height));

        private static void Line(Ui ui, float height, string name, int value)
        {
            ui.Label(ui.Place(UiAnchor.Center, new float2(26, 4), new float2(-6, height)), name, 3, TextAlign.Right);
            ui.Number(ui.Place(UiAnchor.Center, new float2(10, 4), new float2(13, height)), value, 3.6f, TextAlign.Left);
        }

        private static void Corner(Ui ui, UiAnchor corner, string name, int value)
        {
            var side = corner == UiAnchor.TopLeft ? 2 : -2;
            var align = corner == UiAnchor.TopLeft ? TextAlign.Left : TextAlign.Right;
            ui.Label(ui.Place(corner, new float2(16, 3), new float2(side, -1.5f)), name, 2.4f, align);
            ui.Number(ui.Place(corner, new float2(16, 4.5f), new float2(side, -4.5f)), value, 4, align);
        }
    }
}
