using System;
using System.Collections.Generic;
using System.Linq;

namespace Flint.Studio
{
    /// <summary>A menu of the menu bar.</summary>
    public sealed class StudioMenu
    {
        private readonly string[] items;

        internal StudioMenu(string title, params string[] items)
        {
            Title = title;
            this.items = items;
        }

        /// <summary>What the bar shows.</summary>
        public string Title { get; }

        /// <summary>
        /// The command names of this menu in order, out of <paramref name="commands"/>; null stands for a dividing line.
        /// </summary>
        public IReadOnlyList<string> Commands(IReadOnlyList<string> commands) => items.SelectMany(item =>
            item == null || !item.EndsWith("*", StringComparison.Ordinal)
                ? new[] { item }
                // "New scene: *" stands for every command that starts so.
                : commands.Where(name => name.StartsWith(item.Substring(0, item.Length - 1), StringComparison.Ordinal))).ToList();
    }

    /// <summary>How the commands of the editor are arranged in its menus.</summary>
    public static class StudioMenus
    {
        /// <summary>The menu bar.</summary>
        public static readonly IReadOnlyList<StudioMenu> All = new[]
        {
            new StudioMenu("File", "New scene: *", null, "Save", "Save all", "Reload scene from disk", "Close scene", null, "Import picture…", "Slice sprite sheet…", "Add sound…", "Add music…", "Reload sprites",
                null, "Play", "Run game"),
            new StudioMenu("Edit", "Undo", "Redo", null, "Cut", "Copy", "Paste", null, "Rename", "Duplicate", "Delete", "Select all entities",
                null, "Restore deleted asset"),
            new StudioMenu("Entity", "Add entity", "Save as prefab", "Apply to prefab", "Revert to prefab", "Unpack prefab", null, "Parent selection", "Unparent", null, "Hide selection",
                "Show all hidden"),
            new StudioMenu("Tools", "Tool: *"),
            new StudioMenu("View", "Show scene view", "Show game view", null, "Frame selection", "Frame whole scene", "Frame screen", "View: 3D", null, "Toggle hierarchy", "Toggle inspector",
                "Toggle assets", null, "Show inspector", "Show performance", "Show atlas", "Show assets", "Show animation", "Show console",
                null, "Distraction free", "Reset layout"),
            new StudioMenu("Window", "Open animation editor", "Open effect editor", "Open UI designer", "Open table editor", "Open script editor", "Open sorting layers", "Open mixer", "Open input map", null, "Keyboard shortcuts"),
        };

        /// <summary>The commands of the menu that opens on an entity; null stands for a dividing line.</summary>
        public static readonly IReadOnlyList<string> Entity = new[]
            { "Rename", "Cut", "Copy", "Paste", "Duplicate", "Delete", null, "Parent selection", "Unparent", null, "Frame selection", "Save as prefab", "Apply to prefab",
              "Revert to prefab", "Unpack prefab", null, "Hide selection", "Show all hidden" };
    }
}
