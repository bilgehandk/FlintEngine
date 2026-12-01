using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using Flint.Core;
using Unity.Mathematics;

namespace Flint.Studio
{
    /// <summary>
    /// An effect file (<c>*.fx.json</c>) being edited. A change is accepted only when the content compiler accepts the
    /// file it gives.
    /// </summary>
    public sealed class EffectDocument : IEditedDocument
    {
        private readonly History<NamedEffect[]> history;

        private EffectDocument(NamedEffect[] effects)
        {
            history = new History<NamedEffect[]>(effects, Write(effects), () => Changed?.Invoke());
        }

        /// <inheritdoc />
        public event Action Changed;

        /// <summary>The effects in file order.</summary>
        public IReadOnlyList<NamedEffect> Effects => history.State;
        /// <inheritdoc />
        public bool IsDirty => history.IsDirty;
        /// <inheritdoc />
        public bool CanUndo => history.Depth > 0;
        /// <inheritdoc />
        public bool CanRedo => history.CanRedo;

        /// <summary>A file without effects.</summary>
        public static EffectDocument Empty() => new EffectDocument(Array.Empty<NamedEffect>());

        /// <summary>Reads the text of an effect file.</summary>
        public static EffectDocument Parse(string json) => new EffectDocument(EffectJson.Parse(json).Effects.ToArray());

        /// <summary>Reads an effect file.</summary>
        public static EffectDocument Open(string path) => Parse(File.ReadAllText(path));

        /// <summary>Unsaved work against the text its file holds now.</summary>
        public static EffectDocument Restore(string unsaved, string saved)
        {
            var document = Parse(unsaved);
            document.history.SetSaved(Write(EffectJson.Parse(saved).Effects.ToArray()));
            return document;
        }

        /// <summary>The effect of this name, or null.</summary>
        public NamedEffect? Find(string name)
        {
            foreach (var effect in history.State)
                if (effect.Name == name) return effect;
            return null;
        }

        /// <summary>
        /// Adds an effect that shows <paramref name="sprite"/>, from a preset or with the default settings, and returns
        /// its name.
        /// </summary>
        public string Add(string sprite, EffectPreset preset = null)
        {
            var stem = preset?.Id ?? "effect";
            var name = stem;
            for (var i = 2; Find(name) != null; i++) name = stem + "-" + i;
            var effect = new NamedEffect(name, sprite ?? string.Empty, preset?.Effect ?? EffectJson.Defaults);
            Apply("Add " + stem, history.State.Append(effect).ToArray());
            return name;
        }

        /// <summary>Removes an effect.</summary>
        public void Remove(string name)
        {
            var at = Require(name);
            Apply("Remove " + name, history.State.Where((_, i) => i != at).ToArray());
        }

        /// <summary>Replaces an effect by what <paramref name="edit"/> makes of it; renaming is allowed.</summary>
        public void Change(string name, Func<NamedEffect, NamedEffect> edit)
        {
            if (edit == null) throw new ArgumentNullException(nameof(edit));
            var at = Require(name);
            var effects = history.State.ToArray();
            effects[at] = edit(effects[at]);
            Apply("Change " + name, effects);
        }

        /// <summary>
        /// Missing sprites, and names that another file also uses, which one pool cannot hold together.
        /// </summary>
        public IReadOnlyList<string> Problems(Func<string, bool> spriteExists, IReadOnlyCollection<string> otherNames)
        {
            if (spriteExists == null) throw new ArgumentNullException(nameof(spriteExists));
            if (otherNames == null) throw new ArgumentNullException(nameof(otherNames));
            var problems = new List<string>();
            foreach (var effect in history.State)
            {
                if (!spriteExists(effect.Sprite)) problems.Add($"{effect.Name} uses the missing sprite '{effect.Sprite}'.");
                if (otherNames.Contains(effect.Name)) problems.Add($"{effect.Name} is also an effect of another file.");
            }

            return problems;
        }

        /// <inheritdoc />
        public void Undo() => history.Undo();

        /// <inheritdoc />
        public void Redo() => history.Redo();

        /// <inheritdoc />
        public string ToJson() => history.Text;

        /// <inheritdoc />
        public void Save(string path)
        {
            File.WriteAllText(path, ToJson());
            history.MarkSaved();
        }

        private int Require(string name)
        {
            for (var i = 0; i < history.State.Length; i++)
                if (history.State[i].Name == name) return i;
            throw new FlintAssetException($"There is no effect '{name}'.");
        }

        private void Apply(string step, NamedEffect[] effects)
        {
            try
            {
                // The asset is the judge of what a valid file is.
                new EffectAsset(effects);
            }
            catch (ArgumentException exception)
            {
                throw new FlintAssetException(exception.Message, exception);
            }

            var text = Write(effects);
            if (text != history.Text) history.Apply(step, effects, text);
        }

        // Degrees of a stored radian value, without the noise of converting back and forth.
        private static float2 Degrees(float2 radians) => (float2)(math.round((double2)math.degrees(radians) * 1000) / 1000);

        // One effect per line, with only what differs from the defaults.
        private static string Write(NamedEffect[] effects)
        {
            var defaults = EffectJson.Defaults;
            var json = new StringBuilder("{\"format\": \"flint.effects\", \"version\": 1, \"effects\": [");
            for (var i = 0; i < effects.Length; i++)
            {
                var named = effects[i];
                var effect = named.Effect;
                json.Append(i == 0 ? "\n  {\"name\": " : ",\n  {\"name\": ");
                SceneValue.Quote(json, named.Name);
                json.Append(", \"sprite\": ");
                SceneValue.Quote(json, named.Sprite);

                void Member(string key, SceneValue value)
                {
                    json.Append(", ");
                    SceneValue.Quote(json, key);
                    json.Append(": ");
                    value.Write(json);
                }

                // A range with equal ends is written as one number.
                void Range(string key, float2 value, float2 standard)
                {
                    if (math.all(value == standard)) return;
                    Member(key, value.x == value.y ? SceneValue.Number(value.x) : SceneValue.Vector(value.x, value.y));
                }

                void Pair(string key, float2 value, float2 standard)
                {
                    if (math.any(value != standard)) Member(key, SceneValue.Vector(value.x, value.y));
                }

                void Single(string key, float value, float standard)
                {
                    if (value != standard) Member(key, SceneValue.Number(value));
                }

                Single("burst", effect.Burst, defaults.Burst);
                Single("rate", effect.Rate, defaults.Rate);
                Range("lifetime", effect.Lifetime, defaults.Lifetime);
                Range("speed", effect.Speed, defaults.Speed);
                Range("angle", Degrees(effect.Angle), Degrees(defaults.Angle));
                Pair("gravity", effect.Gravity, defaults.Gravity);
                Single("drag", effect.Drag, defaults.Drag);
                Pair("size", effect.Size, defaults.Size);
                Range("spin", Degrees(effect.Spin), Degrees(defaults.Spin));
                if (effect.ColorStart != defaults.ColorStart) Member("colorStart", SceneValue.Text(UiDocument.Hex(effect.ColorStart)));
                if (effect.ColorEnd != defaults.ColorEnd) Member("colorEnd", SceneValue.Text(UiDocument.Hex(effect.ColorEnd)));
                Single("layer", effect.Layer, defaults.Layer);
                Single("radius", effect.Radius, defaults.Radius);
                json.Append('}');
            }

            return json.Append(effects.Length == 0 ? "]}\n" : "\n]}\n").ToString();
        }
    }
}
