using System;
using System.Collections.Generic;
#if UNITY_EDITOR
using UnityEditor;
#endif
using UnityEngine;
using UnityEngine.UIElements;

namespace Flint.Studio
{
    /// <summary>The kinds of tile of the open map: choose the one to paint with and say which ones are solid.</summary>
    internal sealed class TilePalette : VisualElement
    {
        private readonly Func<string, (Texture texture, Rect uv)?> picture;
        private readonly Func<IReadOnlyList<string>> sprites;

        public TilePalette(Func<string, (Texture texture, Rect uv)?> picture, Func<IReadOnlyList<string>> sprites)
        {
            this.picture = picture;
            this.sprites = sprites;
            AddToClassList("tile-palette");
            style.display = DisplayStyle.None;
        }

        /// <summary>A kind was chosen.</summary>
        public event Action<int> Chosen;
        /// <summary>The solid mark of a kind was changed.</summary>
        public event Action<int, bool> Solidity;
        /// <summary>A sprite should become a kind.</summary>
        public event Action<string> Added;

        /// <summary>The right button was pressed on a kind, at a position of the window.</summary>
        public event Action<int, Vector2> ContextRequested;

        public void Show(TilemapDocument tiles, int brush, bool visible)
        {
            style.display = visible ? DisplayStyle.Flex : DisplayStyle.None;
            Clear();
            if (!visible || tiles == null) return;
            for (var i = 0; i < tiles.Kinds.Count; i++)
            {
                var index = i;
                var kind = tiles.Kinds[i];
                var entry = new VisualElement();
                entry.AddToClassList("tile-entry");
                entry.EnableInClassList("active", i == brush);

                entry.RegisterCallback<PointerDownEvent>(e =>
                {
                    if (e.button != 1) return;
                    ContextRequested?.Invoke(index, (Vector2)e.position);
                    e.StopPropagation();
                }, TrickleDown.TrickleDown);

                var button = new Button(() => Chosen?.Invoke(index)) { tooltip = kind.Sprite + " · right click to remove" };
                button.AddToClassList("tile-button");
                var thumbnail = picture(kind.Sprite);
                if (thumbnail == null) button.text = "?";
                else
                    button.Add(new Image
                    {
                        image = thumbnail.Value.texture, uv = thumbnail.Value.uv, scaleMode = ScaleMode.ScaleToFit,
                        pickingMode = PickingMode.Ignore,
                    });
                entry.Add(button);

                var solid = new Toggle { text = "solid", tooltip = "Bodies are stopped by this tile" };
                solid.SetValueWithoutNotify(kind.Solid);
                solid.RegisterValueChangedCallback(e => Solidity?.Invoke(index, e.newValue));
                entry.Add(solid);
                Add(entry);
            }

            var add = new Button { text = "+ Tile", tooltip = "Add a sprite to the palette; double clicking one in Assets does the same" };
            add.clicked += () =>
            {
                var menu = new GenericMenu();
                foreach (var sprite in sprites())
                {
                    var name = sprite;
                    menu.AddItem(new GUIContent(name), false, () => Added?.Invoke(name));
                }

                menu.DropDown(add.worldBound);
            };
            Add(add);
        }
    }
}
