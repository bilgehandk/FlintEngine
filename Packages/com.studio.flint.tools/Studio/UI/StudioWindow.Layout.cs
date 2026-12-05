using System.Collections.Generic;
using System.Linq;
using UnityEngine;
using UnityEngine.UIElements;

namespace Flint.Studio
{
    // The panels around the scene: each place holds tabs, and a tab can be moved to another place. Remembered.
    public sealed partial class StudioWindow
    {
        private const string LayoutKey = "Flint.Studio.Layout";
        private static readonly string[] DockNames = { "dock-left", "dock-right", "dock-bottom" };

        private PanelLayout layout;
        private TabPanel[] areas;

        private TabPanel Area(PanelArea area) => areas[(int)area];

        internal static void ForgetLayout() => PlayerPrefs.DeleteKey(LayoutKey);

        private void CreateAreas()
        {
            layout = PanelLayout.Read(PlayerPrefs.GetString(LayoutKey, string.Empty));
            areas = new[] { new TabPanel { name = "area-left" }, new TabPanel { name = "area-right" }, new TabPanel { name = "area-bottom" } };
            foreach (var area in areas)
            {
                area.Shown += _ => PanelsShown();
                area.TabMenu += (panel, at) => ShowSceneMenu(PanelItems(TitleOf(panel)), at);
                area.TabDropped += Drop;
            }
        }

        private (string title, VisualElement panel)[] Panels => new (string, VisualElement)[]
        {
            ("Hierarchy", hierarchy), ("Inspector", inspector), ("Atlas", atlas), ("Performance", performance),
            ("Assets", assets), ("Animation", timeline), ("Console", console),
        };

        private VisualElement PanelCalled(string title) => Panels.First(p => p.title == title).panel;
        private string TitleOf(VisualElement panel) => Panels.First(p => p.panel == panel).title;

        // Puts every panel into its place, and keeps on show what was.
        private void ApplyLayout()
        {
            var shown = areas.Select(a => a.Current).Where(p => p != null).ToList();
            foreach (var area in areas) area.RemoveAll();
            foreach (var area in new[] { PanelArea.Left, PanelArea.Right, PanelArea.Bottom })
            foreach (var title in layout.In(area))
                Area(area).Add(title, PanelCalled(title));
            foreach (var panel in shown)
                areas.First(a => a.Holds(panel)).Show(panel);
            PanelsShown();
        }

        private bool OnShow(VisualElement panel) => areas.Any(a => a.Current == panel);

        private void PanelsShown()
        {
            if (timeline != null) timeline.Active = OnShow(timeline);
            // Measuring costs time, so it happens only while the panel is on show.
            MeasureIfShown();
        }

        /// <summary>Brings a panel on show, wherever it is.</summary>
        internal void ShowPanel(string title)
        {
            var place = layout.AreaOf(title);
            var dock = rootVisualElement.Q<Dock>(DockNames[(int)place]);
            if (dock.Hidden) dock.Toggle();
            Area(place).Show(PanelCalled(title));
        }

        /// <summary>Moves a panel to a place, before the tab at <paramref name="index"/> there or to the end.</summary>
        internal void MovePanel(string title, PanelArea to, int index = -1)
        {
            if (!layout.Move(title, to, index)) return;
            PlayerPrefs.SetString(LayoutKey, layout.Write());
            ApplyLayout();
            ShowPanel(title);
        }

        private void ResetLayout()
        {
            ForgetLayout();
            layout = new PanelLayout();
            ApplyLayout();
            foreach (var area in new[] { PanelArea.Left, PanelArea.Right, PanelArea.Bottom }) ShowPanel(layout.In(area)[0]);
        }

        private void Drop(VisualElement panel, Vector2 at)
        {
            foreach (var area in new[] { PanelArea.Left, PanelArea.Right, PanelArea.Bottom })
            {
                var place = Area(area);
                if (!place.worldBound.Contains(at)) continue;
                var index = place.IndexAt(at);
                // Released over the panels of its own place, a tab stays where it is in the row.
                if (index < 0 && place.Holds(panel)) return;
                MovePanel(TitleOf(panel), area, index);
                return;
            }
        }

        private IReadOnlyList<SceneMenuItem> PanelItems(string title)
        {
            SceneMenuItem To(PanelArea area, string where) =>
                new SceneMenuItem("Move to " + where, layout.AreaOf(title) != area, () => MovePanel(title, area));
            return new[]
            {
                To(PanelArea.Left, "the left"), To(PanelArea.Right, "the right"), To(PanelArea.Bottom, "the bottom"),
                default,
                new SceneMenuItem("Reset layout", true, ResetLayout),
            };
        }
    }
}
