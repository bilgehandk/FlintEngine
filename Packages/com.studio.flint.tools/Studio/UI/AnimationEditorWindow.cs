using System;
using System.Collections.Generic;
using System.IO;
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
    /// Edits the animation files (<c>*.anim.json</c>) of the game (menu <c>Flint → Animation Editor</c>): clips, a
    /// timeline of frames whose widths follow their durations, and a preview that plays them as the game does.
    /// </summary>
    public sealed class AnimationEditorWindow : DocumentWindow<AnimationDocument>
    {
        // Timeline pixels per second of a frame, and the narrowest cell.
        private const float PixelsPerSecond = 480;
        private const float NarrowestCell = 40;

        [SerializeField] private string cache = "Library/FlintStudio";

        private ScenePreview sprites;
        private ScrollView clips, timeline, properties;
        private VisualElement picker;
        private Image picture;
        private Label time, problems;
        private ToolbarSearchField filter;
        private Button play;
        private readonly List<VisualElement> cells = new List<VisualElement>();
        private readonly PropertySheet sheet = new PropertySheet();
        private int clipIndex;
        private float position;
        private float speed = 1;
        private bool playing;
        private double ticked;

        /// <summary>Name of the clip being edited, or null.</summary>
        public string Selected { get; private set; }
        /// <summary>The selected frame of that clip.</summary>
        public int Frame { get; private set; }

        /// <summary>Whether the preview is running.</summary>
        public bool Playing
        {
            get => playing;
            set
            {
                var clip = Clip;
                playing = value && clip != null;
                // Play after the end of a clip that does not loop starts it again.
                if (playing && !clip.Loop && position >= clip.Length) position = 0;
                ticked = StudioShell.Now;
                ShowTime();
            }
        }

        private EditedClip Clip => Selected == null ? null : Document?.Find(Selected);

        /// <summary>Opens or focuses the window.</summary>
#if UNITY_EDITOR
        [MenuItem("Flint/Animation Editor")]
#endif
        public static AnimationEditorWindow Open()
        {
            var window = GetWindow<AnimationEditorWindow>();
            window.titleContent = new GUIContent("Flint Animation Editor");
            window.minSize = new Vector2(800, 450);
            return window;
        }

        /// <summary>Opens the window on an animation file, showing <paramref name="clip"/>.</summary>
        public static void OpenFile(string file, string clip = null)
        {
            var window = Open();
            window.Switch(file);
            if (clip != null) window.Select(clip);
        }

        /// <summary>Shows a clip of the open file.</summary>
        public void Select(string clip)
        {
            if (Document?.Find(clip) == null) return;
            Selected = clip;
            Frame = 0;
            position = 0;
            Refresh();
        }

        /// <summary>Makes a clip of every sprite the filter shows, in name order.</summary>
        public void AddClipFromFilter()
        {
            if (Document == null) return;
            Attempt(() =>
            {
                var found = Filtered();
                if (found.Count == 0) throw new FlintAssetException("No sprite matches the filter.");
                var name = Document.AddClip(found);
                Select(name);
            });
        }

        /// <summary>Removes the selected clip.</summary>
        public void RemoveClip()
        {
            var clip = Clip;
            if (clip == null) return;
            Attempt(() =>
            {
                Selected = null;
                Document.RemoveClip(clip.Name);
            });
        }

        /// <summary>Adds a frame after the selected one; without a clip, makes one.</summary>
        public void AddFrame(string sprite)
        {
            if (Document == null) return;
            var clip = Clip;
            Attempt(() =>
            {
                if (clip == null)
                {
                    Select(Document.AddClip(new[] { sprite }));
                    return;
                }

                var at = Frame + 1;
                Frame = at;
                Document.InsertFrame(clip.Name, at, sprite);
            });
        }

        /// <summary>Repeats the selected frame.</summary>
        public void DuplicateFrame()
        {
            var clip = Clip;
            if (clip == null) return;
            Attempt(() =>
            {
                var source = clip.Frames[Frame];
                using (Document.Gesture("Duplicate frame"))
                {
                    var at = Frame + 1;
                    Frame = at;
                    Document.InsertFrame(clip.Name, at, source.Sprite);
                    Document.SetDuration(clip.Name, at, source.Duration);
                }
            });
        }

        /// <summary>Removes the selected frame.</summary>
        public void RemoveFrame()
        {
            var clip = Clip;
            if (clip != null) Attempt(() => Document.RemoveFrame(clip.Name, Frame));
        }

        /// <summary>Moves the selected frame by this many places; nothing happens at the ends.</summary>
        public void MoveFrame(int by)
        {
            var clip = Clip;
            if (clip == null) return;
            var from = Frame;
            var to = from + by;
            if (to < 0 || to >= clip.Frames.Count) return;
            Attempt(() =>
            {
                Frame = to;
                Document.MoveFrame(clip.Name, from, to);
            });
        }

        /// <summary>Lets this much time pass in the preview, if it is playing.</summary>
        public void Advance(float seconds)
        {
            var clip = Clip;
            if (!playing || clip == null) return;
            position += seconds * speed;
            if (!clip.Loop && position >= clip.Length)
            {
                position = clip.Length;
                playing = false;
            }
            else if (clip.Loop) position %= clip.Length;

            ShowTime();
        }

        private protected override string Suffix => ".anim.json";
        private protected override string NewName => "clips";
        private protected override AnimationDocument CreateEmpty() => AnimationDocument.Empty();
        private protected override AnimationDocument OpenDocument(string file) => AnimationDocument.Open(file);
        private protected override AnimationDocument RestoreDocument(string unsavedText, string savedText) =>
            AnimationDocument.Restore(unsavedText, savedText);

        private protected override void Opened()
        {
            sheet.Invalidate();
            Selected = null;
            clipIndex = 0;
            Frame = 0;
            position = 0;
            playing = false;
        }

        private protected override void BuildBody(VisualElement root, VisualElement toolbar)
        {
            LoadSprites();
            toolbar.Add(new Button(() =>
            {
                LoadSprites();
                sheet.Invalidate();
                ShowPicker();
                Refresh();
            }) { text = "Reload sprites" });

            var left = new VisualElement();
            left.AddToClassList("ui-elements");
            clips = new ScrollView();
            clips.style.flexGrow = 1;
            left.Add(clips);
            left.Add(new Button(RemoveClip) { text = "Delete clip" });

            var middle = new VisualElement();
            middle.AddToClassList("anim-middle");
            picture = new Image { name = "anim-preview", scaleMode = ScaleMode.ScaleToFit };
            picture.AddToClassList("anim-preview");
            middle.Add(picture);
            var controls = new VisualElement();
            controls.AddToClassList("anim-controls");
            play = new Button(() => Playing = !Playing) { tooltip = "Space" };
            play.AddToClassList("primary");
            controls.Add(play);
            var rate = new Slider("Speed", 0.1f, 4) { name = "speed", value = speed };
            rate.RegisterValueChangedCallback(e => speed = e.newValue);
            controls.Add(rate);
            time = new Label { name = "time" };
            controls.Add(time);
            middle.Add(controls);
            timeline = new ScrollView(ScrollViewMode.Horizontal);
            timeline.AddToClassList("anim-timeline");
            middle.Add(timeline);
            var edit = new VisualElement();
            edit.AddToClassList("anim-controls");
            edit.Add(new Button(() => MoveFrame(-1)) { text = "◀ Earlier" });
            edit.Add(new Button(() => MoveFrame(1)) { text = "Later ▶" });
            edit.Add(new Button(DuplicateFrame) { text = "Duplicate" });
            edit.Add(new Button(RemoveFrame) { text = "Remove frame" });
            middle.Add(edit);

            filter = new ToolbarSearchField { name = "sprite-filter", tooltip = "Filter sprites by name" };
            filter.style.width = StyleKeyword.Auto;
            filter.RegisterValueChangedCallback(_ => ShowPicker());
            var addShown = new Button(AddClipFromFilter) { text = "New clip from the sprites shown" };
            var scroll = new ScrollView();
            scroll.AddToClassList("anim-picker");
            picker = new VisualElement();
            picker.AddToClassList("asset-grid");
            scroll.Add(picker);

            properties = new ScrollView();
            properties.AddToClassList("ui-properties");
            // The sprites to pick from are sized against what plays above them.
            var library = new VisualElement();
            library.Add(filter);
            library.Add(addShown);
            library.Add(scroll);
            scroll.style.flexGrow = 1;
            root.Add(Dock.Sides("anim", left, new Dock("anim-library", 1, 220, TwoPaneSplitViewOrientation.Vertical, middle, library), properties));

            problems = new Label { name = "anim-problems" };
            problems.AddToClassList("advice");
            var warnings = new ScrollView();
            warnings.AddToClassList("ui-warnings");
            warnings.Add(problems);
            root.Add(warnings);
            ShowPicker();
        }

        private protected override void ShowDocument()
        {
            // A clip that is gone, through undo or deletion, gives way to the one now in its place.
            if (Clip == null) Selected = Document?.Clips.ElementAtOrDefault(clipIndex)?.Name;
            var clip = Clip;
            clips.Clear();
            for (var i = 0; Document != null && i < Document.Clips.Count; i++)
            {
                var name = Document.Clips[i].Name;
                if (name == Selected) clipIndex = i;
                var button = new Button(() => Select(name)) { text = name };
                button.AddToClassList("anim-clip");
                button.EnableInClassList("active", name == Selected);
                clips.Add(button);
            }

            Frame = clip == null ? 0 : Mathf.Clamp(Frame, 0, clip.Frames.Count - 1);
            if (clip == null) playing = false;
            if (!playing) position = clip?.StartOf(Frame) ?? 0;
            ShowTimeline(clip);
            ShowProperties(clip);
            problems.text = Document == null ? string.Empty : string.Join("\n",
                Document.Problems(name => sprites?.Info(name) != null, OtherClips()).Select(p => "⚠ " + p));
            ShowTime();
        }

        private void ShowTimeline(EditedClip clip)
        {
            timeline.Clear();
            cells.Clear();
            for (var i = 0; clip != null && i < clip.Frames.Count; i++)
            {
                var index = i;
                var cell = new VisualElement { tooltip = $"{clip.Frames[i].Sprite} · {clip.DurationOf(i):0.###} s" };
                cell.AddToClassList("anim-frame");
                cell.EnableInClassList("selected", i == Frame);
                cell.style.width = Mathf.Max(NarrowestCell, clip.DurationOf(i) * PixelsPerSecond);
                cell.Add(Thumbnail(clip.Frames[i].Sprite));
                var number = new Label((i + 1).ToString()) { pickingMode = PickingMode.Ignore };
                cell.Add(number);
                cell.RegisterCallback<PointerDownEvent>(e =>
                {
                    if (e.button != 0) return;
                    playing = false;
                    Frame = index;
                    Refresh();
                });
                cells.Add(cell);
                timeline.Add(cell);
            }
        }

        private void ShowProperties(EditedClip clip)
        {
            // What a field needs is the clip, the frame and the frame's sprite (its choices); the rest is read again.
            var wanted = clip == null ? string.Empty : $"{clip.Name}|{Frame}|{clip.Frames[Frame].Sprite}";
            if (sheet.Shows(wanted))
            {
                sheet.Refresh();
                return;
            }

            properties.Clear();
            sheet.Reset(wanted);
            if (clip == null)
            {
                var hint = new Label("Filter the sprites (for example “coin”) and press New clip, or click one sprite.");
                hint.AddToClassList("hint");
                properties.Add(hint);
                return;
            }

            EditedClip Now() => Document.Find(Selected);
            var name = sheet.Track(new TextField("Clip") { name = "clip-name", isDelayed = true }, () => Now().Name);
            name.RegisterValueChangedCallback(e => Attempt(() =>
            {
                // Selected follows the rename before the change is announced.
                Selected = e.newValue;
                try
                {
                    Document.Rename(clip.Name, e.newValue);
                }
                catch (FlintAssetException)
                {
                    Selected = clip.Name;
                    throw;
                }
            }));
            properties.Add(name);
            var loop = sheet.Track(new Toggle("Loop") { name = "loop" }, () => Now().Loop);
            loop.RegisterValueChangedCallback(e => Attempt(() => Document.SetLoop(Selected, e.newValue)));
            properties.Add(loop);
            var fps = sheet.Track(new FloatField("Frames per second") { name = "fps", isDelayed = true }, () => Now().Fps);
            fps.RegisterValueChangedCallback(e => Attempt(() => Document.SetFps(Selected, e.newValue)));
            properties.Add(fps);
            var summary = new Label();
            sheet.Watch(() => summary.text = $"{Now().Frames.Count} frames · {Now().Length:0.###} s");
            properties.Add(summary);

            var header = new Label($"Frame {Frame + 1}");
            header.AddToClassList("component-header");
            properties.Add(header);
            var frame = clip.Frames[Frame];
            var names = sprites?.SpriteNames.ToList() ?? new List<string>();
            if (!names.Contains(frame.Sprite)) names.Add(frame.Sprite);
            var sprite = new DropdownField("Sprite", names, names.IndexOf(frame.Sprite)) { name = "sprite" };
            sprite.RegisterValueChangedCallback(e => Attempt(() => Document.SetSprite(Selected, Frame, e.newValue)));
            properties.Add(sprite);
            var duration = sheet.Track(new FloatField("Own duration (s)")
                { name = "duration", isDelayed = true, tooltip = "0 follows the frames per second" }, () => Now().Frames[Frame].Duration ?? 0);
            duration.RegisterValueChangedCallback(e => Attempt(() =>
                Document.SetDuration(Selected, Frame, e.newValue == 0 ? (float?)null : e.newValue)));
            properties.Add(duration);
        }

        // The moving parts only: the rest is rebuilt when the document changes.
        private void ShowTime()
        {
            if (time == null) return;
            var clip = Clip;
            play.text = playing ? "❚❚ Pause" : "▶ Play";
            if (clip == null)
            {
                time.text = string.Empty;
                picture.Show(null);
                return;
            }

            var frame = clip.FrameAt(position);
            // At the very end a looping clip is about to start again; one that does not loop rests on its last frame.
            time.text = $"{position:0.00} s · frame {frame + 1} / {clip.Frames.Count}";
            picture.Show(sprites?.Picture(clip.Frames[frame].Sprite));
            for (var i = 0; i < cells.Count; i++) cells[i].EnableInClassList("playing", i == frame);
        }

        private Image Thumbnail(string sprite)
        {
            var image = new Image { scaleMode = ScaleMode.ScaleToFit, pickingMode = PickingMode.Ignore };
            image.Show(sprites?.Picture(sprite));
            image.AddToClassList("anim-thumbnail");
            return image;
        }

        private List<string> Filtered()
        {
            var query = filter?.value ?? string.Empty;
            return (sprites?.SpriteNames ?? (IReadOnlyList<string>)Array.Empty<string>())
                .Where(n => n.IndexOf(query, StringComparison.OrdinalIgnoreCase) >= 0).ToList();
        }

        private void ShowPicker()
        {
            picker.Clear();
            foreach (var name in Filtered())
            {
                var chosen = name;
                var tile = new Button(() => AddFrame(chosen)) { tooltip = "Add " + name + " after the selected frame" };
                tile.AddToClassList("anim-sprite");
                tile.Add(Thumbnail(name));
                tile.Add(new Label(name) { pickingMode = PickingMode.Ignore });
                picker.Add(tile);
            }
        }

        // Clip names of the other animation files; a broken file has none.
        private List<string> OtherClips()
        {
            var names = new List<string>();
            foreach (var file in Files())
            {
                if (file == path) continue;
                try
                {
                    names.AddRange(AnimationDocument.Open(file).Clips.Select(c => c.Name));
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
            Advance((float)(now - ticked));
            ticked = now;
        }

        private void OnKey(KeyDownEvent e)
        {
            // Typing into a field is not a command.
            if (Document == null || e.target is TextElement || e.actionKey) return;
            if (e.keyCode == KeyCode.Space) Playing = !Playing;
            else if (e.keyCode == KeyCode.Delete) RemoveFrame();
            else return;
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
            sprites?.Dispose();
            sprites = null;
        }

#if UNITY_EDITOR
        // Context shortcuts win over the editor's global ones while the window has focus.
        [Shortcut("Flint Animation Editor/Save", typeof(AnimationEditorWindow), KeyCode.S, ShortcutModifiers.Action)]
        private static void SaveShortcut(ShortcutArguments a) => ((AnimationEditorWindow)a.context).Save();
        [Shortcut("Flint Animation Editor/Undo", typeof(AnimationEditorWindow), KeyCode.Z, ShortcutModifiers.Action)]
        private static void UndoShortcut(ShortcutArguments a) => ((AnimationEditorWindow)a.context).Undo();
        [Shortcut("Flint Animation Editor/Redo", typeof(AnimationEditorWindow), KeyCode.Z, ShortcutModifiers.Action | ShortcutModifiers.Shift)]
        private static void RedoShortcut(ShortcutArguments a) => ((AnimationEditorWindow)a.context).Redo();
#endif
    }
}
