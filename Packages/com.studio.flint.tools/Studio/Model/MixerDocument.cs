using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using Flint.Core;

namespace Flint.Studio
{
    /// <summary>One bus of a mixer being edited.</summary>
    public struct MixerBus
    {
        /// <summary>The name; the first bus is always the master.</summary>
        public string Name;
        /// <summary>From 0 to 1.</summary>
        public float Volume;
        /// <summary>Whether it is silent.</summary>
        public bool Muted;
        /// <summary>Low pass cut-off in hertz, 0 for none.</summary>
        public float LowPass;
        /// <summary>The bus that turns this one down while it plays, or empty.</summary>
        public string DuckBy;
        /// <summary>The volume it is turned down to.</summary>
        public float DuckVolume;
        /// <summary>Seconds to turn down.</summary>
        public float Attack;
        /// <summary>Seconds to come back.</summary>
        public float Release;

        /// <summary>A bus as it starts out: loud, unfiltered and ducked by nothing.</summary>
        public static MixerBus Named(string name) =>
            new MixerBus { Name = name, Volume = 1, DuckBy = string.Empty, DuckVolume = 0.5f, Attack = 0.1f, Release = 0.5f };
    }

    /// <summary>The <c>mixer.json</c> of a source folder being edited. All changes can be undone.</summary>
    public sealed class MixerDocument : IEditedDocument
    {
        /// <summary>The name of the file.</summary>
        public const string FileName = "mixer.json";

        private sealed class State
        {
            public MixerBus[] Buses;
            public KeyValuePair<string, string>[] Sounds;
        }

        private readonly History<State> history;

        private MixerDocument(State state) => history = new History<State>(state, Write(state), () => Changed?.Invoke());

        /// <summary>The mixer of a source folder; only the master when it has no mixer file yet.</summary>
        public static MixerDocument Load(string folder)
        {
            var path = Path.Combine(folder, FileName);
            return new MixerDocument(File.Exists(path)
                ? Read(File.ReadAllText(path))
                : new State { Buses = new[] { MixerBus.Named(AudioMixer.Master) }, Sounds = new KeyValuePair<string, string>[0] });
        }

        /// <summary>Unsaved work against the text the file holds now.</summary>
        public static MixerDocument Restore(string folder, string unsaved, string saved)
        {
            var document = new MixerDocument(Read(unsaved));
            document.history.SetSaved(Write(Read(saved)));
            return document;
        }

        /// <summary>Raised after every change, undo and redo.</summary>
        public event Action Changed;

        /// <summary>The buses, the master first.</summary>
        public IReadOnlyList<MixerBus> Buses => history.State.Buses;
        /// <summary>Sound names and the buses they go through.</summary>
        public IReadOnlyList<KeyValuePair<string, string>> Sounds => history.State.Sounds;
        /// <inheritdoc />
        public bool IsDirty => history.IsDirty;
        /// <inheritdoc />
        public bool CanUndo => history.Depth > 0;
        /// <inheritdoc />
        public bool CanRedo => history.CanRedo;
        /// <inheritdoc />
        public string ToJson() => history.Text;
        /// <inheritdoc />
        public void Undo() => history.Undo();
        /// <inheritdoc />
        public void Redo() => history.Redo();

        /// <inheritdoc />
        public void Save(string path)
        {
            File.WriteAllText(path, history.Text);
            history.MarkSaved();
        }

        /// <summary>Adds a bus.</summary>
        public void Add(string name) => Apply("Add bus", Buses.Append(MixerBus.Named(name)).ToArray(), history.State.Sounds);

        /// <summary>Changes the bus at an index; what refers to a renamed bus follows it. The master keeps its name.</summary>
        public void Set(int index, MixerBus bus)
        {
            var old = Buses[index].Name;
            if (index == 0 && bus.Name != old) throw new FlintAssetException("The master keeps its name.");
            var buses = Buses.ToArray();
            buses[index] = bus;
            var sounds = history.State.Sounds;
            if (bus.Name != old)
            {
                for (var i = 0; i < buses.Length; i++)
                    if (buses[i].DuckBy == old) buses[i].DuckBy = bus.Name;
                sounds = sounds.Select(s => s.Value == old ? new KeyValuePair<string, string>(s.Key, bus.Name) : s).ToArray();
            }

            Apply("Change bus", buses, sounds);
        }

        /// <summary>Removes the bus at an index: its sounds go back to the master and nothing is ducked by it any more.</summary>
        public void Remove(int index)
        {
            if (index == 0) throw new FlintAssetException("The master stays.");
            var name = Buses[index].Name;
            var buses = Buses.Where((_, i) => i != index).ToArray();
            for (var i = 0; i < buses.Length; i++)
                if (buses[i].DuckBy == name) buses[i].DuckBy = string.Empty;
            Apply("Remove bus", buses, history.State.Sounds.Where(s => s.Value != name).ToArray());
        }

        /// <summary>Sends a sound through a bus.</summary>
        public void Assign(string sound, string bus)
        {
            if (string.IsNullOrEmpty(sound)) throw new FlintAssetException("A sound needs a name.");
            var sounds = Sounds.ToList();
            var at = sounds.FindIndex(s => s.Key == sound);
            var entry = new KeyValuePair<string, string>(sound, bus);
            if (at < 0) sounds.Add(entry);
            else sounds[at] = entry;
            Apply("Assign sound", history.State.Buses, sounds.ToArray());
        }

        /// <summary>Takes a sound out of the file; it plays through the master.</summary>
        public void Unassign(string sound) =>
            Apply("Remove sound", history.State.Buses, Sounds.Where(s => s.Key != sound).ToArray());

        private void Apply(string name, MixerBus[] buses, KeyValuePair<string, string>[] sounds)
        {
            var next = new State { Buses = buses, Sounds = sounds };
            var text = Write(next);
            if (text == history.Text) return;
            // The reader of the file decides what a mixer may hold.
            MixerJson.Parse(text);
            history.Apply(name, next, text);
        }

        private static State Read(string text)
        {
            var asset = MixerJson.Parse(text);
            return new State
            {
                Buses = asset.Buses.Select(bus =>
                {
                    var result = MixerBus.Named(bus.Name);
                    result.Volume = bus.Volume;
                    result.Muted = bus.Muted;
                    result.LowPass = bus.LowPass;
                    if (bus.DuckBy < 0) return result;
                    result.DuckBy = asset.Buses[bus.DuckBy].Name;
                    result.DuckVolume = bus.DuckVolume;
                    result.Attack = bus.Attack;
                    result.Release = bus.Release;
                    return result;
                }).ToArray(),
                Sounds = asset.Sounds.Select(s => new KeyValuePair<string, string>(s.Key, asset.Buses[s.Value].Name)).ToArray(),
            };
        }

        private static string Write(State state)
        {
            var text = new StringBuilder("{\n  \"format\": \"flint.mixer\",\n  \"version\": 1,\n  \"buses\": [");
            for (var i = 0; i < state.Buses.Length; i++)
            {
                var bus = state.Buses[i];
                text.Append(i == 0 ? "\n    {\"name\": " : ",\n    {\"name\": ");
                SceneValue.Quote(text, bus.Name);
                if (bus.Volume != 1) text.Append(", \"volume\": ").Append(SceneValue.Number(bus.Volume));
                if (bus.Muted) text.Append(", \"muted\": true");
                if (bus.LowPass != 0) text.Append(", \"lowPass\": ").Append(SceneValue.Number(bus.LowPass));
                if (!string.IsNullOrEmpty(bus.DuckBy))
                {
                    text.Append(", \"duck\": {\"by\": ");
                    SceneValue.Quote(text, bus.DuckBy);
                    text.Append(", \"volume\": ").Append(SceneValue.Number(bus.DuckVolume))
                        .Append(", \"attack\": ").Append(SceneValue.Number(bus.Attack))
                        .Append(", \"release\": ").Append(SceneValue.Number(bus.Release)).Append('}');
                }

                text.Append('}');
            }

            text.Append("\n  ],\n  \"sounds\": {");
            for (var i = 0; i < state.Sounds.Length; i++)
            {
                text.Append(i == 0 ? "\n    " : ",\n    ");
                SceneValue.Quote(text, state.Sounds[i].Key);
                text.Append(": ");
                SceneValue.Quote(text, state.Sounds[i].Value);
            }

            return text.Append(state.Sounds.Length == 0 ? "}\n}\n" : "\n  }\n}\n").ToString();
        }
    }
}
