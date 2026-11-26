using System.Linq;
using Flint.Host;
using NUnit.Framework;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

namespace Flint.Tools.Tests
{
    public sealed class SceneBootstrapTests
    {
        private const string Path = "Assets/FlintTemp/Test.unity";
        private const string MaterialPath = "Assets/FlintTemp/Sprite.mat";

        [TearDown]
        public void TearDown()
        {
            EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
            AssetDatabase.DeleteAsset("Assets/FlintTemp");
        }

        [Test]
        public void SceneBootstrap_Create_SavesExactlyThreeObjects()
        {
            SceneBootstrap.Create(Path, MaterialPath);
            var scene = EditorSceneManager.OpenScene(Path);
            var roots = scene.GetRootGameObjects();
            CollectionAssert.AreEquivalent(new[] { "Host", "Camera", "AudioListener" }, roots.Select(r => r.name).ToArray());
            Assert.IsNotNull(roots.Single(r => r.name == "Host").GetComponent<FlintHost>());
            Assert.IsTrue(roots.Single(r => r.name == "Camera").GetComponent<Camera>().orthographic);
        }
    

        [Test]
        public void SceneBootstrap_Create_AssignsASpriteMaterialAsset()
        {
            SceneBootstrap.Create(Path, MaterialPath);
            var scene = EditorSceneManager.OpenScene(Path);
            var host = scene.GetRootGameObjects().Single(r => r.name == "Host").GetComponent<FlintHost>();
            Assert.IsNotNull(host.SpriteMaterial);
            Assert.AreEqual(MaterialPath, AssetDatabase.GetAssetPath(host.SpriteMaterial));
            Assert.AreEqual(SpriteMeshRenderer.ShaderName, host.SpriteMaterial.shader.name);
        }

        [Test]
        public void SceneBootstrap_Create_ConnectsTheCameraToTheHost()
        {
            SceneBootstrap.Create(Path, MaterialPath);
            var scene = EditorSceneManager.OpenScene(Path);
            var roots = scene.GetRootGameObjects();
            var host = roots.Single(r => r.name == "Host").GetComponent<FlintHost>();
            Assert.AreSame(roots.Single(r => r.name == "Camera").GetComponent<Camera>(), host.ViewCamera);
        }

        [Test]
        public void SceneBootstrap_Create_ReusesAnExistingMaterial()
        {
            SceneBootstrap.Create(Path, MaterialPath);
            var first = AssetDatabase.AssetPathToGUID(MaterialPath);
            SceneBootstrap.Create(Path, MaterialPath);
            Assert.AreEqual(first, AssetDatabase.AssetPathToGUID(MaterialPath));
        }
    }
}
