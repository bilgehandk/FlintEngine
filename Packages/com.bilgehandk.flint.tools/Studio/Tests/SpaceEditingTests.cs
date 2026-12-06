using System;
using System.IO;
using System.Linq;
using Flint.Core;
using Flint.Core3D;
using NUnit.Framework;
using Unity.Mathematics;

namespace Flint.Studio.Tests
{
    // What the editor needs to make and check 3D entities.
    public sealed class SpaceEditingTests
    {
        private const string Folder = "Temp/FlintSpaceEditing";

        private static ComponentSchema Schema => ComponentSchema.CreateStandard().Add3D();

        [TearDown]
        public void TearDown()
        {
            if (Directory.Exists(Folder)) Directory.Delete(Folder, true);
        }

        private static StudioSession Open(string entities = "")
        {
            Directory.CreateDirectory(Folder);
            var path = Folder + "/space.scene.json";
            File.WriteAllText(path, @"{ ""format"": ""flint.scene"", ""version"": 1, ""entities"": [" + entities + "] }");
            return StudioSession.Open(path, Schema, Folder);
        }

        [Test]
        public void MeshesMaterialsAndTurns_AreFieldsOfTheirOwnKind()
        {
            var document = Open().Document;

            var mesh = document.Description("flint3d.mesh");
            Assert.AreEqual(FieldKind.Mesh, mesh.Field("Mesh").Kind);
            Assert.AreEqual(FieldKind.Material, mesh.Field("Material").Kind);
            Assert.AreEqual(FieldKind.Color, mesh.Field("Color").Kind);
            Assert.AreEqual(FieldKind.Rotation, document.Description("flint3d.rotation").Field("Value").Kind);
            Assert.IsTrue(mesh.Field("Mesh").Default.IsNull);
        }

        [Test]
        public void AnEntityInSpace_IsAddedWithItsMesh_AsOneStep()
        {
            var session = Open();

            session.AddSpaceEntity(new float3(1, 0, 2.5f), "gem", "glass");
            var id = session.Selection.Single();

            Assert.IsTrue(SceneSpace.TryRead(session.Document, id, out var placed));
            Assert.AreEqual(new float3(1, 0, 2.5f), placed.Position);
            Assert.AreEqual("gem", placed.Mesh);
            Assert.AreEqual("glass", placed.Material);
            session.Undo();
            Assert.IsEmpty(session.Document.Entities);

            session.AddSpaceEntity(0);
            Assert.IsNull(session.Document.Find(session.Selection.Single()).Component("flint3d.mesh"));
        }

        [Test]
        public void Nudging_MovesTheSelectionInSpace()
        {
            var session = Open();
            session.AddSpaceEntity(1);

            session.NudgeSpace(new float3(0.5f, 0, -1));

            SceneSpace.TryRead(session.Document, session.Selection.Single(), out var placed);
            Assert.AreEqual(new float3(1.5f, 1, 0), placed.Position);
        }

        [Test]
        public void Problems_NameMissingMeshesAndMaterials()
        {
            var session = Open(@"
                { ""components"": { ""flint3d.position"": {}, ""flint3d.mesh"": { ""Mesh"": ""gem"" } } },
                { ""components"": { ""flint3d.position"": {}, ""flint3d.mesh"": { ""Mesh"": ""gone"", ""Material"": ""lost"" } } },
                { ""components"": { ""flint3d.mesh"": {} } }");

            var problems = session.Problems(_ => true, name => name == "gem", name => name == "glass").Select(p => p.Message).ToList();

            Assert.AreEqual(4, problems.Count, string.Join("\n", problems));
            StringAssert.Contains("'gone'", problems[0]);
            StringAssert.Contains("'lost'", problems[1]);
            StringAssert.Contains("no mesh chosen", problems[2]);
            StringAssert.Contains("no 3D position", problems[3]);
            Assert.IsEmpty(session.Problems(_ => true), "without a list of meshes nothing is said about them");
        }

        [Test]
        public void TheCatalog_ListsModels_AndSaysWhatIsWrongWithABrokenOne()
        {
            Directory.CreateDirectory(Folder);
            File.Copy("Assets/Game/Source/jewel3d-ruby.glb", Folder + "/ruby.glb");
            File.WriteAllBytes(Folder + "/broken.glb", new byte[] { 1, 2, 3 });

            var models = AssetCatalog.Filter(AssetCatalog.Scan(Folder), "", AssetKind.Model);

            CollectionAssert.AreEqual(new[] { "broken", "ruby" }, models.Select(m => m.Name).ToArray());
            Assert.IsNotNull(models[0].Problem);
            Assert.IsNull(models[1].Problem);
        }
    }
}
