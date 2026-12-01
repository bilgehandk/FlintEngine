using System;
using System.Collections.Generic;
using System.Linq;
using Flint.Core;
using Flint.Host;
using UnityEngine.UIElements;

namespace Flint.Studio
{
    /// <summary>
    /// The open scene against the budgets of a device: what the chosen screen sees when the game's camera starts.
    /// </summary>
    internal sealed class PerfPanel : VisualElement
    {
        private const string Auto = "Budgets of the screen";

        private readonly Func<(StudioSession session, ScenePreview preview, DeviceScreen screen, Rect2D? view)> read;
        private readonly DropdownField target = new DropdownField(
            new List<string> { Auto, "Phone budgets", "Desktop budgets" }, 0) { name = "perf-target" };
        private readonly Label title = new Label { name = "perf-title" };
        private readonly VisualElement rows = new VisualElement();

        public PerfPanel(Func<(StudioSession session, ScenePreview preview, DeviceScreen screen, Rect2D? view)> read)
        {
            this.read = read;
            AddToClassList("panel");
            var scroll = new ScrollView();
            scroll.AddToClassList("tab-scroll");
            Add(scroll);
            target.RegisterValueChangedCallback(_ => Refresh());
            scroll.Add(target);
            title.AddToClassList("report");
            scroll.Add(title);
            scroll.Add(rows);
            var note = new Label("Estimated from the scene file: what game code creates while playing is not counted. "
                                 + "Overdraw counts whole sprite rectangles.");
            note.AddToClassList("hint");
            scroll.Add(note);
        }

        /// <summary>Measures the scene again.</summary>
        public void Refresh()
        {
            rows.Clear();
            var (session, preview, screen, view) = read();
            if (session == null || preview == null)
            {
                title.text = "There is no scene to measure.";
                return;
            }

            // Without a chosen frame, a common desktop screen stands in.
            if (screen == null)
            {
                screen = DeviceScreen.Find("desktop-1080p");
                view = screen.View(session.CameraCenter, ScenePlayApp.FollowHalfHeight, false);
            }

            var profile = target.index == 1 ? PerfProfile.Phone : target.index == 2 ? PerfProfile.Desktop : PerfProfile.For(screen.Kind);
            title.text = $"{screen.Title} · {profile.Title} budgets";
            var load = preview.Measure(session.Document, view.Value, session.Tiles, profile == PerfProfile.Phone);
            foreach (var line in PerfReport.Judge(load, profile)) rows.Add(Row(line));
        }

        private static VisualElement Row(in PerfLine line)
        {
            var row = new VisualElement();
            row.AddToClassList("perf-row");
            row.AddToClassList("perf-" + line.State.ToString().ToLowerInvariant());
            var top = new VisualElement();
            top.AddToClassList("perf-top");
            var name = new Label(line.Label);
            var value = new Label($"{line.Value} / {line.Budget}");
            value.AddToClassList("perf-value");
            top.Add(name);
            top.Add(value);
            row.Add(top);
            if (line.Advice.Length > 0)
            {
                var advice = new Label(line.Advice);
                advice.AddToClassList("perf-advice");
                row.Add(advice);
            }

            return row;
        }
    }
}
