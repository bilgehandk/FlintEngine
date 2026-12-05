using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UIElements;

namespace Flint.Studio
{
    /// <summary>A list found by typing a few letters and taken with Return: every command on ⌘K, or a set of choices.</summary>
    internal sealed class CommandPalette : VisualElement
    {
        private readonly Func<IReadOnlyList<StudioCommand>> commands;
        private readonly TextField query = new TextField();
        private readonly ScrollView rows = new ScrollView();
        private IReadOnlyList<StudioCommand> found = new StudioCommand[0];
        private int active;

        public CommandPalette(Func<IReadOnlyList<StudioCommand>> commands, string hint = "Type a command")
        {
            this.commands = commands;
            query.textEdition.placeholder = hint;
            AddToClassList("palette-shade");
            var box = new VisualElement();
            box.AddToClassList("palette");
            box.Add(query);
            box.Add(rows);
            Add(box);
            style.display = DisplayStyle.None;
            query.RegisterValueChangedCallback(_ => Search());
            query.RegisterCallback<KeyDownEvent>(Key, TrickleDown.TrickleDown);
            RegisterCallback<PointerDownEvent>(e =>
            {
                if (e.target == this) Close();
            });
        }

        public bool IsOpen => resolvedStyle.display == DisplayStyle.Flex;

        public void Open()
        {
            style.display = DisplayStyle.Flex;
            query.SetValueWithoutNotify(string.Empty);
            Search();
            schedule.Execute(() => query.Focus());
        }

        public void Close() => style.display = DisplayStyle.None;

        private void Search()
        {
            found = CommandSearch.Find(commands(), query.value);
            active = 0;
            Draw();
        }

        private void Draw()
        {
            rows.Clear();
            for (var i = 0; i < found.Count; i++)
            {
                var command = found[i];
                var row = new VisualElement();
                row.AddToClassList("palette-row");
                row.EnableInClassList("active", i == active);
                row.EnableInClassList("disabled", !command.CanRun());
                row.Add(new Label(command.Name));
                var spacer = new VisualElement();
                spacer.AddToClassList("spacer");
                row.Add(spacer);
                row.Add(new Label(command.Shortcut));
                row.RegisterCallback<PointerDownEvent>(_ => Run(command));
                rows.Add(row);
            }
        }

        private void Key(KeyDownEvent e)
        {
            if (e.keyCode == KeyCode.Escape) Close();
            else if (e.keyCode == KeyCode.DownArrow || e.keyCode == KeyCode.UpArrow)
            {
                if (found.Count > 0) active = (active + (e.keyCode == KeyCode.DownArrow ? 1 : found.Count - 1)) % found.Count;
                Draw();
                if (active < rows.childCount) rows.ScrollTo(rows[active]);
            }
            else if (e.keyCode == KeyCode.Return || e.keyCode == KeyCode.KeypadEnter)
            {
                if (active < found.Count) Run(found[active]);
            }
            else return;

            e.StopPropagation();
        }

        private void Run(StudioCommand command)
        {
            if (!command.CanRun()) return;
            Close();
            command.Run();
        }
    }
}
