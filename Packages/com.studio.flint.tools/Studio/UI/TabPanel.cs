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

        /// <summary>The panel on show.</summary>
        public VisualElement Current { get; private set; }

        public void Add(string title, VisualElement panel)
        {
            var button = new Button(() => Show(panel)) { text = title };
            button.AddToClassList("tab");
            bar.Add(button);
            body.Add(panel);
            tabs.Add((button, panel));
            panel.style.display = DisplayStyle.None;
            if (Current == null) Show(panel);
        }

        public void Show(VisualElement panel)
        {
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
