using System;
using System.Collections;
using System.IO;
using System.Linq;
using NUnit.Framework;
using UnityEditor;
using UnityEditor.UIElements;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.TestTools;
using UnityEngine.UIElements;

using Object = UnityEngine.Object;

namespace Flint.Studio.Tests
{
    public sealed class StartScreenTests
    {
        private sealed class Blank : EditorWindow { }

        private string folder;
        private EditorWindow window;

        [SetUp]
        public void SetUp()
        {
            folder = Path.Combine(Path.GetTempPath(), "flint-start-" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(folder);
        }

        [TearDown]
        public void TearDown()
        {
            if (window != null) window.Close();
            window = null;
            Directory.Delete(folder, true);
        }

        private string Project(string name, string template = null)
        {
            var sdk = Path.Combine(folder, "sdk");
            foreach (var package in StudioProject.Packages)
            {
                Directory.CreateDirectory(Path.Combine(sdk, package));
                File.WriteAllText(Path.Combine(sdk, package, "package.json"), "{}");
            }

            var project = Path.Combine(folder, name);
            if (template == null) StudioProject.Create(project, "6000.3.7f1", sdk);
            else StudioProject.Create(project, "6000.3.7f1", sdk, template);
            return project;
        }

        [Test]
        public void AFolderOfTheUser_IsShownFromTheHomeSign()
        {
            Assert.AreEqual("~/games/A", StudioProject.ShortPath("/home/me/games/A", "/home/me"));
            Assert.AreEqual("~", StudioProject.ShortPath("/home/me", "/home/me"));
            Assert.AreEqual("/home/mego/A", StudioProject.ShortPath("/home/mego/A", "/home/me"));
            Assert.AreEqual("/srv/A", StudioProject.ShortPath("/srv/A", string.Empty));
        }

        [Test]
        public void ANewProject_StartsWithTheSceneOfTheChosenTemplate()
        {
            var project = Project("Deck", "cards");

            var scenes = Directory.GetFiles(Path.Combine(project, "Assets/Game/Source"), "*.scene.json").Select(Path.GetFileName);

            CollectionAssert.AreEqual(new[] { "cards.scene.json" }, scenes.ToArray());
        }

        [Test]
        public void ARecentProject_CanBeForgottenWithoutTouchingItsFolder()
        {
            var recent = new RecentProjects(Path.Combine(folder, "recent.txt"));
            var first = Project("First");
            var second = Project("Second");
            recent.Add(first);
            recent.Add(second);

            recent.Remove(first);

            CollectionAssert.AreEqual(new[] { second }, recent.Folders.ToArray());
            Assert.IsTrue(StudioProject.IsProject(first));
        }

        [UnityTest]
        public IEnumerator TheStartScreen_HasACardForEveryProject_ThatIsFoundOpenedAndForgotten()
        {
            if (SystemInfo.graphicsDeviceType == GraphicsDeviceType.Null)
                Assert.Ignore("Needs a graphics device; tools/test.sh playmode runs it with one.");
            var recent = new RecentProjects(Path.Combine(folder, "recent.txt"));
            var first = Project("First");
            var second = Project("Second");
            recent.Add(first);
            recent.Add(second);
            var screen = new StartScreen(recent, folder);
            string opened = null;
            screen.Chosen += chosen => opened = chosen;
            window = ScriptableObject.CreateInstance<Blank>();
            window.position = new Rect(10, 10, 800, 600);
            window.Show();
            window.rootVisualElement.Add(screen);
            for (var i = 0; i < 4; i++) yield return null;

            var cards = screen.Query(className: "project-card").ToList();
            Assert.AreEqual(2, cards.Count);
            Assert.AreEqual("Second", cards[0].Q<Label>(className: "project-name").text);
            Assert.AreEqual("~/Second", cards[0].Q<Label>(className: "project-path").text);
            StringAssert.StartsWith("Unity 6000.3.7f1 · edited " + DateTime.Now.Year, cards[0].Q<Label>(className: "project-about").text);

            screen.Q<ToolbarSearchField>().value = "fir";
            Assert.AreEqual("First", screen.Query(className: "project-card").ToList().Single().Q<Label>(className: "project-name").text);
            screen.Q<ToolbarSearchField>().value = string.Empty;

            Click(screen.Query(className: "project-card").ToList()[0].Q<Button>(className: "project-open"));
            Assert.AreEqual(second, opened);

            Click(screen.Query(className: "project-card").ToList()[0].Q<Button>(className: "project-forget"));
            Assert.AreEqual(1, screen.Query(className: "project-card").ToList().Count);
            CollectionAssert.AreEqual(new[] { first }, recent.Folders.ToArray());
        }

        [Test]
        public void TheNewProjectForm_OffersEveryTemplateAndSaysWhatItHolds()
        {
            var form = new NewProjectForm();
            var templates = form.Q<DropdownField>("template");

            CollectionAssert.AreEqual(SceneTemplates.All.Select(t => t.Title).ToArray(), templates.choices);
            Assert.AreEqual("platformer", form.Template);
            Assert.AreEqual("My Game", form.ProjectName);

            templates.value = "Card table";

            Assert.AreEqual("cards", form.Template);
        }

        private static void Click(Button button)
        {
            using var submit = NavigationSubmitEvent.GetPooled();
            submit.target = button;
            button.SendEvent(submit);
        }
    }
}
