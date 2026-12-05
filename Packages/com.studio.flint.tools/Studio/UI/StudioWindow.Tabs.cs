using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Flint.Tools;
using UnityEngine;
using UnityEngine.UIElements;

namespace Flint.Studio
{
    // The open scenes, each in a tab with its own session, undo history, selection and view.
    public sealed partial class StudioWindow
    {
        // Survives script reloads, with the unsaved work.
        [Serializable]
        private sealed class SceneTab
        {
            public string path;
            public string unsavedText;
            public string unsavedTiles;
            public string unsavedTimeline;
            public Vector2 center;
            // Zero until the tab has been shown: the scene is framed then.
            public float halfHeight;
            public bool space;
            [NonSerialized] public StudioSession session;

            public bool Dirty => session?.IsDirty ?? !(string.IsNullOrEmpty(unsavedText) && string.IsNullOrEmpty(unsavedTiles)
                                                       && string.IsNullOrEmpty(unsavedTimeline));
            public string Name => Path.GetFileName(path);

            public void Forget()
            {
                session = null;
                unsavedText = unsavedTiles = unsavedTimeline = null;
            }
        }

        [SerializeField] private List<SceneTab> openScenes = new List<SceneTab>();
        private VisualElement sceneTabs;
        private string shownTabs;

        private SceneTab CurrentTab => openScenes.Find(t => t.path == scenePath);

        private VisualElement SceneTabs()
        {
            sceneTabs = new VisualElement { name = "scene-tabs" };
            sceneTabs.AddToClassList("scene-tabs");
            shownTabs = null;
            return sceneTabs;
        }

        // Shows the scene that was on show before the window was built, or the first one there is.
        private void ShowOpenScenes(IReadOnlyList<string> scenes)
        {
            session = null;
            openScenes.RemoveAll(t => !File.Exists(t.path));
            if (string.IsNullOrEmpty(scenePath) || !File.Exists(scenePath)) scenePath = openScenes.FirstOrDefault()?.path ?? scenes.FirstOrDefault();
            if (scenePath != null) Switch(scenePath);
            else Report("There is no .scene.json file in " + SourceFolder + ".");
        }

        // Shows the tab of a scene file, opening one if there is none.
        private void Switch(string path)
        {
            var tab = openScenes.Find(t => SameFile(t.path, path));
            if (tab != null && tab.session != null && tab.session == session) return;
            var added = tab == null;
            if (added) tab = new SceneTab { path = path };
            // The choice shows the scene on show until the other one really opens.
            if (session != null) sceneChoice.SetValueWithoutNotify(Path.GetFileName(scenePath));
            if (added) openScenes.Add(tab);
            if (!Show(tab) && added) openScenes.Remove(tab);
            ShowTabs();
        }

        private bool Show(SceneTab tab)
        {
            if (tab.session == null && !Read(tab)) return false;
            SaveView();
            if (session != null) session.Changed -= Refresh;
            scenePath = tab.path;
            session = tab.session;
            session.Changed -= Refresh;
            session.Changed += Refresh;
            Attempt(() => session.Document.RefreshPrefabs());
            sceneChoice.choices = Scenes().Select(Path.GetFileName).ToList();
            sceneChoice.SetValueWithoutNotify(tab.Name);
            scene.Brush = 0;
            hierarchy.Show(session);
            inspector.Show(session);
            timeline.Show(session);
            scene.Viewport.Center = tab.center;
            scene.Viewport.HalfHeight = tab.halfHeight > 0 ? tab.halfHeight : 16;
            scene.Space.Reset();
            ShowSpace(tab.halfHeight > 0 ? tab.space : SceneSpace.Has3D(session.Document));
            scene.Show(session);
            Report("Opened " + scenePath, note: false);
            Refresh();
            if (tab.halfHeight <= 0) scene.schedule.Execute(() => scene.Frame(false));
            return true;
        }

        // Reads the files of a tab, with the unsaved work of before a script reload laid over them.
        private bool Read(SceneTab tab)
        {
            Attempt(() =>
            {
                var schema = ContentSchemas.Create();
                // The content compiler reads prefabs from the source folder, so the Studio does too.
                var next = StudioSession.Open(tab.path, schema, SourceFolder);
                if (tab.Dirty)
                {
                    var document = string.IsNullOrEmpty(tab.unsavedText) ? next.Document
                        : SceneDocument.Restore(tab.unsavedText, File.ReadAllText(tab.path), schema, SourceFolder);
                    var tiles = string.IsNullOrEmpty(tab.unsavedTiles) ? next.Tiles
                        : TilemapDocument.Restore(tab.unsavedTiles,
                            File.Exists(next.TilesPath) ? File.ReadAllText(next.TilesPath) : TilemapDocument.Empty().ToJson());
                    var clips = string.IsNullOrEmpty(tab.unsavedTimeline) ? next.Timeline
                        : TimelineDocument.Restore(tab.unsavedTimeline,
                            File.Exists(next.TimelinePath) ? File.ReadAllText(next.TimelinePath) : TimelineDocument.Empty().ToJson());
                    next = new StudioSession(document, tab.path, tiles, clips);
                }

                tab.session = next;
            });
            return tab.session != null;
        }

        private void SaveView()
        {
            var tab = CurrentTab;
            if (scene == null || session == null || tab == null || tab.session != session) return;
            tab.center = scene.Viewport.Center;
            tab.halfHeight = scene.Viewport.HalfHeight;
            tab.space = scene.ThreeD;
        }

        // Keeps what the shown tab holds for a script reload, and says what of all tabs is unsaved.
        private void KeepUnsaved()
        {
            var tab = CurrentTab;
            if (tab != null && tab.session == session)
            {
                tab.unsavedText = session.Document.IsDirty ? session.Document.ToJson() : null;
                tab.unsavedTiles = session.Tiles.IsDirty ? session.Tiles.ToJson() : null;
                tab.unsavedTimeline = session.Timeline.IsDirty ? session.Timeline.ToJson() : null;
            }

            var unsaved = openScenes.Where(t => t.Dirty).Select(t => t.Name).ToList();
            hasUnsavedChanges = unsaved.Count > 0;
            saveChangesMessage = unsaved.Count == 1 ? $"{unsaved[0]} has unsaved changes." : $"{string.Join(", ", unsaved)} have unsaved changes.";
            ShowTabs();
        }

        private void SaveAll()
        {
            foreach (var tab in openScenes.Where(t => t.Dirty).ToList())
            {
                if (tab.session == null && !Read(tab)) continue;
                Attempt(() =>
                {
                    tab.session.Save();
                    tab.unsavedText = tab.unsavedTiles = tab.unsavedTimeline = null;
                    Report("Saved " + tab.path);
                });
            }

            Refresh();
        }

        private void CloseTab(SceneTab tab)
        {
            if (openScenes.Count < 2 || !openScenes.Contains(tab)) return;
            void Close()
            {
                var index = openScenes.IndexOf(tab);
                if (index < 0) return;
                var shown = tab.session != null && tab.session == session;
                openScenes.Remove(tab);
                if (shown)
                {
                    session.Changed -= Refresh;
                    session = null;
                    scenePath = null;
                    ShowNear(index);
                }
                else KeepUnsaved();
            }

            if (!tab.Dirty) Close();
            else Ask("Close " + tab.Name, $"Discard the unsaved changes of {tab.Name}?", "Discard", Close);
        }

        // The tab at a place in the row, or the nearest one that can be read.
        private void ShowNear(int index)
        {
            while (openScenes.Count > 0)
            {
                var tab = openScenes[Math.Min(index, openScenes.Count - 1)];
                if (Show(tab)) break;
                openScenes.Remove(tab);
            }

            ShowTabs();
        }

        private void ShowTabs()
        {
            if (sceneTabs == null) return;
            var key = string.Join("|", openScenes.Select(t => t.path + (t.Dirty ? "●" : "") + (t.path == scenePath ? "◀" : "")));
            if (key == shownTabs) return;
            shownTabs = key;
            sceneTabs.Clear();
            foreach (var tab in openScenes)
            {
                var shown = tab;
                var item = new VisualElement();
                item.AddToClassList("scene-tab");
                item.EnableInClassList("active", tab.path == scenePath);
                var name = tab.Name.EndsWith(".scene.json", StringComparison.Ordinal)
                    ? tab.Name.Substring(0, tab.Name.Length - ".scene.json".Length) : tab.Name;
                var title = new Button(() => Switch(shown.path)) { text = tab.Dirty ? name + " ●" : name, tooltip = tab.path };
                title.AddToClassList("scene-tab-title");
                var close = new Button(() => CloseTab(shown)) { text = "×", tooltip = "Close  ⌘W" };
                close.AddToClassList("scene-tab-close");
                close.style.display = openScenes.Count > 1 ? DisplayStyle.Flex : DisplayStyle.None;
                item.Add(title);
                item.Add(close);
                item.RegisterCallback<PointerDownEvent>(e =>
                {
                    if (e.button == 1) ShowSceneMenu(TabItems(shown), (Vector2)e.position);
                    else if (e.button == 2) CloseTab(shown);
                    else return;
                    e.StopPropagation();
                }, TrickleDown.TrickleDown);
                sceneTabs.Add(item);
            }
        }

        private IReadOnlyList<SceneMenuItem> TabItems(SceneTab tab) => new[]
        {
            new SceneMenuItem("Close", openScenes.Count > 1, () => CloseTab(tab)),
            new SceneMenuItem("Close saved others", openScenes.Any(t => t != tab && !t.Dirty), () =>
            {
                Switch(tab.path);
                openScenes.RemoveAll(t => t != tab && !t.Dirty);
                KeepUnsaved();
            }),
            default,
            new SceneMenuItem("Copy path", true, () => GUIUtility.systemCopyBuffer = tab.path),
        };
    }
}
