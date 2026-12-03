using Flint.Core;
using Flint.Host;
using Game.Dash;
using Unity.Mathematics;
using UnityEngine;

namespace Game.Editor
{
    /// <summary>Takes the pictures of Lane Dash for the documentation: the menu in both languages, a run and a crash.</summary>
    public static class DashCapture
    {
        private static readonly Color Background = new Color32(24, 40, 34, 255);

        /// <summary>Writes dash-menu-en, dash-menu-tr, dash-play and dash-over as PNG files.</summary>
        public static void Capture(string folder)
        {
            using var session = new CaptureSession(540, 960, DashSetup.MaterialPath, Background,
                assets => new DashGame(assets, new MemorySaveStore()));
            var game = (DashGame)session.App;
            session.Run(90);
            session.Save(folder, "dash-menu-en");
            session.Click(new float2(0.5f, 0.39f));
            session.Run(10);
            session.Save(folder, "dash-menu-tr");
            session.Click(new float2(0.5f, 0.39f));
            session.Click(new float2(0.5f, 0.5f));
            // A runner that stands still crosses a few rows before a wall stops it; the picture is taken on the way.
            session.Run(100);
            session.Save(folder, "dash-play");
            for (var i = 0; i < 3600 && game.Director.Phase == DashPhase.Playing; i++) session.Run(1);
            session.Run(60);
            session.Save(folder, "dash-over");
        }
    }
}
