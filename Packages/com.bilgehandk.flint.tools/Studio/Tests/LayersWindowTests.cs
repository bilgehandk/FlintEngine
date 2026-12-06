using System.Collections;
using System.IO;
using System.Linq;
using System.Reflection;
using Flint.Core;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.TestTools;
using UnityEngine.UIElements;

namespace Flint.Studio.Tests
{
    // The sorting layer window and the inspector's layer row, driven like a user would. Needs a graphics device.
    public sealed class LayersWindowTests
    {
        private const string Folder = "Temp/FlintLayers";

        private LayersWindow window;

        private IEnumerator Open()
        {
            if (SystemInfo.graphicsDeviceType == GraphicsDeviceType.Null)
                Assert.Ignore("Needs a graphics device; tools/test.sh playmode runs it with one.");
            Clean();
            Directory.CreateDirectory(Folder);
            window = ScriptableObject.CreateInstance<LayersWindow>();
            typeof(LayersWindow).BaseType.GetField("folder", BindingFlags.NonPublic | BindingFlags.Instance).SetValue(window, Folder);
            window.position = new Rect(10, 10, 700, 500);
            window.Show();
            for (var i = 0; i < 5; i++) yield return null;
        }

        [TearDown]
        public void TearDown()
        {
            if (window != null)
            {
                window.DiscardChanges();
                window.Close();
                window = null;
            }

            Clean();
        }

        private static void Clean()
        {
            if (Directory.Exists(Folder)) Directory.Delete(Folder, true);
        }

        private VisualElement Root => window.rootVisualElement;

        private static void Click(VisualElement root, string name)
        {
            var button = root.Q<Button>(name);
            Assert.IsNotNull(button, name);
            using var submit = NavigationSubmitEvent.GetPooled();
            submit.target = button;
            button.SendEvent(submit);
        }

        private void Add(string name)
        {
            Root.Q<TextField>("layer-new").value = name;
            Click(Root, "layer-add");
        }

        [UnityTest]
        public IEnumerator Layers_AreAddedRenamedNumberedRemovedAndSaved()
        {
            yield return Open();
            Assert.IsNull(window.Document, "no file yet");
            window.New();
            yield return null;

            Add("Back");
            Add("Front");
            yield return null;

            Assert.AreEqual(10, window.Document.Items[1].Value - window.Document.Items[0].Value, "new layers go on top");
            Root.Q<TextField>("layer-name-0").value = "Ground";
            Root.Q<IntegerField>("layer-value-0").value = -5;
            Assert.AreEqual("Ground", window.Document.Items[0].Name);
            Root.Q<TextField>("layer-name-0").value = "Front";
            StringAssert.Contains("twice", Root.Q<Label>(className: "status").text);
            Assert.AreEqual("Ground", Root.Q<TextField>("layer-name-0").value, "refused, so it shows what there is");
            Root.Q<IntegerField>("layer-value-0").value = 100000;
            Assert.AreEqual(short.MaxValue, window.Document.Items[0].Value);
            Click(Root, "layer-remove-1");
            window.SaveChanges();

            var saved = SortingLayers.In(Folder).Items.Single();
            Assert.AreEqual("Ground", saved.Name);
            Assert.IsFalse(window.hasUnsavedChanges);
            window.New();
            Assert.AreEqual(1, window.Document.Items.Count, "there is one layer file, and New does not empty it");
        }

        [UnityTest]
        public IEnumerator TheInspector_ChoosesALayerByName_AndAnOrderInIt()
        {
            yield return Open();
            File.WriteAllText(Folder + "/layers.json", @"{ ""format"": ""flint.layers"", ""version"": 1, ""layers"": [
              { ""name"": ""Back"", ""value"": -10 }, { ""name"": ""Front"", ""value"": 5 } ] }");
            File.WriteAllText(Folder + "/level.scene.json", @"{ ""format"": ""flint.scene"", ""version"": 1, ""entities"": [
              { ""name"": ""a"", ""components"": { ""flint.position"": {}, ""flint.sprite"": { ""Layer"": 3 } } } ] }");
            var session = StudioSession.Open(Folder + "/level.scene.json", ComponentSchema.CreateStandard());
            var inspector = new InspectorPanel(() => new string[0], action => action());
            Root.Add(inspector);
            var id = session.Document.Entities[0].Id;
            session.Select(id);
            inspector.Show(session);
            yield return null;
            var choice = inspector.Q<DropdownField>("layer-name");
            CollectionAssert.AreEqual(new[] { "(number)", "Back", "Front" }, choice.choices);
            Assert.AreEqual("(number)", choice.value);
            Assert.AreEqual(3, inspector.Q<IntegerField>("layer-order").value);

            choice.value = "Front";
            Assert.AreEqual("Front", session.Document.Get(id, "flint.sprite", "Layer").AsText());
            inspector.Refresh();
            inspector.Q<IntegerField>("layer-order").value = 2;
            Assert.AreEqual("Front+2", session.Document.Get(id, "flint.sprite", "Layer").AsText());
            inspector.Refresh();
            inspector.Q<DropdownField>("layer-name").value = "(number)";

            Assert.AreEqual(7, session.Document.Get(id, "flint.sprite", "Layer").AsNumber(), "the same place in the order");
            inspector.Refresh();
            inspector.Q<IntegerField>("layer-order").value = -4;
            Assert.AreEqual(-4, session.Document.Get(id, "flint.sprite", "Layer").AsNumber());
        }
    }
}
