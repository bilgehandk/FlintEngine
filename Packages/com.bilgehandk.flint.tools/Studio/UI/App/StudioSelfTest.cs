#if !UNITY_EDITOR
using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Unity.Mathematics;
using UnityEngine;
using UnityEngine.UIElements;

namespace Flint.Studio
{
    /// <summary>
    /// The application trying itself, for <c>tools/studio_app.sh selftest</c>: with <c>-project folder</c> it edits,
    /// saves and plays a scene of that project, opens every page, makes a new project, takes pictures of each step into
    /// the report folder and ends with exit code 0 when nothing failed. It changes the project it is given.
    /// </summary>
    internal sealed class StudioSelfTest : MonoBehaviour
    {
        private readonly List<string> report = new List<string>();
        private readonly List<string> errors = new List<string>();
        private StudioApp app;
        private string folder;
        private bool failed;

        public void Run(StudioApp studio, string reportFolder, string project)
        {
            app = studio;
            folder = Path.GetFullPath(reportFolder);
            Directory.CreateDirectory(folder);
            Application.logMessageReceived += (message, _, type) =>
            {
                if (type == LogType.Error || type == LogType.Exception || type == LogType.Assert) errors.Add(message);
            };
            StartCoroutine(Guarded(Steps(project)));
        }

        // A step that throws ends the run with the reason in the report, instead of leaving the application open.
        private IEnumerator Guarded(IEnumerator steps)
        {
            while (true)
            {
                try
                {
                    if (!steps.MoveNext()) break;
                }
                catch (Exception exception)
                {
                    Check(false, "stopped: " + exception);
                    break;
                }

                yield return steps.Current;
            }

            Check(errors.Count == 0, errors.Count == 0 ? "no errors logged" : "errors logged:\n" + string.Join("\n", errors.Take(10)));
            File.WriteAllLines(Path.Combine(folder, "report.txt"), report);
            Application.Quit(failed ? 1 : 0);
        }

        private void Check(bool passed, string what)
        {
            report.Add((passed ? "ok   " : "FAIL ") + what);
            failed |= !passed;
        }

        private IEnumerator Wait(int frames)
        {
            for (var i = 0; i < frames; i++) yield return null;
        }

        private IEnumerator Picture(string name)
        {
            // The notes of earlier steps would lie over the pictures of later ones.
            if (name != "1l-saved")
                app.Page<StudioWindow>()?.rootVisualElement.panel?.visualTree.Query(className: "toast").ForEach(note => note.RemoveFromHierarchy());

            // Particles are short lived: the picture of a burst must not wait long.
            yield return Wait(name == "4-effects" ? 2 : 20);
            yield return new WaitForEndOfFrame();
            var picture = new Texture2D(Screen.width, Screen.height, TextureFormat.RGB24, false);
            picture.ReadPixels(new Rect(0, 0, Screen.width, Screen.height), 0, 0);
            File.WriteAllBytes(Path.Combine(folder, name + ".png"), picture.EncodeToPNG());
            Destroy(picture);
        }

        private static void Press(VisualElement target)
        {
            using var submit = NavigationSubmitEvent.GetPooled();
            submit.target = target;
            target.SendEvent(submit);
        }

        // The ways around the Studio: a menu on the view, searchable lists, and the notes that say what happened.
        private IEnumerator Handling(StudioWindow window)
        {
            var view = window.SceneView;
            var centre = view.worldBound.center;
            window.OpenSceneMenu(centre, view.WorldToLocal(centre));
            yield return Wait(10);
            var menu = window.rootVisualElement.panel.visualTree.Q(className: "unity-base-dropdown");
            Check(menu != null, "the scene view has a menu of its own");
            var face = menu?.Q(className: "unity-base-dropdown__container-inner");
            Check(face != null && face.resolvedStyle.backgroundColor.r < 0.4f, "and it is as dark as the rest");
            yield return Picture("1i-scene-menu");
            menu?.RemoveFromHierarchy();

            Press(window.rootVisualElement.Q<Button>("add-component"));
            yield return Wait(5);
            var picker = window.rootVisualElement.Q<CommandPalette>("component-picker");
            Check(picker.IsOpen, "a component is found by typing");
            yield return Picture("1j-components");
            picker.Close();

            window.Run("Keyboard shortcuts");
            yield return Wait(5);
            var shortcuts = window.rootVisualElement.Q<CommandPalette>("shortcut-list");
            Check(shortcuts.IsOpen, "the shortcuts are listed");
            yield return Picture("1k-shortcuts");
            shortcuts.Close();

            window.Run("Add entity");
            window.Run("Save");
            yield return Wait(5);
            Check(window.rootVisualElement.Q(className: "toast") != null, "saving is said in a note");
            yield return Picture("1l-saved");
            window.Run("Undo");
            yield return Wait(5);
            Check(window.rootVisualElement.Q("unsaved-mark").resolvedStyle.display == DisplayStyle.Flex, "unsaved work is marked");
            yield return Picture("1m-unsaved");
            window.Run("Save");

            // The signs of the kinds that have no picture of their own, to be looked at: a missing glyph draws a box.
            var kinds = window.rootVisualElement.Q<DropdownField>("asset-kind");
            foreach (var kind in new[] { "Model", "Scene", "Animation", "Effect", "Interface", "Table", "Prefab" })
            {
                if (!kinds.choices.Contains(kind)) continue;
                kinds.value = kind;
                yield return Wait(3);
                yield return Picture("1n-assets-" + kind.ToLowerInvariant());
            }

            kinds.index = 0;
            window.Session.Select(window.Session.Document.Entities[0].Id);
            yield return Wait(5);
            yield return Picture("1o-selected");
        }

        // Copies, tabs, files of assets, panels that move and the page of scripts.
        private IEnumerator Working(StudioWindow window)
        {
            var clipboard = GUIUtility.systemCopyBuffer;
            var first = window.Session;
            var count = first.Document.Entities.Count;
            first.Select(first.Document.Entities[0].Id);
            window.Run("Copy");
            window.Run("Paste");
            Check(first.Document.Entities.Count > count, "an entity was copied and pasted through the clipboard");
            GUIUtility.systemCopyBuffer = clipboard;

            var other = Directory.GetFiles(Path.GetDirectoryName(first.Path), "*.scene.json")
                .First(f => Path.GetFileName(f) != Path.GetFileName(first.Path) && Path.GetFileName(f).StartsWith("arena", StringComparison.Ordinal));
            var shown = first.Path;
            window.OpenScene(other);
            yield return Wait(10);
            Check(window.rootVisualElement.Query(className: "scene-tab").ToList().Count == 2 && window.hasUnsavedChanges,
                "another scene opens in a tab, the unsaved one stays");
            yield return Picture("1p-tabs");
            window.OpenScene(shown);
            Check(window.Session == first, "and comes back as it was left");
            while (first.IsDirty && first.CanUndo) first.Undo();
            window.Run("Close scene");
            window.OpenScene(shown);
            yield return Wait(5);

            window.MovePanel("Console", PanelArea.Left);
            window.MovePanel("Performance", PanelArea.Bottom);
            yield return Wait(10);
            yield return Picture("1q-layout");
            window.Run("Reset layout");
            window.Run("Distraction free");
            yield return Wait(10);
            yield return Picture("1r-distraction-free");
            window.Run("Distraction free");
            yield return Wait(5);

            var assets = window.rootVisualElement.Q<AssetsPanel>();
            var sprite = assets.Shown.First(e => e.Kind == AssetKind.Sprite && e.Name == "hero");
            var tile = assets.Query(className: "asset-tile").ToList()[assets.Shown.ToList().IndexOf(sprite)];
            tile.GetFirstAncestorOfType<ScrollView>().ScrollTo(tile);
            yield return Wait(5);
            window.ShowSceneMenu(window.AssetItems(sprite), tile.worldBound.center);
            yield return Wait(10);
            yield return Picture("1s-asset-menu");
            var assetMenu = window.rootVisualElement.panel.visualTree.Q(className: "unity-base-dropdown");
            var items = assetMenu?.Query(className: "unity-base-dropdown__item").ToList();
            var screen = window.rootVisualElement.panel.visualTree.worldBound;
            Check(items != null && items.Count > 0 && items.All(i => screen.Contains(i.worldBound.min) && screen.Contains(i.worldBound.max)),
                "the menu of an asset at the foot of the window is shown whole");
            assetMenu?.RemoveFromHierarchy();
            assets.BeginRename(sprite);
            yield return Wait(10);
            Check(assets.Q<TextField>("asset-rename") != null, "an asset is renamed where its name is");
            yield return Picture("1t-rename");
            window.AssetItems(sprite).First(i => i.Title == "Delete").Run();
            yield return Wait(10);
            yield return Picture("1u-delete");
            app.CloseDialog();

            app.Show(typeof(ScriptWindow));
            var scripts = app.Page<ScriptWindow>();
            yield return Wait(10);
            scripts.ShowFile("Assets/Game/Arcade/ArcadeApp.cs");
            yield return Wait(10);
            Check(scripts.Document != null && scripts.rootVisualElement.Q<Label>("script-colors").text.Contains("<color="),
                "a script is shown in colours");
            yield return Picture("5f-scripts");
            var page = scripts.rootVisualElement.Q<ScrollView>("script-page");
            page.scrollOffset = new Vector2(0, page.verticalScroller.highValue);
            yield return Wait(10);
            yield return Picture("5g-scripts-end");
            app.Show(typeof(StudioWindow));
            yield return Wait(5);
        }

        // A child under a parent that came from a prefab and was then changed: hierarchy and override in one picture.
        private IEnumerator Prefab(StudioWindow window)
        {
            var session = window.Session;
            var parent = session.Document.Entities[0].Id;
            window.Run("Add entity");
            var child = session.Selection[0];
            session.Select(child, parent);
            window.Run("Parent selection");
            session.Select(parent);
            window.Run("Save as prefab");
            yield return Wait(5);
            // Written over without asking only when there was no such prefab yet.
            app.CloseDialog();
            Check(session.Document.Find(parent) != null, "the entity became a copy of a prefab");
            yield return Wait(10);
            yield return Picture("1f-prefab");
            while (session.IsDirty && session.CanUndo) session.Undo();
        }

        // The sample board in space: drawn in the 3D view, with a gem selected and its handles shown.
        private IEnumerator Space(StudioWindow window)
        {
            var flat = window.Session.Path;
            window.OpenScene(Path.Combine(Path.GetDirectoryName(flat), "table3d.scene.json"));
            yield return Wait(10);
            var view = window.SceneView;
            Check(view.ThreeD && view.Space.MeshesShown > 0, $"a scene in space opens in the 3D view ({view.Space.MeshesShown} meshes)");
            window.Session.Select(window.Session.Document.Entities.First(e => e.Name == "ruby").Id);
            window.Run("Tool: Move");
            yield return Wait(5);
            yield return Picture("1g-space");
            var ruby = window.Session.Selection[0];
            var clip = window.Session.AddTimeline(ruby);
            window.Session.Timeline.SetKey(clip, Flint.Core.TimelineProperty.PositionY, 0, 0);
            window.Session.Timeline.SetKey(clip, Flint.Core.TimelineProperty.PositionY, 1, 3);
            window.Session.Timeline.SetKey(clip, Flint.Core.TimelineProperty.PositionZ, 0, 0);
            window.Session.Timeline.SetKey(clip, Flint.Core.TimelineProperty.RotationY, 1, 180);
            window.Run("Show animation");
            var timeline = window.rootVisualElement.Q<TimelinePanel>();
            timeline.Seek(0.5f);
            yield return Wait(10);
            Check(timeline.Q<TimelineLane>("lane-position.z").parent.resolvedStyle.display == DisplayStyle.Flex,
                "the animator offers the tracks of space");
            yield return Picture("1h-space-timeline");
            while (window.Session.IsDirty && window.Session.CanUndo) window.Session.Undo();
            window.Run("Show assets");
            window.Run("Tool: Select");
            window.OpenScene(flat);
            yield return Wait(5);
        }

        // A small pause menu, laid out in the designer.
        private IEnumerator Menu(UiDesignerWindow designer)
        {
            yield return Wait(5);
            designer.New();
            yield return Wait(5);
            void Place(Flint.Core.UiElementKind kind, float2 min, float2 max, string text)
            {
                designer.Add(kind);
                var name = designer.Selected;
                designer.Document.SetRect(name, new Flint.Core.Rect2D(min, max), designer.Screen, false);
                if (text == null) return;
                designer.Document.Change(name, element =>
                {
                    element.Text = text;
                    return element;
                });
            }

            Place(Flint.Core.UiElementKind.Panel, new float2(56, 14), new float2(122, 86), null);
            Place(Flint.Core.UiElementKind.Label, new float2(64, 70), new float2(114, 80), "PAUSED");
            Place(Flint.Core.UiElementKind.Slider, new float2(64, 56), new float2(114, 62), "Volume");
            Place(Flint.Core.UiElementKind.Toggle, new float2(64, 44), new float2(114, 51), "Vibration");
            Place(Flint.Core.UiElementKind.Button, new float2(66, 30), new float2(112, 39), "Resume");
            Place(Flint.Core.UiElementKind.Button, new float2(66, 19), new float2(112, 28), "Quit");
            Place(Flint.Core.UiElementKind.Bar, new float2(4, 90), new float2(44, 95), null);
            Check(designer.Document.IndexOf(designer.Selected) >= 0, "a menu was laid out in the UI designer");
            designer.SaveChanges();
            yield return Wait(5);
        }

        // The pages of the project's own settings: sorting layers, mixer and input map.
        private IEnumerator Settings()
        {
            app.Show(typeof(LayersWindow));
            var layers = app.Page<LayersWindow>();
            yield return Wait(5);
            if (layers.Document == null) layers.New();
            if (layers.Document.Items.Count == 0)
            {
                layers.Document.Add("background", -100);
                layers.Document.Add("actors", 0);
                layers.Document.Add("effects", 100);
                layers.Document.Add("interface", 1000);
            }

            layers.SaveChanges();
            yield return Wait(5);
            Check(layers.rootVisualElement.Q("layer-value-0") != null, "the sorting layers open");
            yield return Picture("5c-layers");

            app.Show(typeof(MixerWindow));
            var mixer = app.Page<MixerWindow>();
            yield return Wait(5);
            if (mixer.Document == null) mixer.New();
            if (mixer.Document.Buses.Count == 1)
            {
                mixer.Document.Add("music");
                mixer.Document.Add("effects");
                var music = mixer.Document.Buses[1];
                music.Volume = 0.7f;
                music.DuckBy = "effects";
                mixer.Document.Set(1, music);
                mixer.Document.Assign("coin", "effects");
                mixer.Document.Assign("hit", "effects");
            }

            mixer.SaveChanges();
            yield return Wait(5);
            Check(mixer.rootVisualElement.Q("bus-name-1") != null, "the mixer opens");
            yield return Picture("5d-mixer");

            app.Show(typeof(InputMapWindow));
            var input = app.Page<InputMapWindow>();
            yield return Wait(5);
            if (input.Document == null) input.New();
            if (input.Document.Actions.Count == 0)
            {
                var rows = new[] { ("Primary", "Space"), ("Interact", "E"), ("Inventory", "Tab") };
                foreach (var (action, key) in rows)
                {
                    input.Document.Add(action);
                    input.Document.AddKey(input.Document.Actions.Count - 1, key);
                }

                input.Document.AddKey(1, "Return");
            }

            input.SaveChanges();
            yield return Wait(5);
            Check(input.rootVisualElement.Q("action-name-0") != null, "the input map opens");
            yield return Picture("5e-input");
        }

        private IEnumerator Steps(string project)
        {
            yield return Wait(10);
            if (project == null)
            {
                Check(false, "-project is missing");
                yield break;
            }

            var window = app.Page<StudioWindow>();
            Check(window?.Session != null, "the project opened with a scene");
            var session = window.Session;
            var file = session.Path;
            // Absolute: the application changes its folder when another project is opened.
            var originals = Path.GetFullPath(Path.GetDirectoryName(file));
            var before = session.Document.Entities.Count;
            Check(before > 0, $"{Path.GetFileName(file)} has {before} entities");
            yield return Picture("1-studio");

            window.Run("Add entity");
            window.Run("Save");
            Check(window.Session.Document.Entities.Count == before + 1 && !window.Session.IsDirty, "an entity was added and saved");
            window.Run("Undo");
            window.Run("Save");
            Check(window.Session.Document.Entities.Count == before, "and taken back");

            // An entity with a few keys, for the pictures of the inspector and the timeline; nothing of it is saved.
            var first = window.Session.Document.Entities[0].Id;
            window.Session.Select(first);
            var clip = window.Session.AddTimeline(first);
            window.Session.Timeline.SetKey(clip, Flint.Core.TimelineProperty.PositionX, 0, 0);
            window.Session.Timeline.SetKey(clip, Flint.Core.TimelineProperty.PositionX, 1, 3);
            window.Session.Timeline.SetKey(clip, Flint.Core.TimelineProperty.RotationY, 0, 0);
            window.Session.Timeline.SetKey(clip, Flint.Core.TimelineProperty.RotationY, 1, 180);
            window.Run("Show animation");
            yield return Wait(5);
            yield return Picture("1b-timeline");

            var timeline = window.rootVisualElement.Q<TimelinePanel>();
            Check(timeline != null, "the timeline is there");
            window.Session.Timeline.SetCurve(clip, Flint.Core.TimelineProperty.PositionX, 0, new float4(0.8f, 0, 0.2f, 1));
            timeline.Pick(Flint.Core.TimelineProperty.PositionX, 0);
            timeline.Q<Toggle>("timeline-curve").value = true;
            yield return Wait(5);
            yield return Picture("1c-curve");
            timeline.Q<Toggle>("timeline-curve").value = false;
            while (window.Session.IsDirty && window.Session.CanUndo) window.Session.Undo();
            window.Run("Show assets");
            Check(!window.Session.IsDirty, "the clip was added and taken back");
            yield return Handling(window);
            yield return Working(window);

            window.Run("Play");
            yield return Wait(90);
            Check(app.Playing, "the scene plays inside the application");
            app.ToggleDebugger();
            yield return new WaitForSeconds(0.5f);
            Check(app.DebuggedFrames > 0, "the debugger measures the playing scene");
            yield return Wait(60);
            yield return Picture("2b-debug");
            app.ToggleDebugger();
            yield return Picture("2-play");
            app.Stop();

            window = app.Page<StudioWindow>();
            window.ShowView(true);
            yield return Wait(60);
            Check(window.GameShown && window.Game?.Texture != null, "the Game view plays the scene in the viewport");
            var screen = window.rootVisualElement.Q("game-screen");
            Check(screen != null && screen.resolvedStyle.width > 100 && window.Game.Texture.width > 100, "and draws at the size of the view");
            yield return Picture("2c-game-view");
            window.ShowView(false);
            Check(!window.GameShown && window.Game == null, "back in the Scene view the game is stopped");
            window.Run("Show atlas");
            yield return Wait(5);
            yield return Picture("1d-atlas");
            window.Run("Show performance");
            yield return Wait(5);
            yield return Picture("1e-performance");
            window.Run("Show inspector");
            window.Run("Show assets");
            yield return Prefab(window);
            yield return Space(window);

            app.Show(typeof(AnimationEditorWindow));
            yield return Picture("3-animation");
            app.Show(typeof(EffectEditorWindow));
            var effects = app.Page<EffectEditorWindow>();
            yield return Wait(10);
            effects.Burst();
            yield return Wait(3);
            Check(effects.Particles > 0, $"the effect preview emits ({effects.Particles} particles)");
            yield return Picture("4-effects");
            effects.AddEffect("confetti");
            yield return Wait(10);
            effects.Burst();
            yield return Wait(18);
            yield return Picture("4b-confetti");
            effects.RemoveEffect();
            app.Show(typeof(UiDesignerWindow));
            yield return Menu(app.Page<UiDesignerWindow>());
            yield return Picture("5-ui");
            app.Show(typeof(TableEditorWindow));
            var tables = app.Page<TableEditorWindow>();
            yield return Wait(5);
            Check(tables.rootVisualElement.Q("table-grid") != null, "the table editor opens");
            tables.New();
            tables.Document.AddColumn("name", Flint.Core.ColumnType.Text);
            tables.Document.AddColumn("cost", Flint.Core.ColumnType.Int);
            tables.Document.AddColumn("rare", Flint.Core.ColumnType.Bool);
            foreach (var card in new[] { "Spark", "Shield", "Meteor" })
            {
                var row = tables.Document.AddRow();
                tables.Document.SetCell(row, 1, card);
                tables.Document.SetCell(row, 2, (row + 1).ToString());
            }

            tables.SaveChanges();
            yield return Wait(5);
            yield return Picture("5b-tables");

            yield return Settings();

            var made = Path.Combine(folder, "new-project");
            if (Directory.Exists(made)) Directory.Delete(made, true);
            StudioProject.Create(made, Application.unityVersion, StudioApp.PackagesFolder);
            app.Open(made);
            yield return Wait(10);
            Check(app.Page<StudioWindow>()?.Session?.Document.Entities.Count > 0, "a new project was made and opened");
            yield return Picture("6-new-project");
            app.Page<StudioWindow>().Run("Play");
            yield return Wait(60);
            Check(app.Playing, "its scene plays");
            yield return Picture("7-new-project-play");
            app.Stop();

            // The new project is given the board in space with its models, and that scene is what gets built.
            var source = Path.Combine(made, "Assets", "Game", "Source");
            foreach (var model in Directory.GetFiles(originals, "jewel3d-*.glb"))
                File.Copy(model, Path.Combine(source, Path.GetFileName(model)));
            var board = Path.Combine(source, "table3d.scene.json");
            File.Copy(Path.Combine(originals, "table3d.scene.json"), board);
            app.Open(made);
            yield return Wait(10);
            app.Page<StudioWindow>().OpenScene(board);
            yield return Wait(10);
            var space = app.Page<StudioWindow>().SceneView;
            Check(space.ThreeD && space.Space.MeshesShown > 0, $"a project in space was set up ({space.Space.MeshesShown} meshes)");
            app.Page<StudioWindow>().Run("Play");
            yield return Wait(60);
            Check(app.Playing, "its scene in space plays");
            yield return Picture("7b-new-project-space");
            app.Stop();

            if (Array.IndexOf(Environment.GetCommandLineArgs(), "-flintStudioSelfTestBuild") >= 0)
            {
                var platform = Application.platform == RuntimePlatform.WindowsPlayer ? BuildPlatform.Windows : BuildPlatform.MacOS;
                var scene = Path.GetFileName(app.Page<StudioWindow>().Session.Path).Replace(".scene.json", string.Empty);
                app.Build(platform, scene, null);
                Check(app.Building, "Unity started without a window");
                yield return Picture("8-building");
                while (app.Building) yield return null;
                yield return Wait(5);
                var output = Path.Combine(app.Project, UnityBuild.Output(platform));
                Check(Directory.Exists(output) || File.Exists(output), "the new project was built into " + UnityBuild.Output(platform));
                yield return Picture("9-built");
                app.CloseDialog();
            }

            app.ShowStart();
            yield return Picture("8-start");
        }
    }
}
#endif
