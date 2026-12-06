using System.Collections;
using System.IO;
using System.Linq;
using System.Reflection;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.TestTools;
using UnityEngine.UIElements;

namespace Flint.Studio.Tests
{
    // The mixer and input map windows, driven like a user would. Needs a graphics device.
    public sealed class AudioInputWindowTests
    {
        private const string Folder = "Temp/FlintAudioInputWindows";

        private EditorWindow window;

        private IEnumerator Open<T>() where T : EditorWindow
        {
            if (SystemInfo.graphicsDeviceType == GraphicsDeviceType.Null)
                Assert.Ignore("Needs a graphics device; tools/test.sh playmode runs it with one.");
            Clean();
            Directory.CreateDirectory(Folder);
            window = ScriptableObject.CreateInstance<T>();
            typeof(T).BaseType.GetField("folder", BindingFlags.NonPublic | BindingFlags.Instance).SetValue(window, Folder);
            window.position = new Rect(10, 10, 900, 600);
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

        private void Click(string name)
        {
            var button = Root.Q<Button>(name);
            Assert.IsNotNull(button, name);
            using var submit = NavigationSubmitEvent.GetPooled();
            submit.target = button;
            button.SendEvent(submit);
        }

        private void Type(string field, string value) => Root.Q<TextField>(field).value = value;

        private string Status => Root.Q<Label>(className: "status").text;

        [UnityTest]
        public IEnumerator Mixer_BusesAndSoundsAreEditedAndSaved()
        {
            yield return Open<MixerWindow>();
            var mixer = (MixerWindow)window;
            mixer.New();
            yield return null;
            Assert.IsFalse(Root.Q<Button>("bus-remove-0").enabledSelf, "the master stays");

            Type("bus-new", "music");
            Click("bus-add");
            Type("bus-new", "voice");
            Click("bus-add");
            yield return null;
            Root.Q<FloatField>("bus-volume-1").value = 0.5f;
            Root.Q<Toggle>("bus-muted-2").value = true;
            Root.Q<FloatField>("bus-lowpass-2").value = 900;
            Root.Q<DropdownField>("bus-duck-1").value = "voice";
            Root.Q<FloatField>("bus-duckvolume-1").value = 0.25f;
            Root.Q<FloatField>("bus-attack-1").value = 0.2f;
            Root.Q<FloatField>("bus-release-1").value = 0.4f;
            Type("bus-name-2", "speech");
            Type("sound-new", "hello");
            Click("sound-add");
            yield return null;
            Root.Q<DropdownField>("sound-bus-0").value = "speech";

            var music = mixer.Document.Buses[1];
            Assert.AreEqual(("speech", 0.5f, 0.25f, 0.2f, 0.4f), (music.DuckBy, music.Volume, music.DuckVolume, music.Attack, music.Release));
            Assert.IsTrue(mixer.Document.Buses[2].Muted);
            Assert.AreEqual(900, mixer.Document.Buses[2].LowPass);
            Assert.AreEqual("speech", mixer.Document.Sounds.Single().Value);
            Root.Q<FloatField>("bus-volume-1").value = 3;
            StringAssert.Contains("volume", Status);
            Assert.AreEqual(0.5f, Root.Q<FloatField>("bus-volume-1").value, "refused, so it shows what there is");
            Root.Q<DropdownField>("bus-duck-1").value = "(nothing)";
            Assert.AreEqual("", mixer.Document.Buses[1].DuckBy);
            Click("sound-remove-0");
            Click("bus-remove-2");
            window.SaveChanges();

            Assert.AreEqual(2, MixerDocument.Load(Folder).Buses.Count);
            Assert.IsFalse(window.hasUnsavedChanges);
        }

        private void Press(KeyCode key)
        {
            using var down = KeyDownEvent.GetPooled('\0', key, EventModifiers.None);
            down.target = Root;
            Root.SendEvent(down);
        }

        [UnityTest]
        public IEnumerator InputMap_ActionsGetKeysByPressingOrTyping()
        {
            yield return Open<InputMapWindow>();
            var input = (InputMapWindow)window;
            input.New();
            yield return null;

            Type("action-new", "jump");
            Click("action-add");
            yield return null;
            Press(KeyCode.F);
            Assert.AreEqual(0, input.Document.Actions[0].Keys.Count, "nothing listens yet");
            Click("action-listen-0");
            yield return null;
            Press(KeyCode.Space);
            yield return null;
            Press(KeyCode.G);
            Type("action-key-0", "JoystickButton0");
            Click("action-addkey-0");
            yield return null;
            Type("action-key-0", "Spcae");
            Click("action-addkey-0");

            CollectionAssert.AreEqual(new[] { "Space", "JoystickButton0" }, input.Document.Actions[0].Keys);
            StringAssert.Contains("Spcae", Status);
            Click("action-0-key-0");
            yield return null;
            Type("action-name-0", "leap");
            yield return null;
            Click("action-listen-0");
            Click("action-listen-0");
            yield return null;
            Press(KeyCode.H);
            CollectionAssert.AreEqual(new[] { "JoystickButton0" }, input.Document.Actions[0].Keys, "pressing the button again gives up");
            window.SaveChanges();
            Assert.AreEqual("leap", InputDocument.Load(Folder).Actions.Single().Name);
            Click("action-remove-0");
            Assert.AreEqual(0, input.Document.Actions.Count);
        }
    }
}
