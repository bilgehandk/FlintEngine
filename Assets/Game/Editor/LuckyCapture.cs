using System;
using System.IO;
using Flint.Core;
using Flint.Host;
using Game.Lucky;
using Unity.Mathematics;
using UnityEngine;
using UnityEngine.Rendering;

namespace Game.Editor
{
    /// <summary>Takes the pictures of the Lucky Hands sample for the documentation. Needs a graphics device; run it with <c>tools/lucky.sh shots</c>.</summary>
    public static class LuckyCapture
    {
        private static readonly Color Felt = new Color32(22, 60, 44, 255);

        /// <summary>Batch mode entry: writes into the folder named by FLINT_CAPTURE, or Artifacts/capture.</summary>
        public static void Run()
        {
            var folder = Environment.GetEnvironmentVariable("FLINT_CAPTURE");
            Capture(string.IsNullOrEmpty(folder) ? "Artifacts/capture" : folder);
        }

        /// <summary>Writes lucky-menu, lucky-play, lucky-score, lucky-shop as PNG files.</summary>
        public static void Capture(string folder)
        {
            if (SystemInfo.graphicsDeviceType == GraphicsDeviceType.Null)
                throw new InvalidOperationException("Taking pictures needs a graphics device: leave out -nographics.");
            Directory.CreateDirectory(folder);
            using var session = new CaptureSession(540, 960, LuckySetup.MaterialPath, Felt,
                assets => new LuckyApp(assets, new MemorySaveStore()));
            var app = (LuckyApp)session.App;
            session.Run(30);
            session.Save(folder, "lucky-menu");
            session.Click(app.ScreenPoint(app.StartRect));
            session.Run(4);
            app.Run.Arrange(money: 12, jokers: new[] { JokerKind.PairLover, JokerKind.ChipStack, JokerKind.HeartBeat });
            foreach (var index in new[] { 1, 3, 4 }) session.Click(app.ScreenPoint(app.HandSlot(index)));
            session.Run(20);
            session.Save(folder, "lucky-play");
            session.Click(app.ScreenPoint(app.PlayRect));
            session.Run(75);
            session.Save(folder, "lucky-score");
            app.Run.Arrange(score: app.Run.Target - 1);
            session.Run(150);
            session.Click(app.ScreenPoint(app.HandSlot(0)));
            session.Run(2);
            session.Click(app.ScreenPoint(app.PlayRect));
            session.Run(150);
            session.Save(folder, "lucky-shop");
        }
    }
}
