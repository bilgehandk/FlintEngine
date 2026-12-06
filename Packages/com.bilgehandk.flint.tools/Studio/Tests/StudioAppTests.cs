using System;
using System.IO;
using System.Linq;
using Flint.Core;
using NUnit.Framework;
using UnityEditor;
using UnityEditor.Build;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.UIElements;

namespace Flint.Studio.Tests
{
    public sealed class StudioAppTests
    {
        private string folder;

        [SetUp]
        public void SetUp()
        {
            folder = Path.Combine(Path.GetTempPath(), "flint-app-" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(folder);
        }

        [TearDown]
        public void TearDown() => Directory.Delete(folder, true);

        private string At(string relative) => Path.Combine(folder, relative);

        private void Write(string relative, string text)
        {
            Directory.CreateDirectory(Path.GetDirectoryName(At(relative)));
            File.WriteAllText(At(relative), text);
        }

        private string Sdk()
        {
            foreach (var name in StudioProject.Packages) Write($"sdk/{name}/package.json", "{}");
            Write("sdk/com.bilgehandk.flint.core/Runtime/A.cs", "// a");
            return At("sdk");
        }

        [Test]
        public void ANewProject_OpensHasASceneAndItsOwnCopyOfThePackages()
        {
            var project = At("My Game");

            StudioProject.Create(project, "6000.3.7f1", Sdk());

            Assert.IsTrue(StudioProject.IsProject(project));
            Assert.AreEqual("6000.3.7f1", StudioProject.UnityVersionOf(project));
            Assert.IsTrue(File.Exists(Path.Combine(project, "Packages/com.bilgehandk.flint.core/Runtime/A.cs")));
            Assert.IsTrue(File.Exists(Path.Combine(project, "Packages/manifest.json")));
            var source = Path.Combine(project, "Assets/Game/Source");
            var scene = Directory.GetFiles(source, "*.scene.json").Single();
            Assert.Greater(StudioSession.Open(scene, ComponentSchema.CreateStandard()).Document.Entities.Count, 0);
            Assert.IsTrue(Directory.Exists(Path.Combine(source, "starter.atlas")));
        }

        // Regression: a new project had Unity's default physics SDK, and the tool package switches the physics
        // module on, so the games made with the application carried PhysX without using it.
        [Test]
        public void ANewProject_ShipsNoPhysicsEngine()
        {
            var project = At("My Game");

            StudioProject.Create(project, "6000.3.7f1", Sdk());

            const string none = "3737844653"; // The id Unity lists for the physics SDK "None".
            StringAssert.Contains("m_CurrentBackendId: " + none, File.ReadAllText(Path.Combine(project, "ProjectSettings/DynamicsManager.asset")));
        }

        [Test]
        public void ThePackagesTheApplicationCarries_HaveTheEngineAndNoneOfItsTests()
        {
            StudioAppBuild.CopyPackages(At("carried"));

            var assemblies = Directory.GetFiles(At("carried"), "*.asmdef", SearchOption.AllDirectories);
            CollectionAssert.AreEquivalent(
                new[] { "Flint.Core", "Flint.Core3D", "Flint.Host", "Flint.Host3D", "Flint.Tools", "Flint.Studio", "Flint.Studio.Model" },
                assemblies.Select(Path.GetFileNameWithoutExtension));
            Assert.IsTrue(File.Exists(At("carried/com.bilgehandk.flint.tools/Fonts/NotoSans-Regular.ttf")));
        }

        [Test]
        public void BuildingTheApplicationAgain_ReplacesThePackagesOfTheLastBuild()
        {
            StudioAppBuild.CopyPackages(At("carried"));
            Write("carried/com.bilgehandk.flint.core/Gone.cs", "// removed since");

            StudioAppBuild.CopyPackages(At("carried"));

            Assert.IsFalse(File.Exists(At("carried/com.bilgehandk.flint.core/Gone.cs")));
            Assert.IsTrue(File.Exists(At("carried/com.bilgehandk.flint.core/package.json")));
        }

        [Test]
        public void ANewProject_NeverWritesIntoAFolderThatHoldsSomething()
        {
            Write("taken/notes.txt", "mine");

            Assert.Throws<FlintAssetException>(() => StudioProject.Create(At("taken"), "6000.3.7f1", Sdk()));
            CollectionAssert.AreEqual(new[] { "notes.txt" }, Directory.GetFileSystemEntries(At("taken")).Select(Path.GetFileName));
        }

        [Test]
        public void AFolderWithoutAProjectVersion_IsNotAProject()
        {
            Directory.CreateDirectory(At("Assets"));

            Assert.IsFalse(StudioProject.IsProject(folder));
            Assert.IsNull(StudioProject.UnityVersionOf(folder));
        }

        [Test]
        public void RecentProjects_AreRememberedNewestFirstAndForgottenWhenGone()
        {
            Directory.CreateDirectory(At("one"));
            Directory.CreateDirectory(At("two"));
            var recent = new RecentProjects(At("recent.txt"));
            recent.Add(At("one"));
            recent.Add(At("two"));
            recent.Add(At("one"));

            CollectionAssert.AreEqual(new[] { At("one"), At("two") }, new RecentProjects(At("recent.txt")).Folders);
            Directory.Delete(At("one"));
            CollectionAssert.AreEqual(new[] { At("two") }, new RecentProjects(At("recent.txt")).Folders);
        }

        [Test]
        public void Unity_IsFoundWhereTheHubPutsItOrWhereItIsNamed()
        {
            var mac = "/Applications/Unity/Hub/Editor/6000.3.7f1/Unity.app/Contents/MacOS/Unity";
            var windows = @"C:\Program Files\Unity\Hub\Editor\6000.3.7f1\Editor\Unity.exe";

            Assert.AreEqual(mac, UnityInstall.Find("6000.3.7f1", false, null, path => path == mac));
            Assert.AreEqual(windows, UnityInstall.Find("6000.3.7f1", true, null, path => path == windows));
            Assert.AreEqual("/opt/Unity", UnityInstall.Find("6000.3.7f1", false, "/opt/Unity", path => true));
            Assert.IsNull(UnityInstall.Find("6000.3.7f1", false, null, path => false));
        }

        [Test]
        public void ABuild_RunsUnityWithoutAWindow()
        {
            var arguments = UnityBuild.Arguments("/games/My Game", BuildPlatform.Windows, "platformer", "/out/Game.exe", "/out/build.log");

            CollectionAssert.AreEqual(new[]
            {
                "-batchmode", "-quit", "-projectPath", "/games/My Game", "-buildTarget", "Win64",
                "-executeMethod", "Flint.Tools.StudioBuild.Build", "-flintPlatform", "Windows", "-flintScene", "platformer",
                "-flintOutput", "/out/Game.exe", "-logFile", "/out/build.log",
            }, arguments);
        }

        [Test]
        public void AFailedBuild_IsToldByItsErrors()
        {
            var log = "noise\nAssets/A.cs(1,2): error CS1002: ; expected\nAssets/A.cs(1,2): error CS1002: ; expected\n" +
                      "Flint build: the Unity module for iOS is not installed.\nmore noise\n";

            CollectionAssert.AreEqual(new[]
            {
                "Assets/A.cs(1,2): error CS1002: ; expected",
                "Flint build: the Unity module for iOS is not installed.",
            }, UnityBuild.Errors(log));
        }

        [Test]
        public void TheFileChooser_ListsFoldersAndTheFilesAsked()
        {
            Write("b/x.txt", "");
            Write("a/x.txt", "");
            Write("two.png", "");
            Write("one.PNG", "");
            Write("other.txt", "");
            Write(".hidden/x.txt", "");

            CollectionAssert.AreEqual(new[] { "a", "b" }, FileChooser.Folders(folder).Select(Path.GetFileName));
            CollectionAssert.AreEqual(new[] { "one.PNG", "two.png" }, FileChooser.Files(folder, ".png").Select(Path.GetFileName));
            Assert.IsEmpty(FileChooser.Files(folder, null), "choosing a folder shows no files");
            Assert.IsEmpty(FileChooser.Folders(At("missing")));
        }

        [Test]
        public void CompiledContent_IsReadFromAFolder()
        {
            Write("content/a.bytes", "abc");
            var provider = new FileAssetProvider(At("content"));

            using var found = provider.Load("a.bytes");
            using var missing = provider.Load("b.bytes");

            Assert.IsTrue(found.Succeeded);
            Assert.AreEqual(3, found.GetBytes().Length);
            Assert.IsTrue(missing.IsDone);
            StringAssert.Contains("b.bytes", missing.Error);
            Assert.Throws<ArgumentException>(() => provider.Load("../a.bytes"));
        }

        [Test]
        public void AColour_IsTypedAsItsHexadecimalText()
        {
            Assert.IsTrue(ColorInput.TryParse("#FF8000", out var opaque));
            Assert.AreEqual(new Color32(255, 128, 0, 255), (Color32)opaque);
            Assert.IsTrue(ColorInput.TryParse("00000080", out var half));
            Assert.AreEqual(new Color32(0, 0, 0, 128), (Color32)half);
            Assert.IsFalse(ColorInput.TryParse("#12345", out _));
            Assert.IsFalse(ColorInput.TryParse("orange", out _));
            Assert.AreEqual("#FF800080", ColorInput.Format(new Color32(255, 128, 0, 128), true));
        }

        [Test]
        public void AColourInput_TakesTypedTextAndKeepsTheOldColourForNonsense()
        {
            var window = Shown();
            var input = new ColorInput("Tint");
            window.rootVisualElement.Add(input);
            var changes = 0;
            input.RegisterValueChangedCallback(_ => changes++);
            var hex = input.Q<TextField>("hex");

            hex.value = "#00FF00";
            hex.value = "nonsense";

            Assert.AreEqual(new Color32(0, 255, 0, 255), (Color32)input.value);
            Assert.AreEqual(1, changes);
            Assert.AreEqual("#00FF00FF", hex.value);
            input.showAlpha = false;
            Assert.AreEqual("#00FF00", hex.value);
            input.showMixedValue = true;
            Assert.AreEqual("—", hex.value);
            input.showMixedValue = false;
            Assert.AreEqual("#00FF00", hex.value);
            window.Close();
        }

        [Test]
        public void TheFileChooser_WalksTheFoldersAndGivesWhatIsChosen()
        {
            Write("games/art/one.png", "");
            var window = Shown();
            string chosen = null;
            var files = new FileChooser(At("games"), ".png", path => chosen = path);
            window.rootVisualElement.Add(files);

            Click(files, "▸ art");
            Click(files, "one.png");
            Assert.AreEqual(At("games/art/one.png").Replace('/', Path.DirectorySeparatorChar), chosen);
            Click(files, "↑ Up");
            Assert.AreEqual(Path.GetFullPath(At("games")), Path.GetFullPath(files.Q<TextField>("path").value));

            var folders = new FileChooser(folder, null, path => chosen = path);
            window.rootVisualElement.Add(folders);
            folders.Q<TextField>("path").value = At("games");
            Click(folders, "Choose this folder");
            Assert.AreEqual(At("games"), chosen);
            window.Close();
        }

        [Test]
        public void BuildingTheApplication_PutsTheProjectsSettingsBack()
        {
            var named = NamedBuildTarget.Standalone;
            var before = (PlayerSettings.productName, PlayerSettings.defaultScreenWidth, PlayerSettings.runInBackground,
                PlayerSettings.GetScriptingBackend(named), PlayerSettings.GetManagedStrippingLevel(named));

            var restore = StudioAppBuild.Settings();
            var during = (PlayerSettings.productName, PlayerSettings.GetScriptingBackend(named), PlayerSettings.GetManagedStrippingLevel(named));
            restore();

            Assert.AreEqual(("Flint Studio", ScriptingImplementation.Mono2x, ManagedStrippingLevel.Disabled), during);
            Assert.AreEqual(before, (PlayerSettings.productName, PlayerSettings.defaultScreenWidth, PlayerSettings.runInBackground,
                PlayerSettings.GetScriptingBackend(named), PlayerSettings.GetManagedStrippingLevel(named)));
        }

        [Test]
        public void TheSceneOfTheApplication_CarriesEverythingItNeeds()
        {
            try
            {
                EditorSceneManager.OpenScene(StudioAppBuild.WriteScene());

                var setup = UnityEngine.Object.FindAnyObjectByType<StudioAppSetup>();
                Assert.IsNotNull(setup.panel.themeStyleSheet);
                Assert.IsNotNull(setup.studioStyle);
                Assert.IsNotNull(setup.appStyle);
                Assert.IsNotNull(setup.spriteMaterial.shader);
                Assert.IsNotNull(UnityEngine.Object.FindAnyObjectByType<AudioListener>());
            }
            finally
            {
                EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
                AssetDatabase.DeleteAsset(StudioAppBuild.Folder);
            }
        }

        [TestCase("MacOS", "Builds/macOS/Game.app", "OSXUniversal")]
        [TestCase("Windows", "Builds/Windows/Game.exe", "Win64")]
        [TestCase("Android", "Builds/Android/Game.aab", "Android")]
        [TestCase("IOS", "Builds/iOS", "iOS")]
        [TestCase("Web", "Builds/Web", "WebGL")]
        public void EveryPlatform_HasAPlaceAndAUnityTarget(string name, string output, string target)
        {
            var platform = (BuildPlatform)Enum.Parse(typeof(BuildPlatform), name);
            Assert.AreEqual(output, UnityBuild.Output(platform));
            var arguments = UnityBuild.Arguments("p", platform, "s", output, "log");
            Assert.AreEqual(target, arguments[Array.IndexOf(arguments, "-buildTarget") + 1]);
        }

        // Events reach only elements of a window, which needs a graphics device.
        private static Panel Shown()
        {
            if (SystemInfo.graphicsDeviceType == GraphicsDeviceType.Null)
                Assert.Ignore("Needs a graphics device; tools/test.sh playmode runs it with one.");
            var window = ScriptableObject.CreateInstance<Panel>();
            window.ShowUtility();
            return window;
        }

        private static void Click(VisualElement root, string text)
        {
            var button = root.Query<Button>().ToList().Single(b => b.text == text);
            using var submit = NavigationSubmitEvent.GetPooled();
            submit.target = button;
            button.SendEvent(submit);
        }

        private sealed class Panel : EditorWindow
        {
        }

        [TestCase(KeyCode.S, false, false, "Save")]
        [TestCase(KeyCode.Z, false, false, "Undo")]
        [TestCase(KeyCode.Z, true, false, "Redo")]
        [TestCase(KeyCode.Y, false, false, "Redo")]
        [TestCase(KeyCode.K, false, false, "Command palette")]
        [TestCase(KeyCode.P, false, true, "Play")]
        [TestCase(KeyCode.N, true, false, "Add entity")]
        [TestCase(KeyCode.D, false, false, "Duplicate")]
        [TestCase(KeyCode.A, false, false, "Select all entities")]
        [TestCase(KeyCode.Backspace, false, false, "Delete")]
        [TestCase(KeyCode.C, false, false, "Copy")]
        [TestCase(KeyCode.X, false, false, "Cut")]
        [TestCase(KeyCode.V, false, false, "Paste")]
        [TestCase(KeyCode.W, false, false, "Close scene")]
        [TestCase(KeyCode.S, false, true, "Save all")]
        [TestCase(KeyCode.F, true, false, "Distraction free")]
        [TestCase(KeyCode.Q, false, false, null)]
        public void Shortcuts_NameTheCommandsOfTheStudio(KeyCode key, bool shift, bool alt, string command)
        {
            Assert.AreEqual(command, StudioShortcuts.Command(key, true, shift, alt));
            Assert.IsNull(StudioShortcuts.Command(key, false, shift, alt));
        }
    }
}
