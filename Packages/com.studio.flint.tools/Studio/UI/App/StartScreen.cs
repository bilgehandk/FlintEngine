using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
#if UNITY_EDITOR
using UnityEditor.UIElements;
#endif
using UnityEngine.UIElements;

namespace Flint.Studio
{
    /// <summary>What the application shows without a project: the projects opened lately and how to begin another.</summary>
    internal sealed class StartScreen : VisualElement
    {
        private readonly RecentProjects recent;
        private readonly string home;
        private readonly ToolbarSearchField search = new ToolbarSearchField { placeholderText = "Search projects" };
        private readonly ScrollView cards = new ScrollView();

        public StartScreen(RecentProjects recent, string home)
        {
            this.recent = recent;
            this.home = home;
            AddToClassList("start");
            Add(Text("Flint Studio", "start-title"));
            Add(Text("Make a game, or go on with one.", "start-subtitle"));
            var actions = new VisualElement();
            actions.AddToClassList("start-actions");
            var create = new Button(() => NewProject?.Invoke()) { name = "new-project", text = "New project…" };
            create.AddToClassList("accept");
            actions.Add(create);
            actions.Add(new Button(() => OpenProject?.Invoke()) { name = "open-project", text = "Open project…" });
            Add(actions);
            search.AddToClassList("start-search");
            search.RegisterValueChangedCallback(_ => Draw());
            Add(search);
            cards.AddToClassList("start-cards");
            Add(cards);
            Draw();
        }

        /// <summary>A project of the list is to be opened.</summary>
        public event Action<string> Chosen;
        /// <summary>A new project is to be made.</summary>
        public event Action NewProject;
        /// <summary>A project folder is to be chosen and opened.</summary>
        public event Action OpenProject;

        private void Draw()
        {
            cards.Clear();
            var folders = recent.Folders;
            var query = search.value ?? string.Empty;
            var found = folders.Where(f => Path.GetFileName(f).IndexOf(query, StringComparison.OrdinalIgnoreCase) >= 0).ToList();
            search.style.display = folders.Count > 0 ? DisplayStyle.Flex : DisplayStyle.None;
            if (found.Count == 0)
                cards.Add(Text(folders.Count == 0 ? "No projects yet. A new one starts with a playable scene." : "No project has that name.",
                    "start-empty"));
            foreach (var folder in found) cards.Add(Card(folder));
        }

        private VisualElement Card(string folder)
        {
            var card = new VisualElement();
            card.AddToClassList("project-card");
            var open = new Button(() => Chosen?.Invoke(folder)) { tooltip = "Open this project" };
            open.AddToClassList("project-open");
            open.Add(Text(Path.GetFileName(folder), "project-name"));
            open.Add(Text(StudioProject.ShortPath(folder, home), "project-path"));
            open.Add(Text(About(folder), "project-about"));
            card.Add(open);
            var forget = new Button(() =>
            {
                recent.Remove(folder);
                Draw();
            }) { text = "✕", tooltip = "Take it off this list; the folder stays" };
            forget.AddToClassList("project-forget");
            card.Add(forget);
            return card;
        }

        private static string About(string folder)
        {
            var version = StudioProject.UnityVersionOf(folder);
            var edited = $"edited {StudioProject.LastEdit(folder):yyyy-MM-dd HH:mm}";
            return version == null ? $"not a project · {edited}" : $"Unity {version} · {edited}";
        }

        private static Label Text(string text, string className)
        {
            var label = new Label(text) { pickingMode = PickingMode.Ignore };
            label.AddToClassList(className);
            return label;
        }
    }

    /// <summary>What a new project is called and what its first scene holds.</summary>
    internal sealed class NewProjectForm : VisualElement
    {
        private readonly TextField name = new TextField("Name") { value = "My Game" };
        private readonly DropdownField template;

        public NewProjectForm()
        {
            template = new DropdownField("First scene", SceneTemplates.All.Select(t => t.Title).ToList(),
                SceneTemplates.All.ToList().FindIndex(t => t.Id == StudioProject.FirstScene)) { name = "template" };
            var about = new Label(SceneTemplates.All[template.index].Description);
            about.AddToClassList("dialog-text");
            template.RegisterValueChangedCallback(_ => about.text = SceneTemplates.All[template.index].Description);
            Add(name);
            Add(template);
            Add(about);
        }

        public string ProjectName => name.value.Trim();

        /// <summary>The identifier of the chosen template.</summary>
        public string Template => SceneTemplates.All[template.index].Id;
    }
}
