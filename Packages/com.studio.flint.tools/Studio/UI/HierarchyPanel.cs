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
    /// <summary>The entity list: search, multi selection, and the same order the file has.</summary>
    internal sealed class HierarchyPanel : VisualElement
    {
        private readonly List<SceneEntity> shown = new List<SceneEntity>();
        private readonly ListView list;
        private readonly ToolbarSearchField search;
        private StudioSession session;
        private bool syncing;
        private readonly Func<string, (Texture texture, Rect uv)?> picture;

        public HierarchyPanel(Action add, Action<int> frame, Func<string, (Texture texture, Rect uv)?> picture)
        {
            this.picture = picture;
            AddToClassList("panel");
            var header = new VisualElement();
            header.AddToClassList("panel-header");
            header.Add(new Label("Hierarchy"));
            var spacer = new VisualElement();
            spacer.AddToClassList("spacer");
            header.Add(spacer);
            header.Add(new Button(add) { text = "+", tooltip = "Add an entity at the view center" });
            Add(header);

            search = new ToolbarSearchField { tooltip = "Filter by name, sprite or component" };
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
        }

        /// <summary>The right button was pressed on an entity, which is selected by then; the position is the window's.</summary>
        public event Action<Vector2> Menu;

        public void Show(StudioSession value)
        {
            session = value;
            Refresh();
        }

        public void Refresh()
        {
            syncing = true;
            shown.Clear();
            var query = search.value ?? string.Empty;
            if (session != null) shown.AddRange(session.Document.Entities.Where(e => Matches(e, query)));
            list.RefreshItems();
            var selected = new List<int>();
            for (var i = 0; i < shown.Count; i++)
                if (session.Selection.Contains(shown[i].Id)) selected.Add(i);
            list.SetSelectionWithoutNotify(selected);
            if (selected.Count > 0) list.ScrollToItem(selected[selected.Count - 1]);
            syncing = false;
        }

        private VisualElement MakeRow()
        {
            var row = new VisualElement();
            row.AddToClassList("entity-row");
            var image = new Image { scaleMode = ScaleMode.ScaleToFit };
            image.AddToClassList("entity-picture");
            var label = new Label();
            label.AddToClassList("row");
            row.Add(image);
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
            var label = row.Q<Label>();
            var image = row.Q<Image>();
            row.userData = entity.Id;
            var eye = row.Q<Button>(className: "entity-eye");
            var hidden = session.IsHidden(entity.Id);
            eye.name = "eye-" + entity.Id;
            eye.text = hidden ? "○" : "◉";
            row.EnableInClassList("entity-hidden", hidden);
            label.RemoveFromClassList("row-muted");
            var sprite = session.Document.Get(entity.Id, "flint.sprite", "Sprite")?.AsText();
            image.Show(sprite == null ? null : picture(sprite));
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
