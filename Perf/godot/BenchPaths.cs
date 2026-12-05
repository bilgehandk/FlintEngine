using System;
using System.Threading.Tasks;
using Godot;

namespace Flint.Benchmarks.GodotEngine
{
    /// <summary>One way of drawing a <see cref="BenchScene"/> with Godot.</summary>
    public interface IBenchPath : IDisposable
    {
        /// <summary>Shows the sprites where they are now.</summary>
        void Render();
    }

    /// <summary>
    /// One <see cref="Sprite2D"/> node per sprite, moved from C#, as a Godot scene is usually built. The nodes of a
    /// layer share a parent, so the layer order costs no sorting.
    /// </summary>
    public sealed class SpriteNodesPath : IBenchPath
    {
        private readonly BenchScene scene;
        private readonly Node2D[] layers = new Node2D[BenchScene.Layers];
        private readonly Sprite2D[] sprites;

        /// <summary>Creates the nodes under <paramref name="parent"/>.</summary>
        public SpriteNodesPath(BenchScene scene, Node parent, Texture2D texture)
        {
            this.scene = scene;
            for (var i = 0; i < layers.Length; i++)
            {
                layers[i] = new Node2D();
                parent.AddChild(layers[i]);
            }

            sprites = new Sprite2D[scene.Count];
            var scale = Vector2.One / texture.GetWidth();
            for (var i = 0; i < scene.Count; i++)
            {
                var color = scene.Colors[i];
                sprites[i] = new Sprite2D
                {
                    Texture = texture, Scale = scale, Position = new Vector2(scene.X[i], -scene.Y[i]),
                    Modulate = Color.Color8((byte)color, (byte)(color >> 8), (byte)(color >> 16), (byte)(color >> 24)),
                };
                layers[BenchScene.Layer(i)].AddChild(sprites[i]);
            }
        }

        /// <inheritdoc />
        public void Render()
        {
            float[] x = scene.X, y = scene.Y;
            for (var i = 0; i < sprites.Length; i++) sprites[i].Position = new Vector2(x[i], -y[i]);
        }

        /// <inheritdoc />
        public void Dispose()
        {
            foreach (var layer in layers) layer.Free();
        }
    }

    /// <summary>
    /// What a Godot expert would write by hand for this scene, the counterpart of Unity path C2: one MultiMesh, the
    /// layer order settled once, the instance buffer written on every core and handed over in one call.
    /// </summary>
    public sealed class MultiMeshPath : IBenchPath
    {
        // Two rows of the transform (x, y, unused, origin) and a colour.
        private const int Stride = 12;
        private const int Block = 1024;

        private readonly BenchScene scene;
        private readonly MultiMesh multiMesh;
        private readonly MultiMeshInstance2D instance;
        private readonly float[] buffer;
        private readonly int[] places;
        private readonly Action<int> write;

        /// <summary>Creates the mesh under <paramref name="parent"/> and fixes the draw order.</summary>
        public MultiMeshPath(BenchScene scene, Node parent, Texture2D texture)
        {
            this.scene = scene;
            var quad = new QuadMesh { Size = Vector2.One };
            multiMesh = new MultiMesh { TransformFormat = MultiMesh.TransformFormatEnum.Transform2D, UseColors = true, Mesh = quad };
            // Without this the engine walks the whole buffer to find the bounds each time it changes.
            multiMesh.CustomAabb = new Aabb(
                new Vector3(-BenchScene.HalfWidth - 1, -BenchScene.HalfHeight - 1, -1),
                new Vector3(2 * BenchScene.HalfWidth + 2, 2 * BenchScene.HalfHeight + 2, 2));
            multiMesh.InstanceCount = scene.Count;
            buffer = new float[scene.Count * Stride];
            places = new int[scene.Count];
            var next = new int[BenchScene.Layers + 1];
            for (var i = 0; i < scene.Count; i++) next[BenchScene.Layer(i) + 1]++;
            for (var i = 1; i < next.Length; i++) next[i] += next[i - 1];
            for (var i = 0; i < scene.Count; i++)
            {
                places[i] = next[BenchScene.Layer(i)]++;
                var at = places[i] * Stride;
                var color = scene.Colors[i];
                buffer[at] = 1;
                buffer[at + 5] = 1;
                buffer[at + 8] = (byte)color / 255f;
                buffer[at + 9] = (byte)(color >> 8) / 255f;
                buffer[at + 10] = (byte)(color >> 16) / 255f;
                buffer[at + 11] = (byte)(color >> 24) / 255f;
            }

            write = WriteBlock;
            instance = new MultiMeshInstance2D { Multimesh = multiMesh, Texture = texture };
            parent.AddChild(instance);
            Render();
        }

        /// <inheritdoc />
        public void Render()
        {
            var blocks = (scene.Count + Block - 1) / Block;
            if (blocks > 4) Parallel.For(0, blocks, write);
            else
                for (var i = 0; i < blocks; i++) WriteBlock(i);
            RenderingServer.MultimeshSetBuffer(multiMesh.GetRid(), buffer);
        }

        private void WriteBlock(int block)
        {
            var end = Math.Min((block + 1) * Block, scene.Count);
            for (var i = block * Block; i < end; i++)
            {
                var at = places[i] * Stride;
                buffer[at + 3] = scene.X[i];
                buffer[at + 7] = -scene.Y[i];
            }
        }

        /// <inheritdoc />
        public void Dispose() => instance.Free();
    }
}
