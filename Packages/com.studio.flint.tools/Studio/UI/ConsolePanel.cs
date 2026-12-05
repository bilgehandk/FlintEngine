using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UIElements;

namespace Flint.Studio
{
    /// <summary>The console: what the editor said and what was logged, filtered by level and text.</summary>
    internal sealed class ConsolePanel : VisualElement
    {
        private readonly ConsoleLog log;
        private readonly List<ConsoleEntry> shown = new List<ConsoleEntry>();
        private readonly Toggle infos, warnings, errors;
        private readonly TextField search;
        private readonly ListView list;
        private readonly Label detail;
        private bool waiting;

        public ConsolePanel(ConsoleLog log)
        {
            this.log = log;
            AddToClassList("console");
            var bar = new VisualElement();
            bar.AddToClassList("console-bar");
            bar.Add(new Button(log.Clear) { name = "console-clear", text = "Clear" });
            infos = Level("console-info");
            warnings = Level("console-warnings");
            errors = Level("console-errors");
            search = new TextField { name = "console-search", tooltip = "Show messages that hold this text" };
            search.AddToClassList("console-search");
            search.textEdition.placeholder = "Search messages";
            search.RegisterValueChangedCallback(_ => Refresh());
            bar.Add(infos);
            bar.Add(warnings);
            bar.Add(errors);
            bar.Add(search);
            Add(bar);

            list = new ListView(shown, 18, () => new Label(), (element, i) =>
            {
                var label = (Label)element;
                var entry = shown[i];
                label.AddToClassList("row");
                label.text = (entry.Repeats > 1 ? $"({entry.Repeats}) " : string.Empty) + FirstLine(entry.Message);
                label.EnableInClassList("console-error", entry.Level == ConsoleLevel.Error);
                label.EnableInClassList("console-warning", entry.Level == ConsoleLevel.Warning);
            }) { name = "console-list" };
            list.AddToClassList("console-list");
            list.selectionChanged += _ => ShowDetail();
            Add(list);
            detail = new Label { name = "console-detail" };
            detail.selection.isSelectable = true;
            detail.AddToClassList("console-detail");
            Add(detail);

            // Messages may come many at a time, or while the interface is being laid out.
            log.Changed += () =>
            {
                if (waiting) return;
                waiting = true;
                schedule.Execute(Refresh);
            };
            Refresh();
        }

        public void Refresh()
        {
            waiting = false;
            infos.text = $"Info {log.Count(ConsoleLevel.Info)}";
            warnings.text = $"Warnings {log.Count(ConsoleLevel.Warning)}";
            errors.text = $"Errors {log.Count(ConsoleLevel.Error)}";
            shown.Clear();
            shown.AddRange(log.Filter(infos.value, warnings.value, errors.value, search.value));
            list.RefreshItems();
            if (shown.Count > 0) list.ScrollToItem(shown.Count - 1);
            ShowDetail();
        }

        private void ShowDetail()
        {
            var entry = list.selectedIndex >= 0 && list.selectedIndex < shown.Count ? shown[list.selectedIndex] : null;
            detail.text = entry == null ? string.Empty : (entry.Message + "\n" + entry.Detail).Trim();
            detail.style.display = entry == null ? DisplayStyle.None : DisplayStyle.Flex;
        }

        private Toggle Level(string name)
        {
            var toggle = new Toggle { name = name, value = true };
            toggle.AddToClassList("console-level");
            toggle.RegisterValueChangedCallback(_ => Refresh());
            return toggle;
        }

        private static string FirstLine(string text)
        {
            var end = text.IndexOf('\n');
            return end < 0 ? text : text.Substring(0, end);
        }
    }
}
