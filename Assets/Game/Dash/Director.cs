using Flint.Core;
using Unity.Mathematics;

namespace Game.Dash
{
    /// <summary>The screen the game is on.</summary>
    public enum DashPhase
    {
        /// <summary>Waiting to start.</summary>
        Menu,
        /// <summary>Running.</summary>
        Playing,
        /// <summary>Crashed.</summary>
        Over,
    }

    /// <summary>Sends rows down the road, keeps score and draws the menus.</summary>
    public sealed class Director : FlintBehaviour
    {
        /// <summary>Where new rows appear, above the screen.</summary>
        public const float Horizon = 13;
        // A finger still tapping when the crash comes must not press a button.
        private const float Settle = 0.6f;
        private const uint Shade = 0xF8140E10;

        private DashRules rules;
        private float crashed;

        /// <summary>The screen the game is on.</summary>
        public DashPhase Phase { get; private set; }
        /// <summary>Distance, speed and score of this run.</summary>
        public DashRules Rules => rules;
        /// <summary>Whether this run beat the best score.</summary>
        public bool Record { get; private set; }
        /// <summary>World units the road moves in a second right now.</summary>
        public float RoadSpeed => Phase == DashPhase.Playing ? rules.Speed : Phase == DashPhase.Menu ? 3 : 0;
        /// <summary>The best score so far.</summary>
        public int Best => Dash.Data.GetInt("best");

        private DashGame Dash => Game<DashGame>();

        internal void Begin(bool play)
        {
            Phase = play ? DashPhase.Playing : DashPhase.Menu;
            rules = DashRules.New((ulong)Random.Range(1, int.MaxValue));
            Record = false;
            crashed = 0;
        }

        // snippet:dash-director
        protected override void Update()
        {
            if (Phase == DashPhase.Over) crashed += Time.deltaTime;
            if (Phase != DashPhase.Playing || !rules.Advance(Time.deltaTime, out var row)) return;
            for (var lane = 0; lane < DashRules.Lanes; lane++)
                if ((row.Blocked & 1 << lane) != 0)
                    Scene.Instantiate(Dash.Wall, new float2(DashRules.LaneX(lane), Horizon));
            if (row.Coin >= 0) Scene.Instantiate(Dash.Coin, new float2(DashRules.LaneX(row.Coin), Horizon));
        }

        /// <summary>Scores a coin and takes it off the road.</summary>
        public void Collect(Entity coin)
        {
            if (Phase != DashPhase.Playing) return;
            rules.CollectCoin();
            PlaySound("pickup", 0.5f);
            Burst("dash-pickup", Scene.PositionOf(coin));
            Scene.Vibrate(Haptic.Light);
            Destroy(coin);
        }
        // endsnippet

        /// <summary>Ends the run.</summary>
        public void Crash(float2 at)
        {
            if (Phase != DashPhase.Playing) return;
            Phase = DashPhase.Over;
            PlaySound("burst", 0.8f);
            Burst("dash-hit", at);
            Scene.ShakeCamera(0.9f);
            Scene.Vibrate(Haptic.Heavy);
            Record = rules.Score > Best;
            if (!Record) return;
            Dash.Data.SetInt("best", rules.Score);
            Dash.Store();
        }

        protected override void OnRender(float alpha)
        {
            // The whole road fits on a narrow screen, and a wide one shows the same height.
            Scene.Camera = new Camera2D(0, math.max(10, 4.2f / Scene.Aspect));
            Scene.GuiTakesKeys = Phase != DashPhase.Playing;
        }

        protected override void OnGUI(Ui ui)
        {
            var texts = Dash.Texts;
            var start = Input.GetButtonDown(InputButton.Start);
            switch (Phase)
            {
                case DashPhase.Menu:
                    Board(ui, texts["title"]);
                    Line(ui, 14, texts["best"], Best);
                    if (ui.Button(1, Row(ui, 0), texts["play"]) || start) Dash.Load(true);
                    if (ui.Button(2, Row(ui, -11), texts["other"])) SwitchLanguage();
                    var sound = Scene.SoundOn;
                    if (ui.Toggle(3, Row(ui, -22), texts["sound"], ref sound)) SetSound(sound);
                    break;
                case DashPhase.Playing:
                    Corner(ui, UiAnchor.TopLeft, texts["score"], rules.Score);
                    Corner(ui, UiAnchor.TopRight, texts["level"], rules.Level);
                    if (rules.Time < 3)
                        ui.Label(ui.Place(UiAnchor.Bottom, new float2(Width - 4, 5), new float2(0, 4)), texts["hint"], 3);
                    if (Input.GetButtonDown(InputButton.Back)) Dash.Load(false);
                    break;
                case DashPhase.Over:
                    Board(ui, texts["over"]);
                    Line(ui, 14, texts["score"], rules.Score);
                    Line(ui, 7, texts[Record ? "record" : "best"], Best);
                    var ready = crashed >= Settle;
                    if (ui.Button(30, Row(ui, -9), texts["again"], ready) || ready && start) Dash.Load(true);
                    if (ui.Button(31, Row(ui, -20), texts["menu"], ready)) Dash.Load(false);
                    break;
            }
        }

        private void SwitchLanguage()
        {
            Dash.Texts.Language = Dash.Texts.Language == "en" ? "tr" : "en";
            Dash.Data.SetString("language", Dash.Texts.Language);
            Dash.Store();
        }

        private void SetSound(bool on)
        {
            Scene.SoundOn = on;
            Dash.Data.SetBool("sound", on);
            Dash.Store();
        }

        // Interface sizes are in hundredths of the screen height.
        private float Width => Scene.Aspect * 100;

        private void Board(Ui ui, string title)
        {
            ui.Panel(ui.Place(UiAnchor.Center, new float2(math.min(70, Width - 4), 66), new float2(0, 3)), Shade);
            ui.Label(ui.Place(UiAnchor.Center, new float2(math.min(68, Width - 5), 10), new float2(0, 27)), title,
                math.min(6.5f, (Width - 6) / 8));
        }

        private Rect2D Row(Ui ui, float height) => ui.Place(UiAnchor.Center, new float2(math.min(36, Width - 12), 8.5f), new float2(0, height));

        private static void Line(Ui ui, float height, string name, int value)
        {
            ui.Label(ui.Place(UiAnchor.Center, new float2(30, 5), new float2(-8, height)), name, 3.6f, TextAlign.Right);
            ui.Number(ui.Place(UiAnchor.Center, new float2(14, 5), new float2(16, height)), value, 4.2f, TextAlign.Left);
        }

        private static void Corner(Ui ui, UiAnchor corner, string name, int value)
        {
            var side = corner == UiAnchor.TopLeft ? 2 : -2;
            var align = corner == UiAnchor.TopLeft ? TextAlign.Left : TextAlign.Right;
            ui.Label(ui.Place(corner, new float2(18, 3.5f), new float2(side, -1.5f)), name, 2.8f, align);
            ui.Number(ui.Place(corner, new float2(18, 5), new float2(side, -5)), value, 4.5f, align);
        }
    }
}
