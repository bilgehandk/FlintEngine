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
        // What the shaders take in one call everywhere; see their forcemaxcount.
        private const int Recorded = 256;
        private readonly Matrix4x4[] placed = new Matrix4x4[Recorded];
        private MaterialPropertyBlock recording;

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
                for (var i = 0; i < queue.BatchCount; i++)
                {
                    var batch = queue.Batch(i);
                    var material = MaterialOrDefault(batch.Material);
                    if (i == blocks.Count) blocks.Add(CreateBlock());
                    var block = blocks[i];
                    NativeArray<Vector4>.Copy(colors, batch.Start, page, 0, batch.Count);
                    block.SetVectorArray(Tint, page);
                    Shine(block, light);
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

        // The command buffer copies what it is given, so one block and one array of matrices serve every call.
        public void Record(UnityEngine.Rendering.CommandBuffer commands, MeshRenderQueue queue, List<Mesh> meshes, in Light3D light)
        {
            if (queue.InstanceCount == 0) return;
            var matrices = queue.Matrices.Reinterpret<Matrix4x4>();
            var colors = queue.Colors.Reinterpret<Vector4>();
            if (recording == null) recording = CreateBlock();
            Shine(recording, light);
            for (var i = 0; i < queue.BatchCount; i++)
            {
                var batch = queue.Batch(i);
                for (var done = 0; done < batch.Count; done += Recorded)
                {
                    var count = math.min(Recorded, batch.Count - done);
                    NativeArray<Matrix4x4>.Copy(matrices, batch.Start + done, placed, 0, count);
                    NativeArray<Vector4>.Copy(colors, batch.Start + done, page, 0, count);
                    recording.SetVectorArray(Tint, page);
                    commands.DrawMeshInstanced(meshes[batch.Mesh.Value - 1], 0, MaterialOrDefault(batch.Material), 0, placed, count, recording);
                }
            }
        }

        // A number nobody added draws with the default material.
        private Material MaterialOrDefault(MaterialId id) => materials[id.Value < materials.Count ? id.Value : 0];

        private static void Shine(MaterialPropertyBlock block, in Light3D light)
        {
            block.SetVector(ToLight, (Vector4)new float4(-math.normalizesafe(light.Direction), 0));
            block.SetColor(LightColor, light.Color);
            block.SetColor(AmbientColor, light.Ambient);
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
