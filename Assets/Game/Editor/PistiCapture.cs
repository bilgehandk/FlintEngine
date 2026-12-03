using System;
using System.Collections.Generic;
using System.IO;
using Flint.Core;
using Flint.Host;
using Game.Pisti;
using Unity.Mathematics;
using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering;
using CommandBuffer = UnityEngine.Rendering.CommandBuffer;

namespace Game.Editor
{
    /// <summary>
    /// Takes the pictures of the Pisti sample for the documentation: the menu, the shuffle, a hand being played and the end
    /// of a game, and of a name entry in two languages with the sample's font, all drawn by the engine's render queue. Needs a graphics device; run it with <c>tools/pisti.sh shots</c>.
    /// </summary>
    public static class PistiCapture
    {
        private const string Content = "Assets/StreamingAssets/Flint";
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
            using var session = Session.Pisti(540, 960);
            // The cards fly off the screen when the game starts; the picture shows the menu at rest.
            session.Run(60);
            session.Save(folder, "pisti-menu");
            session.Click(new float2(0.5f, 0.5f));
            session.WaitFor(PistiPhase.Shuffling);
            session.Run(25);
            session.Save(folder, "pisti-shuffle");
            session.WaitFor(PistiPhase.YourTurn);
            session.Run(20);
            session.Save(folder, "pisti-play");
            session.PlayOut();
            session.Run(90);
            session.Save(folder, "pisti-over");
        }

        // A name entry in the chosen language, typed into like a player would.
        private static void Interface(string folder, string language, string name)
        {
            using var session = new Session(540, 600, assets => new NameEntry(assets, language));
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

        private sealed unsafe class Session : IInputSource, IDisposable
        {
            private readonly IFlintApp app;
            private readonly HostLoop loop;
            private readonly Material material;
            private readonly Mesh mesh = new Mesh { indexFormat = IndexFormat.UInt32 };
            private readonly CommandBuffer commands = new CommandBuffer();
            private readonly RenderTexture target;
            private RawInput next = new RawInput { Pointer = 0.5f };

            /// <summary>The Pisti sample at a screen size.</summary>
            public static Session Pisti(int width, int height) =>
                new Session(width, height, assets => new PistiApp(assets, new MemorySaveStore()));

            /// <summary>Types one character.</summary>
            public void Type(char character)
            {
                next.Typed = default;
                next.Typed.Add(character);
                Run(1);
                next.Typed = default;
            }

            /// <summary>Starts an app at a screen size.</summary>
            public Session(int width, int height, Func<IAssetProvider, IFlintApp> create)
            {
                var assets = new MemoryAssetProvider();
                foreach (var path in Directory.GetFiles(Content, "pisti*.bytes"))
                    assets.Add(Path.GetFileName(path), File.ReadAllBytes(path));
                material = AssetDatabase.LoadAssetAtPath<Material>(PistiSetup.MaterialPath)
                           ?? throw new FileNotFoundException($"There is no material at {PistiSetup.MaterialPath}.");
                app = create(assets);
                loop = new HostLoop(app, 128, spriteCapacity: 1024, input: this) { Screen = ScreenInfo.FromPixels(width, height) };
                target = new RenderTexture(width, height, 0, RenderTextureFormat.ARGB32);
                target.Create();
                Run(3);
            }

            /// <inheritdoc/>
            public void Poll(ref RawInput input)
            {
                input = next;
                next.Pressed = next.Released = 0;
            }

            /// <summary>Runs a number of frames.</summary>
            public void Run(int frames)
            {
                for (var i = 0; i < frames; i++) loop.Frame(1.0 / 60);
            }

            /// <summary>Clicks at a viewport position.</summary>
            public void Click(float2 screen)
            {
                next.Pointer = screen;
                next.Held = next.Pressed = RawInput.Bit(InputButton.Pointer);
                Run(1);
                next.Held = 0;
                next.Released = RawInput.Bit(InputButton.Pointer);
                Run(1);
            }

            /// <summary>Runs until the game reaches a phase.</summary>
            public void WaitFor(PistiPhase phase)
            {
                for (var i = 0; i < 2000 && ((PistiApp)app).Phase != phase; i++) Run(1);
            }

            /// <summary>Plays the game to its end.</summary>
            public void PlayOut()
            {
                for (var i = 0; i < 20000 && ((PistiApp)app).Phase != PistiPhase.Over; i++)
                {
                    if (((PistiApp)app).Phase == PistiPhase.YourTurn) next.Pressed = RawInput.Bit(InputButton.Primary);
                    Run(1);
                }
            }

            /// <summary>Writes the current picture as a PNG.</summary>
            public void Save(string folder, string name)
            {
                Draw();
                var previous = RenderTexture.active;
                RenderTexture.active = target;
                var picture = new Texture2D(target.width, target.height, TextureFormat.RGBA32, false);
                picture.ReadPixels(new Rect(0, 0, target.width, target.height), 0, 0);
                picture.Apply();
                RenderTexture.active = previous;
                File.WriteAllBytes(Path.Combine(folder, name + ".png"), picture.EncodeToPNG());
                UnityEngine.Object.DestroyImmediate(picture);
            }

            /// <inheritdoc/>
            public void Dispose()
            {
                loop.Dispose();
                (app as IDisposable)?.Dispose();
                commands.Release();
                target.Release();
                UnityEngine.Object.DestroyImmediate(target);
                UnityEngine.Object.DestroyImmediate(mesh);
            }

            private void Draw()
            {
                var queue = loop.Sprites;
                var quads = queue.QuadCount;
                var vertices = new Vector3[quads * 4];
                var colors = new Color32[quads * 4];
                var uvs = new Vector2[quads * 4];
                for (var i = 0; i < vertices.Length; i++)
                {
                    var vertex = queue.Vertices[i];
                    vertices[i] = new Vector3(vertex.Position.x, vertex.Position.y, 0);
                    var c = vertex.Color;
                    colors[i] = new Color32((byte)c, (byte)(c >> 8), (byte)(c >> 16), (byte)(c >> 24));
                    uvs[i] = new Vector2(vertex.Uv.x, vertex.Uv.y);
                }

                var indices = new List<int>(quads * 6);
                for (var quad = 0; quad < quads; quad++)
                {
                    var first = quad * 4;
                    indices.Add(first);
                    indices.Add(first + 1);
                    indices.Add(first + 2);
                    indices.Add(first + 2);
                    indices.Add(first + 3);
                    indices.Add(first);
                }

                mesh.Clear();
                mesh.vertices = vertices;
                mesh.colors32 = colors;
                mesh.uv = uvs;
                mesh.SetTriangles(indices, 0);
                var view = queue.View;
                commands.Clear();
                commands.SetRenderTarget(target);
                commands.ClearRenderTarget(true, true, Felt);
                commands.SetViewProjectionMatrices(Matrix4x4.identity,
                    Matrix4x4.Ortho(view.Min.x, view.Max.x, view.Min.y, view.Max.y, -1, 1));
                commands.DrawMesh(mesh, Matrix4x4.identity, material);
                Graphics.ExecuteCommandBuffer(commands);
            }
        }
    }
}
