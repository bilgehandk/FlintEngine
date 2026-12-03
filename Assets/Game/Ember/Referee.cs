using Flint.Core;
using Game.Arcade;
using Unity.Mathematics;

namespace Game.Ember
{
    /// <summary>The screen the game is on.</summary>
    public enum EmberPhase
    {
        Menu,
        Playing,
        Paused,
        Over,
    }

    /// <summary>Keeps score, runs the menus and says what happens when the hero touches something.</summary>
    public sealed class Referee : FlintBehaviour
    {
        private const uint Shade = 0xD0140E10;

        /// <summary>Score, lives and timers of this game.</summary>
        public ArcadeRules Rules = ArcadeRules.New();
        /// <summary>The screen the game is on.</summary>
        public EmberPhase Phase;
        private int best;

        /// <summary>Whether the world is running.</summary>
        public bool Playing => Phase == EmberPhase.Playing;

        private EmberGame Ember => Game<EmberGame>();

        protected override void Start()
        {
            best = Ember.Save.Read(EmberGame.BestKey);
            // The menu stands over a world that does not move.
            if (Phase == EmberPhase.Menu) Scene.TimeScale = 0;
        }

        protected override void Update()
        {
            if (Playing) Rules.Tick(Time.deltaTime);
        }

        /// <summary>Scores a coin, moves it and sometimes adds a slime.</summary>
        // snippet:ember-behaviour-events
        public void Collect(Entity coin)
        {
            var slimeDue = Rules.CollectCoin();
            PlaySound("pickup", 0.6f);
            Burst("pickup", Scene.PositionOf(coin));
            Scene.Teleport(coin, FreePlace(3.5f));
            if (!slimeDue) return;
            var heading = new float2(Random.Range(0, 2) * 2 - 1, Random.Range(0, 2) * 2 - 1);
            Ember.SpawnSlime(FreePlace(5), math.normalize(heading * new float2(Random.Range(0.5f, 1), Random.Range(0.5f, 1))) * 3);
        }

        /// <summary>Takes a life unless the hero is protected, and ends the game on the last one.</summary>
        public void Hit(float2 at)
        {
            if (!Playing || !Rules.Hit()) return;
            PlaySound("burst", 0.8f);
            Burst("hit", at);
            Scene.ShakeCamera(0.8f);
            if (!Rules.Over) return;
            Phase = EmberPhase.Over;
            if (Rules.Score <= best) return;
            best = Rules.Score;
            Ember.Save.Write(EmberGame.BestKey, best);
        }
        // endsnippet

        protected override void OnRender(float alpha)
        {
            Scene.Camera = new Camera2D(0, math.max(7.2f, 10.4f / Scene.Aspect));
            Scene.GuiTakesKeys = !Playing;
            Scene.PlayMusic("theme", Phase == EmberPhase.Paused ? 0.15f : 0.35f);
        }

        // snippet:ember-behaviour-gui
        protected override void OnGUI(Ui ui)
        {
            var start = Input.GetButtonDown(InputButton.Start);
            var back = Input.GetButtonDown(InputButton.Back);
            switch (Phase)
            {
                case EmberPhase.Menu:
                    Board(ui, "EMBER RUN");
                    Score(ui, "BEST", best);
                    if (ui.Button(1, Line(ui, 0), "PLAY") || start) Ember.Load(true);
                    var sound = Scene.SoundOn;
                    if (!ui.Toggle(2, Line(ui, -13), "SOUND", ref sound)) break;
                    Scene.SoundOn = sound;
                    Ember.Save.Write(EmberGame.SoundKey, sound ? 1 : 0);
                    break;
                case EmberPhase.Playing:
                    Counter(ui, UiAnchor.TopLeft, new float2(2, -2), "SCORE", Rules.Score);
                    // A wide screen has one line above the arena; a narrow one gets two.
                    var wide = Scene.Aspect >= 1.2f;
                    Counter(ui, wide ? UiAnchor.Top : UiAnchor.TopLeft, new float2(wide ? 0 : 2, wide ? -2 : -8), "LIVES", Rules.Lives);
                    if (ui.Button(10, ui.Place(UiAnchor.TopRight, new float2(10, 6), new float2(-2, -1)), "II") || start || back)
                        Pause(true);
                    break;
                case EmberPhase.Paused:
                    Board(ui, "PAUSED");
                    if (ui.Button(20, Line(ui, 0), "RESUME") || start || back) Pause(false);
                    if (ui.Button(21, Line(ui, -13), "MENU")) Ember.Load(false);
                    break;
                case EmberPhase.Over:
                    Board(ui, "GAME OVER");
                    Score(ui, "SCORE", Rules.Score);
                    if (ui.Button(30, Line(ui, 0), "AGAIN") || start) Ember.Load(true);
                    if (ui.Button(31, Line(ui, -13), "MENU")) Ember.Load(false);
                    break;
            }
        }
        // endsnippet

        private void Pause(bool paused)
        {
            Phase = paused ? EmberPhase.Paused : EmberPhase.Playing;
            Scene.TimeScale = paused ? 0 : 1;
        }

        // The middle of a floor tile away from the hero.
        private float2 FreePlace(float distance)
        {
            var map = Scene.Level.Collision;
            var hero = Scene.PositionOf(Ember.Hero);
            for (var attempt = 0; attempt < 64; attempt++)
            {
                var cell = new int2(Random.Range(0, map.Size.x), Random.Range(0, map.Size.y));
                var place = (float2)cell + 0.5f - (float2)map.Size * 0.5f;
                if (!map.IsSolid(cell) && math.distance(place, hero) > distance) return place;
            }

            return math.select(1, -1, hero > 0) * ((float2)map.Size * 0.5f - 1.5f);
        }

        // Interface sizes are in hundredths of the screen height; a narrow screen gets narrower boxes.
        private float Width => Scene.Aspect * 100;

        private void Board(Ui ui, string title)
        {
            ui.Panel(ui.Place(UiAnchor.Center, new float2(math.min(80, Width - 4), 62), new float2(0, 4)), Shade);
            ui.Label(ui.Place(UiAnchor.Center, new float2(math.min(76, Width - 6), 20), new float2(0, 23)), title,
                math.min(8, (Width - 6) / 5.6f));
        }

        private Rect2D Line(Ui ui, float height) => ui.Place(UiAnchor.Center, new float2(math.min(44, Width - 8), 10), new float2(0, height));

        private static void Score(Ui ui, string name, int value)
        {
            ui.Label(ui.Place(UiAnchor.Center, new float2(30, 6), new float2(-6, 12)), name, 5, TextAlign.Right);
            ui.Number(ui.Place(UiAnchor.Center, new float2(12, 6), new float2(18, 12)), value, 5, TextAlign.Left);
        }

        private static void Counter(Ui ui, UiAnchor corner, float2 offset, string name, int value)
        {
            var line = ui.Place(corner, new float2(28, 5), offset);
            ui.Label(line, name, 4.5f, TextAlign.Left);
            ui.Number(new Rect2D(new float2(math.lerp(line.Min.x, line.Max.x, 0.65f), line.Min.y), line.Max), value, 4.5f, TextAlign.Left);
        }
    }
}
