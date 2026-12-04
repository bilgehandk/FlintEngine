using System;
using System.Collections.Generic;
using Flint.Core;
using Flint.Core3D;
using Flint.Host;
using Unity.Mathematics;
using UnityEngine;

namespace Flint.Host3D
{
    /// <summary>
    /// The 3D picture of a game, drawn under its sprites: it keeps the meshes and materials, turns a world's
    /// <see cref="Mesh3D"/> and <see cref="BlobShadow3D"/> components into instanced draws, and owns the one camera that
    /// shows them. An app returns it from <see cref="IUnderlayApp.Underlay"/> and calls <see cref="Prepare"/> while it
    /// renders; it disposes the stage when it ends.
    /// </summary>
    public sealed class MeshStage : IUnderlay, IDisposable
    {
        /// <summary>Name of the shader of the default material.</summary>
        public const string ShaderName = "Flint/Mesh";

        private readonly List<Mesh> meshes = new List<Mesh>();
        private readonly MeshTable table;
        private readonly MeshDrawer drawer = new MeshDrawer();
        private readonly Mesh shadowQuad;
        private readonly MeshId shadowId;
        private readonly MaterialId shadowMaterial;
        private Camera eye;
        // The camera above and the layer it was made blind to, while that is so.
        private Camera blinded;
        private int blindedLayer;
        private bool disposed;

        /// <summary>
        /// Room for <paramref name="meshCapacity"/> meshes and <paramref name="instanceCapacity"/> visible instances; more
        /// instances make the storage grow.
        /// </summary>
        public MeshStage(int meshCapacity = 64, int instanceCapacity = 1024)
        {
            var standard = Load("Flint3D/FlintMesh");
            var shadow = Load("Flint3D/FlintShadow");
            // One more for the square of the shadows.
            table = new MeshTable(meshCapacity + 1);
            Queue = new MeshRenderQueue(instanceCapacity);
            drawer.AddMaterial(standard);
            shadowMaterial = drawer.AddMaterial(shadow);
            shadowQuad = LevelSquare();
            shadowId = Register(shadowQuad);
        }

        /// <summary>The camera of the meshes. Rays through screen points, for picking, come from it.</summary>
        public Camera3D View = Camera3D.Perspective(new float3(0, 0, -10), quaternion.identity, math.PI / 3, 0.3f, 200);

        /// <summary>The light.</summary>
        public Light3D Light = Light3D.Default;

        /// <summary>The colour behind everything.</summary>
        public Color Background = new Color(0.08f, 0.09f, 0.12f);

        /// <summary>
        /// The Unity layer the stage draws on, which nothing else should use: the camera the stage is presented below
        /// stops seeing it until the stage is disposed.
        /// </summary>
        public int Layer { get; set; } = 31;

        /// <summary>The material of meshes that name none: lit, in the mesh's vertex colours.</summary>
        public MaterialId DefaultMaterial => default;

        /// <summary>The instances of the last preparation.</summary>
        public MeshRenderQueue Queue { get; }

        internal Camera Eye => eye;

        /// <summary>
        /// Adds a mesh, which stays the caller's to destroy. A mesh without vertex colours gets white ones, and one without
        /// normals gets them computed.
        /// </summary>
        public MeshId AddMesh(Mesh mesh)
        {
            ThrowIfDisposed();
            if (mesh == null) throw new ArgumentNullException(nameof(mesh));
            Complete(mesh);
            return Register(mesh);
        }

        /// <summary>
        /// Adds a material with the <see cref="ShaderName"/> shader or one that reads the same instance data. Instancing
        /// must be enabled on it.
        /// </summary>
        public MaterialId AddMaterial(Material material)
        {
            ThrowIfDisposed();
            if (material == null) throw new ArgumentNullException(nameof(material));
            if (!material.enableInstancing)
                throw new ArgumentException($"Material '{material.name}' needs GPU instancing enabled.", nameof(material));
            return drawer.AddMaterial(material);
        }

        /// <summary>
        /// Culls and sorts the meshes of <paramref name="world"/> as <see cref="View"/> sees them at an aspect ratio of
        /// width / height. <paramref name="alpha"/> blends from <see cref="Previous3D"/> to now.
        /// </summary>
        public void Prepare(World world, float alpha, float aspect)
        {
            ThrowIfDisposed();
            if (world == null) throw new ArgumentNullException(nameof(world));
            if (!world.TryStore<Mesh3D>(out var drawn) || !world.TryStore<Position3D>(out var positions))
            {
                Queue.Clear();
                return;
            }

            world.TryStore<Rotation3D>(out var rotations);
            world.TryStore<Scale3D>(out var scales);
            world.TryStore<Previous3D>(out var previous);
            world.TryStore<BlobShadow3D>(out var shadows);
            Queue.Shadows = new BlobShadows { Store = shadows, Quad = shadowId, Material = shadowMaterial };
            Queue.Prepare(drawn, positions, rotations, scales, table, View, aspect, previous, alpha);
        }

        /// <inheritdoc />
        public void Present(Camera over)
        {
            ThrowIfDisposed();
            if (over == null) throw new ArgumentNullException(nameof(over));
            if (eye == null) eye = CreateEye();
            Aim(over);
            Blind(over);
            drawer.Draw(Queue, meshes, eye, Layer, Light);
        }

        /// <inheritdoc />
        public void Dispose()
        {
            if (disposed) return;
            disposed = true;
            Unblind();
            if (eye != null) Destroy(eye.gameObject);
            Destroy(shadowQuad);
            Queue.Dispose();
            table.Dispose();
        }

        private static Camera CreateEye()
        {
            var created = new GameObject("Flint 3D View") { hideFlags = HideFlags.DontSave }.AddComponent<Camera>();
            created.clearFlags = CameraClearFlags.SolidColor;
            created.allowHDR = false;
            return created;
        }

        private void Aim(Camera over)
        {
            eye.depth = over.depth - 1;
            eye.targetTexture = over.targetTexture;
            eye.rect = over.rect;
            eye.allowMSAA = over.allowMSAA;
            eye.cullingMask = 1 << Layer;
            eye.backgroundColor = Background;
            eye.orthographic = View.IsOrthographic;
            if (View.IsOrthographic) eye.orthographicSize = View.OrthoHalfHeight;
            else eye.fieldOfView = math.degrees(View.VerticalFov);
            eye.nearClipPlane = View.Near;
            eye.farClipPlane = View.Far;
            eye.transform.SetPositionAndRotation(View.Position, View.Rotation);
        }

        // Draws bound to one camera did not show while playing, so the layer keeps the meshes apart instead.
        private void Blind(Camera over)
        {
            if (blinded == over && blindedLayer == Layer) return;
            Unblind();
            if ((over.cullingMask & 1 << Layer) == 0) return;
            over.cullingMask &= ~(1 << Layer);
            blinded = over;
            blindedLayer = Layer;
        }

        private void Unblind()
        {
            if (blinded != null) blinded.cullingMask |= 1 << blindedLayer;
            blinded = null;
        }

        private MeshId Register(Mesh mesh)
        {
            var bounds = mesh.bounds;
            var id = table.Add(new MeshBounds { Center = bounds.center, Extents = bounds.extents });
            meshes.Add(mesh);
            return id;
        }

        private static void Complete(Mesh mesh)
        {
            if (!mesh.HasVertexAttribute(UnityEngine.Rendering.VertexAttribute.Normal)) mesh.RecalculateNormals();
            if (mesh.HasVertexAttribute(UnityEngine.Rendering.VertexAttribute.Color)) return;
            var white = new Color32[mesh.vertexCount];
            for (var i = 0; i < white.Length; i++) white[i] = new Color32(255, 255, 255, 255);
            mesh.colors32 = white;
        }

        private static Mesh LevelSquare()
        {
            var mesh = new Mesh
            {
                name = "Flint Blob Shadow",
                vertices = new[] { new Vector3(-0.5f, 0, -0.5f), new Vector3(-0.5f, 0, 0.5f), new Vector3(0.5f, 0, 0.5f), new Vector3(0.5f, 0, -0.5f) },
                triangles = new[] { 0, 1, 2, 0, 2, 3 },
                hideFlags = HideFlags.DontSave,
            };
            mesh.RecalculateBounds();
            return mesh;
        }

        private static Material Load(string path)
        {
            var material = Resources.Load<Material>(path);
            return material != null ? material : throw new InvalidOperationException($"The material '{path}' of Flint Host 3D is missing.");
        }

        private static void Destroy(UnityEngine.Object target)
        {
            if (Application.isPlaying) UnityEngine.Object.Destroy(target);
            else UnityEngine.Object.DestroyImmediate(target);
        }

        private void ThrowIfDisposed()
        {
            if (disposed) throw new ObjectDisposedException(nameof(MeshStage));
        }
    }
}
