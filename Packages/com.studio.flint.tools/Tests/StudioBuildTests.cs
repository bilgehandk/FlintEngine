using System.Linq;
using Flint.Host;
using NUnit.Framework;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

namespace Flint.Tools.Tests
{
    public sealed class StudioBuildTests
    {
        private const string Folder = "Assets/FlintStudioBuildTest";

        [TearDown]
        public void TearDown()
        {
            EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
            AssetDatabase.DeleteAsset(Folder);
        }

        [Test]
        public void AProjectWithoutAUnityScene_GetsOneThatPlaysTheStudioScene()
        {
            var path = StudioBuild.WritePlayScene(Folder, "Assets/Game/Source", "Assets/Game/Generated", "arcade");

            EditorSceneManager.OpenScene(path);
            var host = Object.FindAnyObjectByType<FlintHost>();
            var asset = (ScenePlayAsset)host.AppAsset;
            Assert.AreEqual("arcade.scene.bytes", asset.SceneFile);
            Assert.AreEqual("arcade.tilemap.bytes", asset.TilemapFile);
            Assert.IsTrue(string.IsNullOrEmpty(asset.TimelineFile), "the scene has none");
            Assert.IsTrue(string.IsNullOrEmpty(asset.InputFile), "the project has no input map");
            CollectionAssert.Contains(asset.AtlasFiles, "playground.atlas.bytes");
            var pages = new[] { host.SpriteMaterial }.Concat(host.AdditionalPageMaterials).ToArray();
            CollectionAssert.AreEqual(asset.AtlasFiles.Select(f => f.Replace(".atlas.bytes", "")), pages.Select(m => m.mainTexture.name));
            Assert.IsNotNull(host.ViewCamera);
            // The project's models come along.
            var meshes = (Flint.Host3D.ScenePlay3DAsset)asset.Extension;
            CollectionAssert.Contains(meshes.MeshFiles, "jewel3d-ruby.mesh.bytes");
            using var app = (ScenePlayApp)asset.CreateApp();
            Assert.IsNull(app.Underlay, "made when the content arrived");
        }

        [Test]
        public void ASceneThatIsNotThere_IsRefused()
        {
            Assert.Throws<Flint.Core.FlintAssetException>(
                () => StudioBuild.WritePlayScene(Folder, "Assets/Game/Source", "Assets/Game/Generated", "no-such-scene"));
        }

        [TestCase(BuildTarget.StandaloneOSX, "macos_arm64_player_nondevelopment_mono", ScriptingImplementation.Mono2x)]
        [TestCase(BuildTarget.StandaloneOSX, "macos_arm64_player_nondevelopment_il2cpp", ScriptingImplementation.IL2CPP)]
        [TestCase(BuildTarget.StandaloneWindows64, "win64_player_nondevelopment_mono", ScriptingImplementation.Mono2x)]
        [TestCase(BuildTarget.Android, "mono", ScriptingImplementation.IL2CPP)]
        public void ADesktopGameBuiltFromTheApplication_UsesMonoOnlyWhereIl2CppIsMissing(
            BuildTarget target, string variation, ScriptingImplementation backend)
        {
            var profile = BuildProfile.For(target).FallingBackToMono(new[] { "/engines/Variations/" + variation });

            Assert.AreEqual(backend, profile.Backend);
        }

        [TestCase("MacOS", BuildTarget.StandaloneOSX)]
        [TestCase("Windows", BuildTarget.StandaloneWindows64)]
        [TestCase("Android", BuildTarget.Android)]
        [TestCase("IOS", BuildTarget.iOS)]
        [TestCase("Web", BuildTarget.WebGL)]
        public void ThePlatformsOfTheApplication_AreUnitysTargets(string platform, BuildTarget target) =>
            Assert.AreEqual(target, StudioBuild.Target(platform));
    }
}
