using System;
using System.Collections.Generic;
using System.IO;
using Flint.Core;
using Flint.Host;
using Flint.Studio;
using Game.Arcade;
using Unity.Mathematics;
using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering;
using CommandBuffer = UnityEngine.Rendering.CommandBuffer;

namespace Game.Editor
{
    /// <summary>
    /// Takes the pictures of the documentation: the sample game played by a small bot and the layouts of the editor's
    /// templates, all drawn by the engine's render queue and sprite shader. Needs a graphics device.
    /// Run it with <c>tools/screenshots.sh</c>.
    /// </summary>
    public static class DocsCapture
    {
        /// <summary>The still pictures <see cref="Capture"/> writes, without their extension.</summary>
        public static readonly string[] Stills =
        {
            "game-menu", "game-play", "game-over", "game-phone-menu", "game-phone-play",
            "template-hyper-casual", "template-platformer", "template-cards", "template-rpg", "template-action",
            "effect-pickup", "effect-explosion", "effect-dust", "effect-smoke", "effect-confetti", "effect-rain",
            "three-d-table", "three-d-above",
        };

        private const string Content = "Assets/StreamingAssets/Flint";
        private static readonly Color GameBackground = new Color32(14, 12, 20, 255);

        /// <summary>Batch mode entry: writes into the folder named by FLINT_CAPTURE, or Artifacts/capture.</summary>
        public static void Run()
        {
            var folder = Environment.GetEnvironmentVariable("FLINT_CAPTURE");
            Capture(string.IsNullOrEmpty(folder) ? "Artifacts/capture" : folder, 90);
        }

        /// <summary>
        /// Writes <see cref="Stills"/> as PNG files into <paramref name="folder"/>, and <paramref name="frames"/> pictures
        /// of a running game, 12.5 per second, into its <c>run</c> and <c>phone</c> subfolders.
        /// </summary>
        public static void Capture(string folder, int frames)
        {
            if (SystemInfo.graphicsDeviceType == GraphicsDeviceType.Null)
                throw new InvalidOperationException("Taking pictures needs a graphics device: leave out -nographics.");
            Directory.CreateDirectory(folder);
            using (var game = new Session(1280, 720))
            {
                game.Save(folder, "game-menu");
                game.Start();
                game.Play(until: 60);
                game.Save(folder, "game-play");
                game.Lose();
                game.Save(folder, "game-over");
            }

            using (var phone = new Session(540, 1170))
            {
                phone.Save(folder, "game-phone-menu");
                phone.Start();
                phone.Play(until: 60);
                phone.Save(folder, "game-phone-play");
            }

            Record(Path.Combine(folder, "run"), 640, 360, frames);
            Record(Path.Combine(folder, "phone"), 360, 780, frames);
            Templates(folder);
            Effects(folder);
            ThreeDCapture.Capture(folder);
        }

        // Every preset of the effect editor, a moment after it starts, with the engine's own pool and renderer.
        private static void Effects(string folder)
        {
            var source = Path.Combine(Path.GetTempPath(), "flint-capture-" + Guid.NewGuid().ToString("N"));
            try
            {
                Directory.CreateDirectory(source);
                // A white square, so that the pictures show the colours of the presets.
                Directory.CreateDirectory(Path.Combine(source, "dot.atlas"));
                File.WriteAllBytes(Path.Combine(source, "dot.atlas", "dot.png"), WhiteSquare(16));
                using var preview = new ScenePreview(source, Path.Combine(source, "cache"));
                using var library = new SpriteLibrary();
                library.AddAtlas(SpriteAtlas.Load(File.ReadAllBytes(Path.Combine(source, "cache", "dot.atlas.bytes"))));
                foreach (var preset in EffectPreset.All)
                {
                    var effect = preset.Effect;
                    effect.Sprite = library.Find("dot");
                    using var pool = new ParticlePool(2048);
                    using var stream = new SpriteStream(2048);
                    var id = pool.Add(preset.Id, effect);
                    pool.Burst(id, 0);
                    var pending = 0f;
                    // Long enough for a burst to spread and for a flow to fill the picture.
                    var steps = effect.Rate > 0 ? 90 : preset.Id == "confetti" ? 24 : preset.Id == "pickup" ? 7 : 12;
                    for (var i = 0; i < steps; i++)
                    {
                        pool.Update(1f / 60);
                        pool.Flow(id, 0, 1f / 60, ref pending);
                    }

                    pool.Draw(stream);
                    // Rain falls from where it is born; the others spread around it.
                    var half = preset.Id == "dust" ? new float2(1.2f, 0.9f) : preset.Id == "pickup" ? new float2(2, 1.5f)
                        : preset.Id == "smoke" ? new float2(2.4f, 1.8f) : new float2(4, 3);
                    var center = preset.Id == "rain" ? new float2(0, -4) : preset.Id == "confetti" ? new float2(0, 1.5f)
                        : preset.Id == "smoke" ? new float2(0, 0.8f) : preset.Id == "dust" ? new float2(0, 0.2f) : float2.zero;
                    Write(preview.Render(stream, new Rect2D(center - half, center + half), 320, 240),
                        Path.Combine(folder, "effect-" + preset.Id + ".png"));
                }
            }
            finally
            {
                if (Directory.Exists(source)) Directory.Delete(source, true);
            }
        }

        private static void Record(string folder, int width, int height, int frames)
        {
            if (frames <= 0) return;
            Directory.CreateDirectory(folder);
            using var game = new Session(width, height);
            game.Start();
            for (var i = 0; i < frames; i++)
            {
                // Every fifth frame at 62.5 simulated frames per second.
                for (var step = 0; step < 5; step++) game.Step();
                game.Save(folder, i.ToString("000"));
            }
        }

        private static void Templates(string folder)
        {
            var source = Path.Combine(Path.GetTempPath(), "flint-capture-" + Guid.NewGuid().ToString("N"));
            try
            {
                Directory.CreateDirectory(source);
                StarterArt.Ensure(source);
                var schema = ComponentSchema.CreateStandard();
                using var preview = new ScenePreview(source, Path.Combine(source, "cache"));
                foreach (var template in SceneTemplates.All)
                {
                    if (template.Id == "empty") continue;
                    var portrait = template.Id == "hyper-casual";
                    var document = SceneDocument.Parse(SceneTemplates.Build(template.Id, schema), schema);
                    var tiles = SceneTemplates.BuildTiles(template.Id);
                    var viewport = new SceneViewport
                    {
                        Center = 0, HalfHeight = portrait ? 8.5f : 7.5f,
                        Size = portrait ? new float2(360, 640) : new float2(640, 400),
                    };
                    var picture = preview.Render(document, viewport, (int)viewport.Size.x, (int)viewport.Size.y,
                        tiles == null ? null : TilemapDocument.Parse(tiles));
                    Write(picture, Path.Combine(folder, "template-" + template.Id + ".png"));
                }
            }
            finally
            {
                if (Directory.Exists(source)) Directory.Delete(source, true);
            }
        }

        private static byte[] WhiteSquare(int side)
        {
            var texture = new Texture2D(side, side);
            try
            {
                var pixels = new Color32[side * side];
                for (var i = 0; i < pixels.Length; i++) pixels[i] = new Color32(255, 255, 255, 255);
                texture.SetPixels32(pixels);
                return texture.EncodeToPNG();
            }
            finally
            {
                UnityEngine.Object.DestroyImmediate(texture);
            }
        }

        private static void Write(RenderTexture picture, string path)
        {
            var before = RenderTexture.active;
            var copy = new Texture2D(picture.width, picture.height, TextureFormat.RGB24, false);
            try
            {
                RenderTexture.active = picture;
                copy.ReadPixels(new Rect(0, 0, picture.width, picture.height), 0, 0);
                File.WriteAllBytes(path, copy.EncodeToPNG());
            }
            finally
            {
                RenderTexture.active = before;
                UnityEngine.Object.DestroyImmediate(copy);
            }
        }

        // The sample game on a screen of a given size, steered by a bot.
        private sealed unsafe class Session : IInputSource, IDisposable
        {
            private readonly ArcadeApp app;
            private readonly HostLoop loop;
            private readonly Material material;
            private readonly Mesh mesh = new Mesh { indexFormat = IndexFormat.UInt32 };
            private readonly CommandBuffer commands = new CommandBuffer();
            private readonly RenderTexture target;
            private RawInput next = new RawInput { Pointer = 0.5f };

            /// <summary>Starts the app at a screen size.</summary>
            public Session(int width, int height)
            {
                var assets = new MemoryAssetProvider();
                foreach (var path in Directory.GetFiles(Content, "arcade*.bytes"))
                    assets.Add(Path.GetFileName(path), File.ReadAllBytes(path));
                material = AssetDatabase.LoadAssetAtPath<Material>(ArcadeSetup.MaterialPath)
                           ?? throw new FileNotFoundException($"There is no material at {ArcadeSetup.MaterialPath}.");
                app = new ArcadeApp(assets, new MemorySaveStore());
                loop = new HostLoop(app, 256, spriteCapacity: 1024, input: this) { Screen = ScreenInfo.FromPixels(width, height) };
                target = new RenderTexture(width, height, 0, RenderTextureFormat.ARGB32);
                target.Create();
                for (var i = 0; i < 3; i++) Step();
            }

            /// <inheritdoc/>
            public void Poll(ref RawInput input)
            {
                input = next;
                next.Pressed = next.Released = 0;
            }

            /// <summary>Runs one frame with the steering of the script.</summary>
            public void Step() => Frame(Steer());

            /// <summary>Presses start and waits for the game.</summary>
            public void Start()
            {
                next.Pressed = next.Released = RawInput.Bit(InputButton.Start);
                Frame(0);
                Step();
            }

            /// <summary>Plays until the score is reached or half a minute has passed.</summary>
            public void Play(int until)
            {
                for (var i = 0; i < 1800 && app.Rules.Score < until && app.Phase == ArcadePhase.Playing; i++) Step();
                // A moment longer, so that the coin has settled somewhere new.
                for (var i = 0; i < 20; i++) Step();
            }

            /// <summary>Walks into slimes until the game is over.</summary>
            public void Lose()
            {
                var velocities = loop.World.Store<Velocity2D>();
                var positions = loop.World.Store<Position2D>();
                for (var i = 0; i < 1200 && app.Phase == ArcadePhase.Playing; i++)
                {
                    if (!app.Rules.Protected) positions.Get(app.Player).Value = positions.Get(velocities.EntityAt(0)).Value;
                    Frame(0);
                }

                Frame(0);
            }

            /// <summary>Writes the current picture as a PNG.</summary>
            public void Save(string folder, string name)
            {
                Draw();
                Write(target, Path.Combine(folder, name + ".png"));
            }

            /// <inheritdoc/>
            public void Dispose()
            {
                loop.Dispose();
                app.Dispose();
                commands.Release();
                target.Release();
                UnityEngine.Object.DestroyImmediate(target);
                UnityEngine.Object.DestroyImmediate(mesh);
            }

            // Towards the coin and away from nearby slimes.
            private float2 Steer()
            {
                if (app.Phase != ArcadePhase.Playing) return 0;
                var positions = loop.World.Store<Position2D>();
                var velocities = loop.World.Store<Velocity2D>();
                var hero = positions.Get(app.Player).Value;
                var wish = math.normalizesafe(positions.Get(app.Coin).Value - hero);
                for (var i = 0; i < velocities.Count; i++)
                {
                    var away = hero - positions.Get(velocities.EntityAt(i)).Value;
                    var distance = math.max(math.length(away), 0.3f);
                    if (distance < 3) wish += away / distance * (3 - distance);
                    if (distance < 1.3f) next.Pressed = next.Released = RawInput.Bit(InputButton.Primary);
                }

                return math.normalizesafe(wish);
            }

            private void Frame(float2 move)
            {
                next.Axis = move;
                loop.Frame(1.0 / 62.5);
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
                commands.ClearRenderTarget(true, true, GameBackground);
                commands.SetViewProjectionMatrices(Matrix4x4.identity,
                    Matrix4x4.Ortho(view.Min.x, view.Max.x, view.Min.y, view.Max.y, -1, 1));
                // The sample game has a single atlas page.
                commands.DrawMesh(mesh, Matrix4x4.identity, material);
                Graphics.ExecuteCommandBuffer(commands);
            }
        }
    }
}
