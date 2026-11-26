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

        [TearDown]
        public void TearDown()
        {
            EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
            AssetDatabase.DeleteAsset("Assets/FlintTemp");
        }

        [Test]
        public void SceneBootstrap_Create_SavesExactlyThreeObjects()
        {
            SceneBootstrap.Create(Path);
            var scene = EditorSceneManager.OpenScene(Path);
            var roots = scene.GetRootGameObjects();
            CollectionAssert.AreEquivalent(new[] { "Host", "Camera", "AudioListener" }, roots.Select(r => r.name).ToArray());
            Assert.IsNotNull(roots.Single(r => r.name == "Host").GetComponent<FlintHost>());
            Assert.IsTrue(roots.Single(r => r.name == "Camera").GetComponent<Camera>().orthographic);
        }
    }
}
