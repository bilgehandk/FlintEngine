using System;
using System.Collections.Generic;
using System.IO;
using Flint.Core;
using Flint.Host;
using Unity.Mathematics;
using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering;
using CommandBuffer = UnityEngine.Rendering.CommandBuffer;

namespace Game.Editor
{
    /// <summary>Runs an app at a screen size with scripted input and writes what its render queue shows as pictures.</summary>
    internal sealed unsafe class CaptureSession : IInputSource, IDisposable
    {
        private const string Content = "Assets/StreamingAssets/Flint";
        private readonly IFlintApp app;
        private readonly HostLoop loop;
        private readonly Material material;
        private readonly Mesh mesh = new Mesh { indexFormat = IndexFormat.UInt32 };
        private readonly CommandBuffer commands = new CommandBuffer();
        private readonly RenderTexture target;
        private readonly Color background;
        private RawInput next = new RawInput { Pointer = 0.5f };

        /// <summary>Types one character.</summary>
        public void Type(char character)
        {
            next.Typed = default;
            next.Typed.Add(character);
            Run(1);
            next.Typed = default;
        }

        /// <summary>The app that runs.</summary>
        public IFlintApp App => app;

        /// <summary>Holds or presses these buttons in the next frame.</summary>
        public void Press(InputButton button) => next.Pressed = next.Released = RawInput.Bit(button);

        /// <summary>Starts an app at a screen size, drawn with a sprite material on a background colour.</summary>
        public CaptureSession(int width, int height, string materialPath, Color background,
            Func<IAssetProvider, IFlintApp> create)
        {
            this.background = background;
            var assets = new MemoryAssetProvider();
            foreach (var path in Directory.GetFiles(Content, "*.bytes"))
                assets.Add(Path.GetFileName(path), File.ReadAllBytes(path));
            material = AssetDatabase.LoadAssetAtPath<Material>(materialPath)
                       ?? throw new FileNotFoundException($"There is no material at {materialPath}.");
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

        /// <summary>Holds the pointer down at a viewport position, pressing it there first when it was up.</summary>
        public void Hold(float2 screen)
        {
            next.Pointer = screen;
            if (next.Held == 0) next.Pressed = RawInput.Bit(InputButton.Pointer);
            next.Held = RawInput.Bit(InputButton.Pointer);
            Run(1);
        }

        /// <summary>Lets the pointer go.</summary>
        public void Release()
        {
            next.Held = 0;
            next.Released = RawInput.Bit(InputButton.Pointer);
            Run(1);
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
            commands.ClearRenderTarget(true, true, background);
            commands.SetViewProjectionMatrices(Matrix4x4.identity,
                Matrix4x4.Ortho(view.Min.x, view.Max.x, view.Min.y, view.Max.y, -1, 1));
            commands.DrawMesh(mesh, Matrix4x4.identity, material);
            Graphics.ExecuteCommandBuffer(commands);
        }
    }
}
