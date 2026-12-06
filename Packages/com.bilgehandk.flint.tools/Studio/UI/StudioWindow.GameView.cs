using System;
using System.IO;
using Flint.Tools;
using UnityEngine;
using UnityEngine.UIElements;

namespace Flint.Studio
{
    // The Scene and Game views of the viewport, for 2D and 3D scenes alike: Scene edits, Game plays the scene in the
    // same place, as the game would draw it. In the Unity editor the Game view is Unity's own play mode.
    partial class StudioWindow
    {
        private VisualElement gameView, toolRail, stage;
        private Image gameScreen;
        private Label gameNote;
        private Button sceneTab, gameTab;
        private IGameView game;
        private bool inGame;

        /// <summary>True while the Game view is the one shown.</summary>
        internal bool GameShown => inGame;

        /// <summary>The scene being played in the Game view, or null.</summary>
        internal IGameView Game => game;

        private VisualElement ViewModes()
        {
            var modes = new VisualElement { name = "view-modes" };
            modes.AddToClassList("view-modes");
            sceneTab = new Button(() => ShowView(false)) { name = "view-scene", text = "Scene", tooltip = "Edit the scene" };
            gameTab = new Button(() => ShowView(true)) { name = "view-game", text = "Game", tooltip = "Play the scene as the game shows it  ⌥⌘P" };
            sceneTab.AddToClassList("view-mode");
            gameTab.AddToClassList("view-mode");
            modes.Add(sceneTab);
            modes.Add(gameTab);
            sceneTab.AddToClassList("active");
            return modes;
        }

        // The Game view sits in the stage next to the scene and takes its place.
        private void BuildGameView(VisualElement parent)
        {
            gameView = new VisualElement { name = "game-view" };
            gameView.AddToClassList("game-view");
            var bar = new VisualElement();
            bar.AddToClassList("game-bar");
            bar.Add(new Button(RestartGame) { name = "game-restart", text = "↻  Restart" });
            bar.Add(new Button(() => ShowView(false)) { name = "game-stop", text = "■  Stop" });
            gameNote = new Label("Arrow keys and the buttons of the game work here.") { name = "game-note" };
            gameNote.AddToClassList("game-note");
            bar.Add(gameNote);
            gameScreen = new Image { name = "game-screen", scaleMode = ScaleMode.ScaleToFit };
            gameScreen.AddToClassList("game-screen");
            gameScreen.RegisterCallback<GeometryChangedEvent>(_ => FitGame());
            gameView.Add(bar);
            gameView.Add(gameScreen);
            gameView.style.display = DisplayStyle.None;
            parent.Add(gameView);
        }

        /// <summary>Shows the Scene view or the Game view; the Game view plays the open scene.</summary>
        internal void ShowView(bool toGame)
        {
            if (toGame == inGame) return;
            if (toGame)
            {
                if (!Open()) return;
#if UNITY_EDITOR
                // Unity's own Game view is play mode.
                PlayScene();
                return;
#else
                inGame = true;
                StartGame();
                if (game == null) inGame = false;
                else Apply(true);
#endif
            }
            else
            {
                StopGame();
                inGame = false;
                Apply(false);
            }
        }

        private void Apply(bool toGame)
        {
            sceneTab.EnableInClassList("active", !toGame);
            gameTab.EnableInClassList("active", toGame);
            toolRail.style.display = scene.style.display = toGame ? DisplayStyle.None : DisplayStyle.Flex;
            gameView.style.display = toGame ? DisplayStyle.Flex : DisplayStyle.None;
            // The frame, snap and grid controls belong to editing.
            var bar = sceneTab.parent.parent;
            foreach (var child in bar.Children())
                if (child != sceneTab.parent) child.style.display = toGame ? DisplayStyle.None : DisplayStyle.Flex;
        }

        private void StartGame()
        {
            StopGame();
            Attempt(() =>
            {
                if (session.IsDirty) session.Save();
                ContentCompiler.CompileGame();
                var (width, height) = GameSize();
                game = StudioShell.PlayInView(Path.GetFileNameWithoutExtension(scenePath) + ".bytes", width, height);
                gameScreen.image = game?.Texture;
            });
            if (game == null) Report("The Game view needs the application; the scene is not played.", true);
        }

        private void StopGame()
        {
            if (game == null) return;
            game.Dispose();
            game = null;
            gameScreen.image = null;
        }

        private void RestartGame()
        {
            if (inGame) StartGame();
        }

        private (int, int) GameSize()
        {
            var scale = Mathf.Max(StudioShell.PixelsPerPoint, 1);
            var area = gameScreen.contentRect;
            return (Mathf.Max(64, Mathf.RoundToInt(area.width * scale)), Mathf.Max(64, Mathf.RoundToInt(area.height * scale)));
        }

        // The picture follows the room it has.
        private void FitGame()
        {
            if (game == null) return;
            var (width, height) = GameSize();
            game.Resize(width, height);
            gameScreen.image = game.Texture;
        }
    }
}
