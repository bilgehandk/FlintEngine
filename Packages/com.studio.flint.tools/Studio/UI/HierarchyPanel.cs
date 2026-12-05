using System;
using System.Collections.Generic;
using System.Linq;
#if UNITY_EDITOR
using UnityEditor.UIElements;
#endif
using UnityEngine;
using UnityEngine.UIElements;

namespace Flint.Studio
{
    /// <summary>
    /// The entity list: search, multi selection, and the tree of parents and children, in the order of the file. Dragging
    /// a row onto another makes it its child; dragging it below the list sets it free.
    /// </summary>
    internal sealed class HierarchyPanel : VisualElement
    {
        private readonly List<SceneEntity> shown = new List<SceneEntity>();
        private readonly ListView list;
        private readonly ToolbarSearchField search;
        private StudioSession session;
        private bool syncing;
        private readonly Dictionary<int, int> depths = new Dictionary<int, int>();
        private readonly HashSet<int> parents = new HashSet<int>();
        private readonly HashSet<int> folded = new HashSet<int>();
        private readonly Label empty;
        private string selectionShown = string.Empty;
        // The entity whose name is being typed, or none.
        private int renaming = -1;
        // The row a drag started on and where, or no entity.
        private int dragged = -1;
        private Vector2 pressed;
        // A press that moves less is a click.
        private const float DragStart = 6;
        private const float Indent = 14;
        private const float Margin = 6;
        private readonly Func<string, (Texture texture, Rect uv)?> picture;

        public HierarchyPanel(Action add, Action<int> frame, Func<string, (Texture texture, Rect uv)?> picture)
        {
            this.picture = picture;
            AddToClassList("panel");
            var header = new VisualElement();
            header.AddToClassList("panel-header");
            var title = new Label("Hierarchy");
            // The tab above says it where the panel is in a place with tabs.
            title.AddToClassList("panel-title");
            header.Add(title);
            var spacer = new VisualElement();
            spacer.AddToClassList("spacer");
            header.Add(spacer);
            header.Add(new Button(add) { text = "+", tooltip = "Add an entity at the view center" });
            Add(header);

            search = new ToolbarSearchField { tooltip = "Filter by name, sprite or component", placeholderText = "Search entities" };
            search.style.width = StyleKeyword.Auto;
            search.RegisterValueChangedCallback(_ => Refresh());
            Add(search);

            list = new ListView(shown, 22, MakeRow, (element, i) => Bind(element, shown[i]))
                { selectionType = SelectionType.Multiple };
            list.style.flexGrow = 1;
            list.selectionChanged += _ =>
            {
                if (syncing) return;
                session.Select(list.selectedIndices.Where(i => i >= 0 && i < shown.Count).Select(i => shown[i].Id).ToArray());
            };
            list.itemsChosen += items =>
            {
                foreach (var item in items) frame(((SceneEntity)item).Id);
            };
            Add(list);
            empty = new Label("No entities yet.\nAdd one with + above, or drag a sprite into the scene.") { name = "hierarchy-empty" };
            empty.AddToClassList("hint");
            Add(empty);
            RegisterCallback<PointerDownEvent>(e =>
            {
                dragged = e.button == 0 ? RowAt(e.position) : -1;
                pressed = e.position;
            }, TrickleDown.TrickleDown);
            RegisterCallback<PointerUpEvent>(Drop, TrickleDown.TrickleDown);
        }

        /// <summary>A row was dragged onto another entity, or below the list, where the parent is -1.</summary>
        public event Action<int, int> Reparent;

        private void Drop(PointerUpEvent e)
        {
            var child = dragged;
            dragged = -1;
            if (child < 0 || e.button != 0 || Vector2.Distance(pressed, e.position) < DragStart) return;
            if (!list.worldBound.Contains(e.position)) return;
            var parent = RowAt(e.position);
            if (parent != child) Reparent?.Invoke(child, parent);
        }

        // The entity of the row at a position of the window, or -1.
        private int RowAt(Vector2 position)
        {
            for (var element = panel?.Pick(position); element != null && element != this; element = element.parent)
                if (element.ClassListContains("entity-row")) return (int)element.userData;
            return -1;
        }

        /// <summary>The right button was pressed on an entity, which is selected by then; the position is the window's.</summary>
        public event Action<Vector2> Menu;

        /// <summary>The entities the list shows now.</summary>
        public IReadOnlyList<SceneEntity> Shown => shown;

        public void Show(StudioSession value)
        {
            if (value != session)
            {
                folded.Clear();
                renaming = -1;
                selectionShown = string.Empty;
            }

            session = value;
            Refresh();
        }

        public void Refresh()
        {
            syncing = true;
            shown.Clear();
            var query = search.value ?? string.Empty;
            depths.Clear();
            parents.Clear();
            if (session != null)
            {
                var nodes = SceneHierarchy.Tree(session.Document);
                OpenTheWayToANewSelection(nodes);
                // Everything deeper than a folded entity is hidden, until the tree comes back to its depth.
                var hiddenBelow = int.MaxValue;
                for (var i = 0; i < nodes.Count; i++)
                {
                    var node = nodes[i];
                    if (i + 1 < nodes.Count && nodes[i + 1].Depth > node.Depth) parents.Add(node.Entity.Id);
                    // What a search finds is a plain list.
                    if (query.Length == 0)
                    {
                        if (node.Depth > hiddenBelow) continue;
                        hiddenBelow = folded.Contains(node.Entity.Id) ? node.Depth : int.MaxValue;
                    }
                    else if (!Matches(node.Entity, query)) continue;

                    shown.Add(node.Entity);
                    depths[node.Entity.Id] = query.Length == 0 ? node.Depth : 0;
                }
            }

            empty.style.display = session != null && session.Document.Entities.Count == 0 ? DisplayStyle.Flex : DisplayStyle.None;
            list.RefreshItems();
            var selected = new List<int>();
            for (var i = 0; i < shown.Count; i++)
                if (session.Selection.Contains(shown[i].Id)) selected.Add(i);
            list.SetSelectionWithoutNotify(selected);
            if (selected.Count > 0) list.ScrollToItem(selected[selected.Count - 1]);
            syncing = false;
        }

        private void OpenTheWayToANewSelection(IReadOnlyList<SceneNode> nodes)
        {
            var selection = string.Join(",", session.Selection);
            if (selection == selectionShown) return;
            selectionShown = selection;
            // The entity of every depth above the one looked at.
            var above = new List<int>();
            foreach (var node in nodes)
            {
                above.RemoveRange(node.Depth, above.Count - node.Depth);
                if (session.Selection.Contains(node.Entity.Id))
                    foreach (var parent in above) folded.Remove(parent);
                above.Add(node.Entity.Id);
            }
        }

        private void Fold(int id)
        {
            if (!folded.Remove(id)) folded.Add(id);
            Refresh();
        }

        /// <summary>Turns the row of an entity into a field for its name.</summary>
        public void BeginRename(int id)
        {
            renaming = id;
            Refresh();
            schedule.Execute(() => this.Q<TextField>("entity-rename")?.Focus());
        }

        private void EndRename(string name)
        {
            var id = renaming;
            if (id < 0) return;
            renaming = -1;
            if (name != null && name.Trim() != (session.Document.Find(id)?.Name ?? string.Empty)) Renamed?.Invoke(id, name.Trim());
            Refresh();
        }

        /// <summary>Whether a name is being typed.</summary>
        public bool Renaming => renaming >= 0;

        /// <summary>A new name was typed for an entity.</summary>
        public event Action<int, string> Renamed;

        private TextField NameField(string name)
        {
            var field = new TextField { name = "entity-rename", value = name };
            field.AddToClassList("entity-rename");
            field.RegisterCallback<KeyDownEvent>(e =>
            {
                if (e.keyCode == KeyCode.Return || e.keyCode == KeyCode.KeypadEnter) EndRename(field.value);
                else if (e.keyCode == KeyCode.Escape) EndRename(null);
                else return;
                e.StopPropagation();
            }, TrickleDown.TrickleDown);
            // Clicking elsewhere takes the name too, as long as this field is still the one in use.
            field.RegisterCallback<FocusOutEvent>(_ =>
            {
                if (field.panel != null && field.parent != null) EndRename(field.value);
            });
            return field;
        }

        private VisualElement MakeRow()
        {
            var row = new VisualElement();
            row.AddToClassList("entity-row");
            var fold = new Button { tooltip = "Show or hide the children" };
            fold.AddToClassList("entity-fold");
            fold.clicked += () => Fold((int)row.userData);
            // Not a label: the name stays the only label of a row.
            var sign = new TextElement();
            sign.AddToClassList("entity-sign");
            var image = new Image { scaleMode = ScaleMode.ScaleToFit };
            image.AddToClassList("entity-picture");
            var label = new Label();
            label.AddToClassList("row");
            row.Add(fold);
            row.Add(image);
            row.Add(sign);
            row.Add(label);
            var eye = new Button { tooltip = "Hide from the editor's view; the game is not affected" };
            eye.AddToClassList("entity-eye");
            eye.clicked += () => session.ToggleHidden((int)row.userData);
            row.Add(eye);
            row.RegisterCallback<PointerDownEvent>(e =>
            {
                if (e.button != 1) return;
                var id = (int)row.userData;
                if (!session.Selection.Contains(id)) session.Select(id);
                Menu?.Invoke((Vector2)e.position);
                e.StopPropagation();
            });
            return row;
        }

        private void Bind(VisualElement row, SceneEntity entity)
        {
            var label = row.Q<Label>(className: "row");
            var image = row.Q<Image>();
            row.userData = entity.Id;
            row.style.paddingLeft = Margin + Indent * depths[entity.Id];
            var eye = row.Q<Button>(className: "entity-eye");
            var hidden = session.IsHidden(entity.Id);
            eye.name = "eye-" + entity.Id;
            eye.text = hidden ? "○" : "◉";
            row.EnableInClassList("entity-hidden", hidden);
            row.EnableInClassList("prefab-instance", entity.Prefab != null);
            label.RemoveFromClassList("row-muted");
            var sprite = session.Document.Get(entity.Id, "flint.sprite", "Sprite")?.AsText();
            var shownPicture = sprite == null ? null : picture(sprite);
            image.Show(shownPicture);
            var sign = row.Q<TextElement>(className: "entity-sign");
            image.style.display = shownPicture == null ? DisplayStyle.None : DisplayStyle.Flex;
            sign.style.display = shownPicture == null ? DisplayStyle.Flex : DisplayStyle.None;
            sign.text = entity.Prefab != null ? "◆" : entity.Components.Any(c => c.Key.IndexOf("mesh", StringComparison.OrdinalIgnoreCase) >= 0) ? "■" : "○";
            var fold = row.Q<Button>(className: "entity-fold");
            fold.style.visibility = parents.Contains(entity.Id) ? Visibility.Visible : Visibility.Hidden;
            fold.text = folded.Contains(entity.Id) ? "▸" : "▾";
            row.Q<TextField>("entity-rename")?.RemoveFromHierarchy();
            label.style.display = renaming == entity.Id ? DisplayStyle.None : DisplayStyle.Flex;
            if (renaming == entity.Id) row.Insert(row.IndexOf(label), NameField(entity.Name));
            if (entity.Name.Length > 0) label.text = entity.Name;
            else
            {
                label.text = sprite ?? "entity";
                label.AddToClassList("row-muted");
            }

            row.tooltip = string.Join(", ", entity.Components.Select(c => session.Document.Description(c.Key).Title));
        }

        private bool Matches(SceneEntity entity, string query)
        {
            if (query.Length == 0) return true;
            bool Has(string text) => text != null && text.IndexOf(query, StringComparison.OrdinalIgnoreCase) >= 0;
            return Has(entity.Name) || Has(session.Document.Get(entity.Id, "flint.sprite", "Sprite")?.AsText())
                   || entity.Components.Any(c => Has(c.Key));
        }
    }
}
