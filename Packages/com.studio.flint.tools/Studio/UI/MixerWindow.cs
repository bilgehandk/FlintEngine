using System.Collections.Generic;
using System.Linq;
using Flint.Core;
#if UNITY_EDITOR
using UnityEditor;
using UnityEditor.ShortcutManagement;
using UnityEditor.UIElements;
#endif
using UnityEngine;
using UnityEngine.UIElements;

namespace Flint.Studio
{
    /// <summary>
    /// Edits the game's mixer (<c>mixer.json</c>, menu <c>Flint → Mixer</c>): buses with volume, mute, low pass filter
    /// and ducking, and which sound goes through which bus.
    /// </summary>
    public sealed class MixerWindow : DocumentWindow<MixerDocument>
    {
        private const string Nothing = "(nothing)";

        private ScrollView list;

        /// <summary>Opens or focuses the window.</summary>
#if UNITY_EDITOR
        [MenuItem("Flint/Mixer")]
#endif
        public static MixerWindow Open()
        {
            var window = GetWindow<MixerWindow>();
            window.titleContent = new GUIContent("Flint Mixer");
            window.minSize = new Vector2(520, 320);
            return window;
        }

        private protected override string Suffix => MixerDocument.FileName;
        private protected override string NewName => string.Empty;
        // A source folder has one mixer.
        private protected override string FileToCreate() => folder + "/" + MixerDocument.FileName;
        private protected override MixerDocument CreateEmpty() => MixerDocument.Load(folder);
        private protected override MixerDocument OpenDocument(string file) => MixerDocument.Load(folder);
        private protected override MixerDocument RestoreDocument(string unsavedText, string savedText) =>
            MixerDocument.Restore(folder, unsavedText, savedText);

        private protected override void BuildBody(VisualElement root, VisualElement toolbar)
        {
            list = new ScrollView();
            list.style.flexGrow = 1;
            root.Add(list);
        }

        private protected override void ShowDocument()
        {
            list.Clear();
            if (Document == null) return;
            var names = Document.Buses.Select(bus => bus.Name).ToList();
            list.Add(Heading("Buses", "Every bus plays through the master. Music plays through the bus called “music”."));
            for (var i = 0; i < Document.Buses.Count; i++) list.Add(BusRow(i, names));
            list.Add(AddRow("bus", "Add bus", text => Document.Add(text)));
            list.Add(Heading("Sounds", "A sound that is not listed plays through the master. Add a file from your computer, or type the name of a clip that is already in the project."));
            for (var i = 0; i < Document.Sounds.Count; i++) list.Add(SoundRow(i, names));
            list.Add(AddRow("sound", "Add sound",
                text => Document.Assign(text, names.Count > 1 ? names[1] : AudioMixer.Master)));
            var files = Line();
            files.Add(new Button(() => StudioShell.PickSound(file => ImportFile(file, false))) { name = "sound-file", text = "Add sound from file…" });
            files.Add(new Button(() => StudioShell.PickSound(file => ImportFile(file, true))) { name = "music-file", text = "Add music from file…" });
            list.Add(files);
        }

        private VisualElement BusRow(int index, List<string> names)
        {
            var bus = Document.Buses[index];
            var row = Line();
            var name = Field(row, new TextField { name = "bus-name-" + index, isDelayed = true }, 110);
            name.SetValueWithoutNotify(bus.Name);
            name.SetEnabled(index > 0);
            name.RegisterValueChangedCallback(e => Change(index, (ref MixerBus b) => b.Name = e.newValue));
            Number(row, "volume", index, bus.Volume, (ref MixerBus b, float v) => b.Volume = v);
            var muted = Field(row, new Toggle("mute") { name = "bus-muted-" + index }, 70);
            muted.SetValueWithoutNotify(bus.Muted);
            muted.RegisterValueChangedCallback(e => Change(index, (ref MixerBus b) => b.Muted = e.newValue));
            Number(row, "lowpass", index, bus.LowPass, (ref MixerBus b, float v) => b.LowPass = v, "low pass Hz");
            if (index > 0)
            {
                var choices = new List<string> { Nothing };
                choices.AddRange(names.Where(n => n != bus.Name));
                var duck = Field(row, new DropdownField("ducked by") { name = "bus-duck-" + index, choices = choices }, 190);
                duck.SetValueWithoutNotify(string.IsNullOrEmpty(bus.DuckBy) ? Nothing : bus.DuckBy);
                duck.RegisterValueChangedCallback(e =>
                    Change(index, (ref MixerBus b) => b.DuckBy = e.newValue == Nothing ? string.Empty : e.newValue));
                if (!string.IsNullOrEmpty(bus.DuckBy))
                {
                    Number(row, "duckvolume", index, bus.DuckVolume, (ref MixerBus b, float v) => b.DuckVolume = v, "to");
                    Number(row, "attack", index, bus.Attack, (ref MixerBus b, float v) => b.Attack = v);
                    Number(row, "release", index, bus.Release, (ref MixerBus b, float v) => b.Release = v);
                }
            }

            var remove = new Button(() => Attempt(() => Document.Remove(index))) { name = "bus-remove-" + index, text = "Remove" };
            remove.SetEnabled(index > 0);
            row.Add(remove);
            return row;
        }

        private VisualElement SoundRow(int index, List<string> names)
        {
            var sound = Document.Sounds[index];
            var row = Line();
            Field(row, new Label(sound.Key), 180);
            var bus = Field(row, new DropdownField { name = "sound-bus-" + index, choices = names }, 150);
            bus.SetValueWithoutNotify(sound.Value);
            bus.RegisterValueChangedCallback(e => Attempt(() => Document.Assign(sound.Key, e.newValue)));
            row.Add(new Button(() => Attempt(() => Document.Unassign(sound.Key))) { name = "sound-remove-" + index, text = "Remove" });
            return row;
        }

        // The file goes into the game's audio folder and the mixer file of the folder; the window shows the new mixer.
        internal void ImportFile(string file, bool music) => Attempt(() =>
        {
            if (Document.IsDirty) Save();
            var name = AudioImport.Import(folder, file, music);
            StudioShell.FilesAdded();
            Reopen(folder + "/" + MixerDocument.FileName);
            Report($"Added {(music ? "music" : "sound")} “{name}”.");
        });

        private VisualElement AddRow(string kind, string label, System.Action<string> add)
        {
            var row = Line();
            var text = Field(row, new TextField { name = kind + "-new" }, 180);
            row.Add(new Button(() => Attempt(() => add(text.value))) { name = kind + "-add", text = label });
            return row;
        }

        private delegate void BusEdit(ref MixerBus bus);
        private delegate void NumberEdit(ref MixerBus bus, float value);

        private void Change(int index, BusEdit edit) => Attempt(() =>
        {
            var bus = Document.Buses[index];
            edit(ref bus);
            Document.Set(index, bus);
        });

        private void Number(VisualElement row, string key, int index, float value, NumberEdit edit, string label = null)
        {
            var field = Field(row, new FloatField(label ?? key) { name = $"bus-{key}-{index}", isDelayed = true }, 130);
            field.labelElement.style.minWidth = 0;
            field.SetValueWithoutNotify(value);
            field.RegisterValueChangedCallback(e => Change(index, (ref MixerBus bus) => edit(ref bus, e.newValue)));
        }

        private static VisualElement Heading(string title, string hint)
        {
            var box = new VisualElement();
            var name = new Label(title);
            name.AddToClassList("section-title");
            name.style.marginLeft = name.style.marginTop = 10;
            var about = new Label(hint);
            about.AddToClassList("section-hint");
            about.style.marginLeft = 10;
            box.Add(name);
            box.Add(about);
            return box;
        }

        private static VisualElement Line()
        {
            var row = new VisualElement();
            row.AddToClassList("toolbar");
            row.AddToClassList("card-row");
            row.style.flexWrap = Wrap.Wrap;
            row.style.height = StyleKeyword.Auto;
            return row;
        }

        private static T Field<T>(VisualElement row, T field, float width) where T : VisualElement
        {
            field.style.width = width;
            row.Add(field);
            return field;
        }

#if UNITY_EDITOR
        [Shortcut("Flint Mixer/Save", typeof(MixerWindow), KeyCode.S, ShortcutModifiers.Action)]
        private static void SaveShortcut(ShortcutArguments a) => ((MixerWindow)a.context).Save();
        [Shortcut("Flint Mixer/Undo", typeof(MixerWindow), KeyCode.Z, ShortcutModifiers.Action)]
        private static void UndoShortcut(ShortcutArguments a) => ((MixerWindow)a.context).Undo();
        [Shortcut("Flint Mixer/Redo", typeof(MixerWindow), KeyCode.Z, ShortcutModifiers.Action | ShortcutModifiers.Shift)]
        private static void RedoShortcut(ShortcutArguments a) => ((MixerWindow)a.context).Redo();
#endif
    }
}
