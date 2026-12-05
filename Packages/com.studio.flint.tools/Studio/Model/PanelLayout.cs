using System;
using System.Collections.Generic;
using System.Linq;

namespace Flint.Studio
{
    /// <summary>The places around the scene view that hold panels.</summary>
    public enum PanelArea
    {
        /// <summary>Left of the scene.</summary>
        Left,
        /// <summary>Right of the scene.</summary>
        Right,
        /// <summary>Under the scene.</summary>
        Bottom,
    }

    /// <summary>Which panel of the editor is in which place, and in what order.</summary>
    public sealed class PanelLayout
    {
        private static readonly (PanelArea area, string[] panels)[] AsItComes =
        {
            (PanelArea.Left, new[] { "Hierarchy" }),
            (PanelArea.Right, new[] { "Inspector", "Atlas", "Performance" }),
            (PanelArea.Bottom, new[] { "Assets", "Animation", "Console" }),
        };

        private readonly List<string>[] areas = { new List<string>(), new List<string>(), new List<string>() };

        /// <summary>The layout the editor starts with.</summary>
        public PanelLayout()
        {
            foreach (var (area, panels) in AsItComes) areas[(int)area].AddRange(panels);
        }

        /// <summary>The panels of a place, in order.</summary>
        public IReadOnlyList<string> In(PanelArea area) => areas[(int)area];

        /// <summary>The place of a panel.</summary>
        public PanelArea AreaOf(string panel) => (PanelArea)Array.FindIndex(areas, list => list.Contains(panel));

        /// <summary>
        /// Puts a panel into a place, before the panel now at <paramref name="index"/> there, or at the end. Says
        /// whether anything changed.
        /// </summary>
        public bool Move(string panel, PanelArea area, int index = -1)
        {
            var before = Write();
            var from = areas[(int)AreaOf(panel)];
            var to = areas[(int)area];
            if (index < 0 || index > to.Count) index = to.Count;
            if (from == to && from.IndexOf(panel) < index) index--;
            from.Remove(panel);
            to.Insert(index, panel);
            return Write() != before;
        }

        /// <summary>The layout as one line of text.</summary>
        public string Write() => string.Join(";", AsItComes.Select(a => a.area + ":" + string.Join(",", areas[(int)a.area])));

        /// <summary>
        /// The layout of a text that <see cref="Write"/> gave. Panels it does not know are left out and panels it
        /// misses are put where they come, so every panel is somewhere whatever the text holds.
        /// </summary>
        public static PanelLayout Read(string text)
        {
            var layout = new PanelLayout();
            var missing = new List<string>(AsItComes.SelectMany(a => a.panels));
            var read = new[] { new List<string>(), new List<string>(), new List<string>() };
            foreach (var part in (text ?? string.Empty).Split(';'))
            {
                var halves = part.Split(':');
                if (halves.Length != 2 || !Enum.TryParse(halves[0], out PanelArea area) || !Enum.IsDefined(typeof(PanelArea), area)) continue;
                foreach (var panel in halves[1].Split(','))
                    if (missing.Remove(panel)) read[(int)area].Add(panel);
            }

            foreach (var (area, panels) in AsItComes) read[(int)area].AddRange(panels.Where(missing.Contains));
            for (var i = 0; i < read.Length; i++)
            {
                layout.areas[i].Clear();
                layout.areas[i].AddRange(read[i]);
            }

            return layout;
        }
    }
}
