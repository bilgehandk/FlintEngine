using System;
using System.Collections.Generic;
using System.Linq;
#if UNITY_EDITOR
using UnityEditor;
using UnityEditor.UIElements;
#endif
using UnityEngine;
using UnityEngine.UIElements;

namespace Flint.Studio
{
    /// <summary>
    /// The content of the source folder. Drag a sprite into the scene or double click it; double click a scene to open
    /// it; drop PNG files from the desktop to import them.
    /// </summary>
    internal sealed class AssetsPanel : VisualElement
    {
        private const float DragStart = 6;
        private const string SizeKey = "Flint.Studio.AssetSize";

        private readonly ToolbarSearchField search = new ToolbarSearchField { tooltip = "Filter assets by name", placeholderText = "Search assets" };
        private readonly DropdownField kind;
        private readonly ScrollView grid = new ScrollView();
        private readonly Func<string, (Texture texture, Rect uv)?> picture;
        private IReadOnlyList<AssetEntry> all = new AssetEntry[0];
        private readonly Slider thumbnail;
        private Label ghost;
        private readonly Label info;
        private readonly Label empty;
        // The path of the chosen asset, or null.
        private string selected;
        private Vector2 pressed;
        private bool dragging;

        public AssetsPanel(Func<string, (Texture texture, Rect uv)?> picture)
        {
            this.picture = picture;
            AddToClassList("assets");
            var header = new VisualElement();
            header.AddToClassList("panel-header");
            var title = new Label("Assets");
            title.AddToClassList("panel-title");
            header.Add(title);
            kind = new DropdownField(new[] { "All" }.Concat(Enum.GetNames(typeof(AssetKind))).ToList(), 0) { name = "asset-kind" };
            kind.RegisterValueChangedCallback(_ => Draw());
            header.Add(kind);
            search.RegisterValueChangedCallback(_ => Draw());
            search.style.flexGrow = 1;
            header.Add(search);
            var size = new Slider(36, 144) { name = "asset-size", value = PlayerPrefs.GetFloat(SizeKey, 56), tooltip = "Size of the pictures" };
            size.AddToClassList("asset-size");
            size.RegisterValueChangedCallback(e =>
            {
                PlayerPrefs.SetFloat(SizeKey, e.newValue);
                Draw();
            });
            thumbnail = size;
            header.Add(size);
            Add(header);
            var slicing = new VisualElement();
            slicing.AddToClassList("slice-bar");
            slicing.style.display = DisplayStyle.None;
            header.Add(new Button(() => slicing.style.display = slicing.resolvedStyle.display == DisplayStyle.None ? DisplayStyle.Flex : DisplayStyle.None)
                { name = "slice-toggle", text = "Slice…", tooltip = "Cut a sprite sheet into sprites" });
            CellWidth = new IntegerField("Cell") { name = "slice-width", value = 16, tooltip = "Width of one cell of a sprite sheet, in pixels" };
            CellHeight = new IntegerField("×") { name = "slice-height", value = 16, tooltip = "Height of one cell, in pixels" };
            slicing.Add(CellWidth);
            slicing.Add(CellHeight);
            slicing.Add(new Button(() => Slice?.Invoke()) { name = "slice-sheet", text = "Slice sheet…", tooltip = "Cut a PNG that holds a grid of sprites into single sprites" });
            Add(slicing);
            grid.contentContainer.AddToClassList("asset-grid");
            grid.style.flexGrow = 1;
            Add(grid);
            empty = new Label("No assets match. Clear the search or choose All.") { name = "asset-empty" };
            empty.AddToClassList("asset-empty");
            empty.style.display = DisplayStyle.None;
            Add(empty);
            info = new Label { name = "asset-info" };
            info.AddToClassList("asset-info");
            info.style.display = DisplayStyle.None;
            Add(info);

#if UNITY_EDITOR
            RegisterCallback<DragUpdatedEvent>(_ => DragAndDrop.visualMode = DragAndDropVisualMode.Copy);
            RegisterCallback<DragPerformEvent>(_ =>
            {
                DragAndDrop.AcceptDrag();
                Import?.Invoke(DragAndDrop.paths);
            });
#endif
        }

        /// <summary>A sprite or a prefab was released at a window position.</summary>
        public event Action<AssetEntry, Vector2> Dropped;
        /// <summary>An asset was double clicked.</summary>
        public event Action<AssetEntry> Chosen;

        /// <summary>What a double click on an entry does.</summary>
        internal void Choose(AssetEntry entry) => Chosen?.Invoke(entry);
        /// <summary>A sprite sheet is to be chosen and cut.</summary>
        public event Action Slice;
        /// <summary>Width of a cell of a sheet to cut.</summary>
        public IntegerField CellWidth { get; }
        /// <summary>Height of a cell of a sheet to cut.</summary>
        public IntegerField CellHeight { get; }
        /// <summary>Files were dropped from outside.</summary>
        public event Action<string[]> Import;

        /// <summary>The entries that pass the filter.</summary>
        public IReadOnlyList<AssetEntry> Shown { get; private set; } = new AssetEntry[0];

        public void Show(IReadOnlyList<AssetEntry> entries)
        {
            all = entries;
            Draw();
        }

        private void Draw()
        {
            var only = kind.index > 0 ? (AssetKind?)(kind.index - 1) : null;
            Shown = AssetCatalog.Filter(all, search.value, only);
            rename = null;
            grid.Clear();
            foreach (var entry in Shown) grid.Add(Tile(entry));
            empty.style.display = Shown.Any() ? DisplayStyle.None : DisplayStyle.Flex;
            grid.style.display = Shown.Any() ? DisplayStyle.Flex : DisplayStyle.None;
            if (Shown.All(e => e.Path + e.Name != selected)) info.style.display = DisplayStyle.None;
        }

        private void Select(VisualElement tile, AssetEntry entry)
        {
            foreach (var other in grid.Query(className: "selected").ToList()) other.RemoveFromClassList("selected");
            tile.AddToClassList("selected");
            // Sprites of one atlas share its path.
            selected = entry.Path + entry.Name;
            info.text = $"{entry.Name}  ·  {entry.Kind}  ·  {entry.Path}" + (entry.Problem == null ? string.Empty : "  ·  " + entry.Problem);
            info.style.display = DisplayStyle.Flex;
        }

        /// <summary>Another name was typed for an asset.</summary>
        public event Action<AssetEntry, string> Renamed;

        private TextField rename;

        /// <summary>Puts a field in the place of the name of a shown asset: Return takes it, Escape leaves it.</summary>
        internal void BeginRename(AssetEntry entry)
        {
            EndRename();
            var index = Shown.ToList().IndexOf(entry);
            if (index < 0) return;
            var tile = grid[index];
            var name = tile.Q<Label>(className: "asset-name");
            var field = new TextField { name = "asset-rename" };
            field.SetValueWithoutNotify(entry.Name);
            field.AddToClassList("asset-rename");
            field.style.width = name.style.width;
            name.style.display = DisplayStyle.None;
            tile.Add(field);
            rename = field;
            field.RegisterCallback<KeyDownEvent>(e =>
            {
                if (rename != field) return;
                var take = e.keyCode == KeyCode.Return || e.keyCode == KeyCode.KeypadEnter;
                if (!take && e.keyCode != KeyCode.Escape) return;
                e.StopPropagation();
                var typed = field.value.Trim();
                EndRename();
                if (take && typed != entry.Name) Renamed?.Invoke(entry, typed);
            }, TrickleDown.TrickleDown);
            // Going elsewhere leaves the name as it was.
            field.RegisterCallback<FocusOutEvent>(_ =>
            {
                if (rename == field) EndRename();
            });
            field.schedule.Execute(() =>
            {
                grid.ScrollTo(tile);
                field.Focus();
                field.SelectAll();
            });
        }

        private void EndRename()
        {
            var field = rename;
            rename = null;
            if (field == null) return;
            var name = field.parent?.Q<Label>(className: "asset-name");
            if (name != null) name.style.display = DisplayStyle.Flex;
            field.RemoveFromHierarchy();
        }

        /// <summary>The right button was pressed on an asset, at a position of the window.</summary>
        public event Action<AssetEntry, Vector2> ContextRequested;

        private VisualElement Tile(AssetEntry entry)
        {
            var tile = new VisualElement { tooltip = entry.Problem ?? $"{entry.Kind}: {entry.Path}" };
            tile.AddToClassList("asset-tile");
            var side = this.thumbnail.value;
            tile.style.width = side + 20;
            tile.style.height = side + 36;
            var thumbnail = entry.Picture == null ? null : picture(entry.Picture);
            if (thumbnail != null)
            {
                var image = new Image { image = thumbnail.Value.texture, uv = thumbnail.Value.uv, scaleMode = ScaleMode.ScaleToFit };
                image.AddToClassList("asset-picture");
                image.style.width = image.style.height = side;
                tile.Add(image);
            }
            else
            {
                var icon = new Label(entry.Problem != null ? "⚠" : Icon(entry.Kind));
                icon.AddToClassList("asset-picture");
                icon.style.width = icon.style.height = side;
                tile.Add(icon);
            }

            if (entry.Path + entry.Name == selected) tile.AddToClassList("selected");
            var name = new Label(entry.Name);
            name.AddToClassList("asset-name");
            name.style.width = side + 16;
            tile.Add(name);
            foreach (var child in tile.Children()) child.pickingMode = PickingMode.Ignore;

            tile.RegisterCallback<PointerDownEvent>(e =>
            {
                // The pointer in the field of a new name chooses text.
                if (rename != null && tile.Contains(rename) && rename.worldBound.Contains(e.position)) return;
                if (e.button == 1)
                {
                    Select(tile, entry);
                    ContextRequested?.Invoke(entry, (Vector2)e.position);
                    e.StopPropagation();
                    return;
                }

                if (e.button != 0) return;
                Select(tile, entry);
                if (e.clickCount == 2)
                {
                    Chosen?.Invoke(entry);
                    return;
                }

                pressed = (Vector2)e.position;
                dragging = false;
                tile.CapturePointer(e.pointerId);
            });
            tile.RegisterCallback<PointerMoveEvent>(e =>
            {
                if (!tile.HasPointerCapture(e.pointerId) || entry.Kind != AssetKind.Sprite && entry.Kind != AssetKind.Prefab
                    && entry.Kind != AssetKind.Model) return;
                if (!dragging && Vector2.Distance((Vector2)e.position, pressed) < DragStart) return;
                if (!dragging)
                {
                    dragging = true;
                    ghost = new Label(entry.Name) { pickingMode = PickingMode.Ignore };
                    ghost.AddToClassList("ghost");
                    panel.visualTree.Add(ghost);
                }

                ghost.style.left = e.position.x + 10;
                ghost.style.top = e.position.y + 8;
            });
            tile.RegisterCallback<PointerUpEvent>(e =>
            {
                if (!tile.HasPointerCapture(e.pointerId)) return;
                tile.ReleasePointer(e.pointerId);
                if (dragging) Dropped?.Invoke(entry, (Vector2)e.position);
                EndDrag();
            });
            tile.RegisterCallback<PointerCaptureOutEvent>(_ => EndDrag());
            return tile;
        }

        private static string Icon(AssetKind kind) =>
            kind == AssetKind.Scene ? "▦" : kind == AssetKind.Animation ? "▶" : kind == AssetKind.Font ? "Aa"
            : kind == AssetKind.Model ? "■" : kind == AssetKind.Effect ? "✦" : kind == AssetKind.Interface ? "▣" : kind == AssetKind.Prefab ? "◆" : "▤";

        private void EndDrag()
        {
            dragging = false;
            ghost?.RemoveFromHierarchy();
            ghost = null;
        }
    }
}
