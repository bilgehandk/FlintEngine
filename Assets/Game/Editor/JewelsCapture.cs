using System.IO;
using Flint.Host;
using Game.Jewels;
using UnityEngine;

namespace Game.Editor
{
    /// <summary>Takes the pictures of the Jewels sample for the documentation; part of <c>tools/pisti.sh shots</c>.</summary>
    public static class JewelsCapture
    {
        private static readonly Color Night = new Color32(28, 22, 48, 255);

        /// <summary>Writes jewels-start and jewels-chain as PNG files.</summary>
        public static void Capture(string folder)
        {
            Directory.CreateDirectory(folder);
            using var session = new CaptureSession(540, 960, JewelsSetup.MaterialPath, Night,
                assets => new JewelsApp(assets, new MemorySaveStore(), seed: 5));
            var app = (JewelsApp)session.App;
            session.Run(90);
            session.Save(folder, "jewels-start");
            if (!app.Board.TryFindMove(out var a, out var b)) return;
            session.Click(app.ScreenOf(a));
            session.Click(app.ScreenOf(b));
            for (var i = 0; i < 120 && app.Phase != JewelsPhase.Popping; i++) session.Run(1);
            session.Run(4);
            session.Save(folder, "jewels-pop");
        }
    }
}
