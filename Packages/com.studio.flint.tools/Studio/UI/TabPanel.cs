using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UIElements;

namespace Flint.Studio
{
    /// <summary>Panels that share one place, chosen by the buttons above them.</summary>
    internal sealed class TabPanel : VisualElement
    {
        private readonly VisualElement bar = new VisualElement();
        private readonly VisualElement body = new VisualElement();
        private readonly List<(Button button, VisualElement panel)> tabs = new List<(Button, VisualElement)>();

        private readonly Label empty = new Label("No panels here.\nDrag a tab to this place, or right click one.") { name = "area-empty" };
        // A press that moves less is a click.
        private const float DragStart = 8;

        public TabPanel()
        {
            AddToClassList("panel");
            AddToClassList("tabs");
            bar.AddToClassList("tab-bar");
            body.AddToClassList("tab-body");
            Add(bar);
            Add(body);
            empty.AddToClassList("area-empty");
            Add(empty);
        }

        /// <summary>The right button was pressed on the tab of a panel, at a position of the window.</summary>
        public event System.Action<VisualElement, Vector2> TabMenu;

        /// <summary>The tab of a panel was dragged and released, at a position of the window.</summary>
        public event System.Action<VisualElement, Vector2> TabDropped;

        /// <summary>The panel on show was changed.</summary>
        public event System.Action<VisualElement> Shown;

        /// <summary>Whether only the tabs are on show.</summary>
        public bool Folded { get; private set; }

        /// <summary>The panel on show.</summary>
        public VisualElement Current { get; private set; }

        public void Add(string title, VisualElement panel)
        {
            var button = new Button(() => Choose(panel)) { text = title };
            button.AddToClassList("tab");
            Drag(button, panel);
            bar.Add(button);
            body.Add(panel);
            tabs.Add((button, panel));
            panel.style.display = DisplayStyle.None;
            empty.style.display = DisplayStyle.None;
            if (Current == null) Show(panel);
        }

        /// <summary>Takes every panel out.</summary>
        public void RemoveAll()
        {
            foreach (var (button, panel) in tabs)
            {
                button.RemoveFromHierarchy();
                panel.RemoveFromHierarchy();
            }

            tabs.Clear();
            Current = null;
            empty.style.display = DisplayStyle.Flex;
        }

        /// <summary>Whether a panel is one of these.</summary>
        public bool Holds(VisualElement panel) => tabs.Exists(t => t.panel == panel);

        /// <summary>The place in the row before which something released at a window position belongs; -1 for the end.</summary>
        public int IndexAt(Vector2 at)
        {
            if (!bar.worldBound.Contains(at)) return -1;
            return tabs.FindIndex(t => at.x < t.button.worldBound.center.x);
        }

        // The button holds the pointer from the press on, so it sees the release wherever that is.
        private void Drag(Button button, VisualElement panel)
        {
            var pressed = default(Vector2);
            var down = false;
            var dragged = false;
            button.RegisterCallback<PointerDownEvent>(e =>
            {
                if (e.button == 1)
                {
                    TabMenu?.Invoke(panel, (Vector2)e.position);
                    e.StopPropagation();
                    return;
                }

                down = e.button == 0;
                dragged = false;
                pressed = (Vector2)e.position;
            }, TrickleDown.TrickleDown);
            button.RegisterCallback<PointerMoveEvent>(e =>
            {
                if (!down || dragged || Vector2.Distance((Vector2)e.position, pressed) < DragStart) return;
                dragged = true;
                button.AddToClassList("dragged");
            }, TrickleDown.TrickleDown);
            button.RegisterCallback<PointerUpEvent>(e =>
            {
                var drop = down && dragged;
                down = dragged = false;
                button.RemoveFromClassList("dragged");
                if (drop) TabDropped?.Invoke(panel, (Vector2)e.position);
            }, TrickleDown.TrickleDown);
        }

        /// <summary>Whether a click on the tab of the panel on show folds the panels away, leaving the tabs.</summary>
        public bool Foldable { get; set; }

        /// <summary>The tabs were folded down or unfolded.</summary>
        public event System.Action<bool> FoldChanged;

        private void Choose(VisualElement panel)
        {
            if (Foldable && panel == Current && !Folded) Fold(true);
            else Show(panel);
        }

        private void Fold(bool folded)
        {
            if (Folded == folded) return;
            Folded = folded;
            body.style.display = folded ? DisplayStyle.None : DisplayStyle.Flex;
            EnableInClassList("folded", folded);
            FoldChanged?.Invoke(folded);
        }

        /// <summary>Shows a panel, unfolding the tabs when they are folded.</summary>
        public void Show(VisualElement panel)
        {
            Fold(false);
            Current = panel;
            foreach (var (button, other) in tabs)
            {
                button.EnableInClassList("active", other == panel);
                other.style.display = other == panel ? DisplayStyle.Flex : DisplayStyle.None;
            }

            Shown?.Invoke(panel);
        }
    }
}
