using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Flint.Core;
using Unity.Mathematics;
#if UNITY_EDITOR
using UnityEditor;
using UnityEditor.ShortcutManagement;
#endif
using UnityEngine;
using UnityEngine.UIElements;

namespace Flint.Studio
{
    /// <summary>
    /// Edits the particle effects (<c>*.fx.json</c>) of the game (menu <c>Flint → Effect Editor</c>), with presets and
    /// a preview that runs the engine's own particle pool and renderer.
    /// </summary>
    public sealed class EffectEditorWindow : DocumentWindow<EffectDocument>
    {
        private const int PoolSize = 4096;
        // Seconds between the bursts of the running preview.
        private const float Repeat = 1.2f;

        [SerializeField] private string cache = "Library/FlintStudio";
        [SerializeField] private float viewHeight = 12;

        private ScenePreview sprites;
        private ParticlePool pool;
        private SpriteStream particles;
        private EffectId effect;
        private readonly PropertySheet sheet = new PropertySheet();
        private ScrollView list, properties;
        private Image picture;
        private Label count, problems;
        private Button play;
        private bool playing = true;
        private bool canPlay;
        private float sinceBurst;
        private float pending;
        private double ticked;
        private int selectedIndex;

        /// <summary>Name of the effect being edited, or null.</summary>
        public string Selected { get; private set; }

        /// <summary>Particles alive in the preview.</summary>
        public int Particles => pool?.Count ?? 0;

        /// <summary>Whether the preview runs: it bursts again and again and flows at the effect's rate.</summary>
        public bool Playing
        {
            get => playing;
            set
            {
                playing = value;
                ticked = StudioShell.Now;
                sinceBurst = 0;
                if (value && Particles == 0) Burst();
                else Draw();
            }
        }

        /// <summary>Opens or focuses the window.</summary>
#if UNITY_EDITOR
        [MenuItem("Flint/Effect Editor")]
#endif
        public static EffectEditorWindow Open()
        {
            var window = GetWindow<EffectEditorWindow>();
            window.titleContent = new GUIContent("Flint Effect Editor");
            window.minSize = new Vector2(800, 450);
            return window;
        }

        /// <summary>Opens the window on an effect file, showing <paramref name="name"/>.</summary>
        public static void OpenFile(string file, string name = null)
        {
            var window = Open();
            window.Switch(file);
            if (name != null) window.Select(name);
        }

        /// <summary>Shows an effect of the open file.</summary>
        public void Select(string name)
        {
            if (Document?.Find(name) == null) return;
            Selected = name;
            pool?.Clear();
            Refresh();
        }

        /// <summary>Adds an effect from a preset, showing the first sprite there is.</summary>
        public void AddEffect(string preset)
        {
            if (Document == null) return;
            Attempt(() =>
            {
                var names = sprites?.SpriteNames ?? (IReadOnlyList<string>)Array.Empty<string>();
                // A plain dot or pixel shows an effect's colors best.
                var sprite = names.FirstOrDefault(n => n == "pixel" || n == "dot") ?? names.FirstOrDefault();
                if (sprite == null) throw new FlintAssetException("Import a picture first: a particle needs a sprite.");
                Select(Document.Add(sprite, EffectPreset.Find(preset)));
            });
        }

        /// <summary>Removes the selected effect.</summary>
        public void RemoveEffect()
        {
            var name = Selected;
            if (name == null) return;
            Attempt(() =>
            {
                Selected = null;
                pool?.Clear();
                Document.Remove(name);
            });
        }

        /// <summary>Emits one burst of the selected effect.</summary>
        public void Burst()
        {
            if (canPlay) pool.Burst(effect, 0);
            Draw();
        }

        /// <summary>Lets this much time pass for the particles that are alive.</summary>
        public void Step(float seconds)
        {
            pool?.Update(seconds);
            Draw();
        }

        /// <summary>Runs the preview for this long, if it is playing.</summary>
        public void Advance(float seconds)
        {
            if (!playing || !canPlay) return;
            pool.Update(seconds);
            pool.Flow(effect, 0, seconds, ref pending);
            sinceBurst += seconds;
            if (sinceBurst >= Repeat)
            {
                sinceBurst = 0;
                var description = Document.Find(Selected);
                // A flowing effect needs no repeated bursts.
                if (description?.Effect.Rate <= 0) pool.Burst(effect, 0);
            }

            Draw();
        }

        private protected override string Suffix => ".fx.json";
        private protected override string NewName => "effects";
        private protected override EffectDocument CreateEmpty() => EffectDocument.Empty();
        private protected override EffectDocument OpenDocument(string file) => EffectDocument.Open(file);
        private protected override EffectDocument RestoreDocument(string unsavedText, string savedText) =>
            EffectDocument.Restore(unsavedText, savedText);

        private protected override void Opened()
        {
            Selected = null;
            selectedIndex = 0;
            sheet.Invalidate();
            pool?.Clear();
        }

        private protected override void BuildBody(VisualElement root, VisualElement toolbar)
        {
            LoadSprites();
            toolbar.Add(new Button(() =>
            {
                LoadSprites();
                sheet.Invalidate();
                Refresh();
            }) { text = "Reload sprites" });

            var body = new VisualElement();
            body.AddToClassList("stage");
            var left = new VisualElement();
            left.AddToClassList("ui-elements");
            var presets = new VisualElement();
            presets.AddToClassList("ui-add");
            foreach (var preset in EffectPreset.All)
            {
                var id = preset.Id;
                presets.Add(new Button(() => AddEffect(id)) { text = "+ " + preset.Title.Split(' ')[0], tooltip = preset.Title });
            }

            left.Add(presets);
            list = new ScrollView();
            list.style.flexGrow = 1;
            left.Add(list);
            left.Add(new Button(RemoveEffect) { text = "Delete effect" });
            body.Add(left);

            var middle = new VisualElement();
            middle.AddToClassList("anim-middle");
            picture = new Image { name = "effect-preview", scaleMode = ScaleMode.StretchToFill };
            picture.AddToClassList("anim-preview");
            picture.RegisterCallback<GeometryChangedEvent>(_ => Draw());
            middle.Add(picture);
            var controls = new VisualElement();
            controls.AddToClassList("anim-controls");
            play = new Button(() => Playing = !Playing) { tooltip = "Space" };
            play.AddToClassList("primary");
            controls.Add(play);
            controls.Add(new Button(Burst) { text = "Burst", tooltip = "Emit one burst" });
            var zoom = new Slider("View", 2, 60) { name = "view", value = viewHeight };
            zoom.RegisterValueChangedCallback(e =>
            {
                viewHeight = e.newValue;
                Draw();
            });
            controls.Add(zoom);
            count = new Label { name = "effect-count" };
            controls.Add(count);
            middle.Add(controls);
            body.Add(middle);

            properties = new ScrollView();
            properties.AddToClassList("ui-properties");
            body.Add(properties);
            root.Add(body);

            problems = new Label { name = "effect-problems" };
            problems.AddToClassList("advice");
            var warnings = new ScrollView();
            warnings.AddToClassList("ui-warnings");
            warnings.Add(problems);
            root.Add(warnings);
        }

        private protected override void ShowDocument()
        {
            // An effect that is gone, through undo or deletion, gives way to the one now in its place.
            if (Selected == null || Document?.Find(Selected) == null)
                Selected = Document != null && selectedIndex < Document.Effects.Count ? Document.Effects[selectedIndex].Name : null;
            list.Clear();
            for (var i = 0; Document != null && i < Document.Effects.Count; i++)
            {
                var name = Document.Effects[i].Name;
                if (name == Selected) selectedIndex = i;
                var button = new Button(() => Select(name)) { text = name };
                button.AddToClassList("anim-clip");
                button.EnableInClassList("active", name == Selected);
                list.Add(button);
            }

            ShowProperties();
            problems.text = Document == null ? string.Empty : string.Join("\n",
                Document.Problems(name => sprites?.Info(name) != null, OtherNames()).Select(p => "⚠ " + p));
            Rebuild();
        }

        // The pool holds one effect: the selected one as it is now. Particles alive keep flying with the new settings.
        // It is made once; without a sprite to show there is nothing to play.
        private void Rebuild()
        {
            var found = Selected == null ? null : Document?.Find(Selected);
            canPlay = false;
            if (found != null && sprites != null && sprites.Library.TryFind(found.Value.Sprite, out var id))
            {
                var description = found.Value.Effect;
                description.Sprite = id;
                if (pool == null)
                {
                    pool = new ParticlePool(PoolSize);
                    effect = pool.Add("preview", description);
                }
                else pool.Set(effect, description);

                canPlay = true;
            }
            else pool?.Clear();

            Draw();
        }

        private Effect2D Now() => Document.Find(Selected).Value.Effect;

        private void ShowProperties()
        {
            var found = Selected == null ? null : Document?.Find(Selected);
            // What a field needs is the effect and its sprite (the dropdown's choices); the values are read again.
            var wanted = found == null ? string.Empty : $"{found.Value.Name}|{found.Value.Sprite}";
            if (sheet.Shows(wanted))
            {
                sheet.Refresh();
                return;
            }

            properties.Clear();
            sheet.Reset(wanted);
            if (found == null)
            {
                var hint = new Label("Add an effect from a preset on the left.");
                hint.AddToClassList("hint");
                properties.Add(hint);
                return;
            }

            var named = found.Value;
            var name = sheet.Track(new TextField("Name") { name = "effect-name", isDelayed = true }, () => Document.Find(Selected).Value.Name);
            name.RegisterValueChangedCallback(e => Attempt(() =>
            {
                // Selected follows the rename before the change is announced.
                Selected = e.newValue;
                try
                {
                    Document.Change(named.Name, x => new NamedEffect(e.newValue, x.Sprite, x.Effect));
                }
                catch (FlintAssetException)
                {
                    Selected = named.Name;
                    throw;
                }
            }));
            properties.Add(name);
            var names = sprites?.SpriteNames.ToList() ?? new List<string>();
            if (!names.Contains(named.Sprite)) names.Add(named.Sprite);
            var sprite = new DropdownField("Sprite", names, names.IndexOf(named.Sprite)) { name = "effect-sprite" };
            sprite.RegisterValueChangedCallback(e => Attempt(() =>
                Document.Change(Selected, x => new NamedEffect(x.Name, e.newValue, x.Effect))));
            properties.Add(sprite);

            Header("Emission");
            Whole("burst", "Burst", () => Now().Burst, (x, v) => { x.Burst = v; return x; });
            Number("rate", "Per second", () => Now().Rate, (x, v) => { x.Rate = v; return x; });
            Number("radius", "Radius", () => Now().Radius, (x, v) => { x.Radius = v; return x; });
            Header("Motion (lowest, highest)");
            Pair("lifetime", "Lifetime (s)", () => Now().Lifetime, (x, v) => { x.Lifetime = v; return x; });
            Pair("speed", "Speed", () => Now().Speed, (x, v) => { x.Speed = v; return x; });
            Pair("angle", "Angle (°)", () => math.round(math.degrees(Now().Angle) * 100) / 100,
                (x, v) => { x.Angle = math.radians(v); return x; });
            Pair("gravity", "Gravity (x, y)", () => Now().Gravity, (x, v) => { x.Gravity = v; return x; });
            Number("drag", "Drag", () => Now().Drag, (x, v) => { x.Drag = v; return x; });
            Header("Look (at birth, at death)");
            Pair("size", "Size", () => Now().Size, (x, v) => { x.Size = v; return x; });
            Pair("spin", "Spin (°/s, range)", () => math.round(math.degrees(Now().Spin) * 100) / 100,
                (x, v) => { x.Spin = math.radians(v); return x; });
            Color("colorStart", "Color at birth", () => Now().ColorStart, (x, v) => { x.ColorStart = v; return x; });
            Color("colorEnd", "Color at death", () => Now().ColorEnd, (x, v) => { x.ColorEnd = v; return x; });
            Whole("layer", "Layer", () => (int)Now().Layer, (x, v) =>
            {
                if (v < short.MinValue || v > short.MaxValue) throw new FlintAssetException("A layer is from -32768 to 32767.");
                x.Layer = (short)v;
                return x;
            });
        }

        private void Header(string text)
        {
            var header = new Label(text);
            header.AddToClassList("component-header");
            properties.Add(header);
        }

        private void Edit(Func<Effect2D, Effect2D> change) => Attempt(() =>
            Document.Change(Selected, x => new NamedEffect(x.Name, x.Sprite, change(x.Effect))));

        private void Whole(string name, string label, Func<int> read, Func<Effect2D, int, Effect2D> write)
        {
            var field = sheet.Track(new IntegerField(label) { name = name, isDelayed = true }, read);
            field.RegisterValueChangedCallback(e => Edit(x => write(x, e.newValue)));
            properties.Add(field);
        }

        private void Number(string name, string label, Func<float> read, Func<Effect2D, float, Effect2D> write)
        {
            var field = sheet.Track(new FloatField(label) { name = name, isDelayed = true }, read);
            field.RegisterValueChangedCallback(e => Edit(x => write(x, e.newValue)));
            properties.Add(field);
        }

        private void Pair(string name, string label, Func<float2> read, Func<Effect2D, float2, Effect2D> write)
        {
            var field = sheet.Track(new Vector2Field(label) { name = name }, () => new Vector2(read().x, read().y));
            PropertySheet.CommitOnEnter(field);
            field.RegisterValueChangedCallback(e => Edit(x => write(x, new float2(e.newValue.x, e.newValue.y))));
            properties.Add(field);
        }

        private void Color(string name, string label, Func<uint> read, Func<Effect2D, uint, Effect2D> write)
        {
            var field = sheet.Track(new TextField(label) { name = name, isDelayed = true, tooltip = "#RRGGBB or #RRGGBBAA" },
                () => UiDocument.Hex(read()));
            field.RegisterValueChangedCallback(e => Edit(x =>
            {
                var text = e.newValue;
                if (text.Length == 0 || text[0] != '#' || (text.Length != 7 && text.Length != 9)
                    || !ColorUtility.TryParseHtmlString(text, out var read))
                    throw new FlintAssetException($"'{text}' is not a #RRGGBB or #RRGGBBAA color.");
                Color32 c = read;
                return write(x, (uint)(c.r | c.g << 8 | c.b << 16 | c.a << 24));
            }));
            properties.Add(field);
        }

        private void Draw()
        {
            if (count == null) return;
            play.text = playing ? "❚❚ Pause" : "▶ Play";
            count.text = $"{Particles} particles";
            var area = new float2(picture.contentRect.width, picture.contentRect.height);
            if (sprites == null || !math.all(area > 1)) return;
            particles ??= new SpriteStream(PoolSize);
            particles.Clear();
            pool?.Draw(particles);
            var viewport = new SceneViewport { HalfHeight = viewHeight / 2, Size = area };
            var scale = StudioShell.PixelsPerPoint;
            picture.image = sprites.Render(particles, viewport.View, Mathf.RoundToInt(area.x * scale), Mathf.RoundToInt(area.y * scale));
            picture.MarkDirtyRepaint();
        }

        // Effect names of the other files; a broken file has none.
        private List<string> OtherNames()
        {
            var names = new List<string>();
            foreach (var file in Files())
            {
                if (file == path) continue;
                try
                {
                    names.AddRange(EffectDocument.Open(file).Effects.Select(e => e.Name));
                }
                catch (Exception exception) when (exception is FlintAssetException || exception is IOException)
                {
                }
            }

            return names;
        }

        private void LoadSprites()
        {
            sprites?.Dispose();
            sprites = null;
            try
            {
                sprites = new ScenePreview(folder, cache);
            }
            catch (Exception exception)
            {
                Debug.LogException(exception);
                Report("The sprites could not be loaded: " + exception.Message, true);
            }
        }

        private void Tick()
        {
            if (!playing) return;
            var now = StudioShell.Now;
            // A long pause of the editor must not turn into one huge step.
            Advance(Mathf.Min((float)(now - ticked), 0.1f));
            ticked = now;
        }

        private void OnKey(KeyDownEvent e)
        {
            // Typing into a field is not a command.
            if (Document == null || e.target is TextElement || e.actionKey || e.keyCode != KeyCode.Space) return;
            Playing = !Playing;
            e.StopPropagation();
        }

        private void OnEnable()
        {
            rootVisualElement.RegisterCallback<KeyDownEvent>(OnKey, TrickleDown.TrickleDown);
            StudioShell.Update += Tick;
        }

        private void OnDisable()
        {
            StudioShell.Update -= Tick;
            pool?.Dispose();
            pool = null;
            particles?.Dispose();
            particles = null;
            sprites?.Dispose();
            sprites = null;
        }

#if UNITY_EDITOR
        // Context shortcuts win over the editor's global ones while the window has focus.
        [Shortcut("Flint Effect Editor/Save", typeof(EffectEditorWindow), KeyCode.S, ShortcutModifiers.Action)]
        private static void SaveShortcut(ShortcutArguments a) => ((EffectEditorWindow)a.context).Save();
        [Shortcut("Flint Effect Editor/Undo", typeof(EffectEditorWindow), KeyCode.Z, ShortcutModifiers.Action)]
        private static void UndoShortcut(ShortcutArguments a) => ((EffectEditorWindow)a.context).Undo();
        [Shortcut("Flint Effect Editor/Redo", typeof(EffectEditorWindow), KeyCode.Z, ShortcutModifiers.Action | ShortcutModifiers.Shift)]
        private static void RedoShortcut(ShortcutArguments a) => ((EffectEditorWindow)a.context).Redo();
#endif
    }
}
