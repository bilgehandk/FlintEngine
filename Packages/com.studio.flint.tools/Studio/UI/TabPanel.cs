using System.Collections.Generic;
using UnityEngine.UIElements;

namespace Flint.Studio
{
    /// <summary>Panels that share one place, chosen by the buttons above them.</summary>
    internal sealed class TabPanel : VisualElement
    {
        private readonly VisualElement bar = new VisualElement();
        private readonly VisualElement body = new VisualElement();
        private readonly List<(Button button, VisualElement panel)> tabs = new List<(Button, VisualElement)>();

        public TabPanel()
        {
            AddToClassList("panel");
            AddToClassList("tabs");
            bar.AddToClassList("tab-bar");
            body.AddToClassList("tab-body");
            Add(bar);
            Add(body);
        }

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
            bar.Add(button);
            body.Add(panel);
            tabs.Add((button, panel));
            panel.style.display = DisplayStyle.None;
            if (Current == null) Show(panel);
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
