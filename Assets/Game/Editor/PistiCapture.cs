using System;
using System.IO;
using Flint.Core;
using Flint.Host;
using Game.Pisti;
using Unity.Mathematics;
using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering;

namespace Game.Editor
{
    /// <summary>
    /// Takes the pictures of the Pisti sample for the documentation: the menu, the shuffle, a hand being played and the end
    /// of a game, and of a name entry in two languages with the sample's font, all drawn by the engine's render queue, followed by those of Lane Dash and the card duel. Needs a graphics device; run it with <c>tools/pisti.sh shots</c>.
    /// </summary>
    public static class PistiCapture
    {
        private static readonly Color Felt = new Color32(18, 84, 52, 255);

        /// <summary>Batch mode entry: writes into the folder named by FLINT_CAPTURE, or Artifacts/capture.</summary>
        public static void Run()
        {
            var folder = Environment.GetEnvironmentVariable("FLINT_CAPTURE");
            Capture(string.IsNullOrEmpty(folder) ? "Artifacts/capture" : folder);
        }

        /// <summary>Writes pisti-menu, pisti-shuffle, pisti-play and pisti-over as PNG files.</summary>
        public static void Capture(string folder)
        {
            if (SystemInfo.graphicsDeviceType == GraphicsDeviceType.Null)
                throw new InvalidOperationException("Taking pictures needs a graphics device: leave out -nographics.");
            Directory.CreateDirectory(folder);
            Interface(folder, "en", "ui-text-en");
            Interface(folder, "tr", "ui-text-tr");
            using var session = Pisti(540, 960);
            // The cards fly off the screen when the game starts; the picture shows the menu at rest.
            session.Run(60);
            session.Save(folder, "pisti-menu");
            session.Click(new float2(0.5f, 0.5f));
            WaitFor(session, PistiPhase.Shuffling);
            session.Run(25);
            session.Save(folder, "pisti-shuffle");
            WaitFor(session, PistiPhase.YourTurn);
            session.Run(20);
            session.Save(folder, "pisti-play");
            PlayOut(session);
            session.Run(90);
            session.Save(folder, "pisti-over");
            DashCapture.Capture(folder);
            DuelCapture.Capture(folder);
            JewelsCapture.Capture(folder);
        }

        private static CaptureSession Pisti(int width, int height) => new CaptureSession(width, height,
            PistiSetup.MaterialPath, Felt, assets => new PistiApp(assets, new MemorySaveStore()));

        private static PistiPhase Phase(CaptureSession session) => ((PistiApp)session.App).Phase;

        private static void WaitFor(CaptureSession session, PistiPhase phase)
        {
            for (var i = 0; i < 2000 && Phase(session) != phase; i++) session.Run(1);
        }

        private static void PlayOut(CaptureSession session)
        {
            for (var i = 0; i < 20000 && Phase(session) != PistiPhase.Over; i++)
            {
                if (Phase(session) == PistiPhase.YourTurn) session.Press(InputButton.Primary);
                session.Run(1);
            }
        }

        // A name entry in the chosen language, typed into like a player would.
        private static void Interface(string folder, string language, string name)
        {
            using var session = new CaptureSession(540, 600, PistiSetup.MaterialPath, Felt, assets => new NameEntry(assets, language));
            session.Click(new float2(0.5f, 0.56f));
            foreach (var letter in "Ayşe Gül") session.Type(letter);
            session.Save(folder, name);
        }

        private sealed class NameEntry : FlintGame
        {
            private readonly string language;

            public NameEntry(IAssetProvider assets, string language) : base(assets, new MemorySaveStore(),
                new GameFiles { Atlas = "pisti.atlas.bytes", Font = "pisti.font.bytes", FontName = "pisti", PixelSprite = "pisti-pixel" })
            {
                this.language = language;
            }

            protected override void OnLoad() => Scene.Add<Form>(Scene.Create(0)).Texts.Language = language;
        }

        private sealed class Form : FlintBehaviour
        {
            public readonly TextTable Texts = new TextTable(new[] { "en", "tr" }, new[] { "title", "name", "play", "score" },
                new[]
                {
                    new[] { "NEW PLAYER", "YENİ OYUNCU" }, new[] { "Your name", "Adın" }, new[] { "Play", "Oyna" },
                    new[] { "Best score", "En yüksek puan" },
                });

            private readonly TextBuffer name = new TextBuffer(16);

            protected override void OnGUI(Ui ui)
            {
                ui.Panel(ui.Place(UiAnchor.Center, new float2(52, 76)));
                ui.Label(ui.Place(UiAnchor.Center, new float2(50, 10), new float2(0, 27)), Texts["title"], 6);
                ui.TextField(1, ui.Place(UiAnchor.Center, new float2(44, 9), new float2(0, 6)), name, out _, Texts["name"]);
                ui.Button(2, ui.Place(UiAnchor.Center, new float2(30, 9), new float2(0, -9)), Texts["play"]);
                ui.Label(ui.Place(UiAnchor.Center, new float2(48, 6), new float2(0, -22)), Texts["score"], 4);
                ui.Number(ui.Place(UiAnchor.Center, new float2(48, 8), new float2(0, -29)), 12850, 6);
            }
        }
    }
}
