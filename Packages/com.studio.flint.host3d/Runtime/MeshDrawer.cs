using System.Collections.Generic;
using Flint.Core3D;
using Unity.Collections;
using Unity.Mathematics;
using Unity.Profiling;
using UnityEngine;
using UnityEngine.Rendering;

namespace Flint.Host3D
{
    // Hands the batches of a prepared queue to the engine, one instanced call each, without allocating in steady state.
    internal sealed class MeshDrawer
    {
        private static readonly ProfilerMarker Marker = new ProfilerMarker("Flint.Render3D.Submit");
        private static readonly int Tint = Shader.PropertyToID("_FlintTint");
        private static readonly int ToLight = Shader.PropertyToID("_FlintToLight");
        private static readonly int LightColor = Shader.PropertyToID("_FlintLight");
        private static readonly int AmbientColor = Shader.PropertyToID("_FlintAmbient");

        private readonly List<Material> materials = new List<Material>();
        // One property block per batch: the engine reads it only later in the frame.
        private readonly List<MaterialPropertyBlock> blocks = new List<MaterialPropertyBlock>();
        private readonly Vector4[] page = new Vector4[MeshRenderQueue.MaxPerBatch];

        public Material Material(MaterialId id) => materials[id.Value];

        public MaterialId AddMaterial(Material material)
        {
            materials.Add(material);
            return new MaterialId(materials.Count - 1);
        }

        public void Draw(MeshRenderQueue queue, List<Mesh> meshes, Camera camera, int layer, in Light3D light)
        {
            using (Marker.Auto())
            {
                if (queue.InstanceCount == 0) return;
                var matrices = queue.Matrices.Reinterpret<Matrix4x4>();
                var colors = queue.Colors.Reinterpret<Vector4>();
                var towards = (Vector4)new float4(-math.normalizesafe(light.Direction), 0);
                for (var i = 0; i < queue.BatchCount; i++)
                {
                    var batch = queue.Batch(i);
                    // A number nobody added draws with the default material.
                    var material = materials[batch.Material.Value < materials.Count ? batch.Material.Value : 0];
                    if (i == blocks.Count) blocks.Add(CreateBlock());
                    var block = blocks[i];
                    NativeArray<Vector4>.Copy(colors, batch.Start, page, 0, batch.Count);
                    block.SetVectorArray(Tint, page);
                    block.SetVector(ToLight, towards);
                    block.SetColor(LightColor, light.Color);
                    block.SetColor(AmbientColor, light.Ambient);
                    var parameters = new RenderParams(material)
                    {
                        layer = layer,
                        matProps = block,
                        shadowCastingMode = ShadowCastingMode.Off,
                        receiveShadows = false,
                        // Culling happened already: the bounds only have to be in view of the stage's camera.
                        worldBounds = new Bounds(camera.transform.position, Vector3.one * (camera.farClipPlane * 4)),
                    };
                    Graphics.RenderMeshInstanced(parameters, meshes[batch.Mesh.Value - 1], 0, matrices, batch.Count, batch.Start);
                }
            }
        }

        private MaterialPropertyBlock CreateBlock()
        {
            var block = new MaterialPropertyBlock();
            // The first array fixes the length for good.
            block.SetVectorArray(Tint, page);
            return block;
        }
    }
}
