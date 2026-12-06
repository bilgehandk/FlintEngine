using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using UnityEngine.UIElements;

namespace Flint.Studio
{
    /// <summary>
    /// Chooses a folder, or a file of one kind, where there is no dialog of the operating system to ask: type a path, or
    /// walk the folders.
    /// </summary>
    internal sealed class FileChooser : VisualElement
    {
        private readonly string ending;
        private readonly TextField path = new TextField { name = "path", isDelayed = true };
        private readonly ScrollView list = new ScrollView { name = "entries" };

        /// <param name="start">The folder shown first.</param>
        /// <param name="ending">The ending of the files to choose from, or null to choose a folder.</param>
        /// <param name="chosen">Receives what was chosen.</param>
        public FileChooser(string start, string ending, Action<string> chosen)
        {
            this.ending = ending;
            AddToClassList("chooser");
            var top = new VisualElement();
            top.AddToClassList("chooser-top");
            top.Add(new Button(Up) { text = "↑ Up" });
            path.style.flexGrow = 1;
            path.RegisterValueChangedCallback(e => Show(e.newValue));
            top.Add(path);
            Add(top);
            list.style.flexGrow = 1;
            Add(list);
            if (ending == null) Add(new Button(() => chosen(path.value)) { name = "choose", text = "Choose this folder" });
            Chosen = chosen;
            Show(start);
        }

        private Action<string> Chosen { get; }

        /// <summary>The folders in <paramref name="folder"/>, in name order, without hidden ones.</summary>
        public static IReadOnlyList<string> Folders(string folder) => Listing(() => Directory.GetDirectories(folder));

        /// <summary>The files in <paramref name="folder"/> that end in <paramref name="ending"/>; none when it is null.</summary>
        public static IReadOnlyList<string> Files(string folder, string ending) => ending == null
            ? Array.Empty<string>()
            : Listing(() => Directory.GetFiles(folder).Where(f => ending.Split(',').Any(e => f.EndsWith(e, StringComparison.OrdinalIgnoreCase))));

        private static IReadOnlyList<string> Listing(Func<IEnumerable<string>> entries)
        {
            try
            {
                return entries().Where(e => !Path.GetFileName(e).StartsWith(".", StringComparison.Ordinal))
                    .OrderBy(Path.GetFileName, StringComparer.OrdinalIgnoreCase).ToList();
            }
            catch (Exception exception) when (exception is IOException || exception is UnauthorizedAccessException)
            {
                // A folder that is gone or closed to us has nothing to show.
                return Array.Empty<string>();
            }
        }

        private void Up()
        {
            var parent = Directory.GetParent(path.value);
            if (parent != null) Show(parent.FullName);
        }

        private void Show(string folder)
        {
            path.SetValueWithoutNotify(folder);
            list.Clear();
            foreach (var entry in Folders(folder))
            {
                var open = entry;
                list.Add(Row("▸ " + Path.GetFileName(entry), () => Show(open)));
            }

            foreach (var entry in Files(folder, ending))
            {
                var file = entry;
                list.Add(Row(Path.GetFileName(entry), () => Chosen(file)));
            }
        }

        private static Button Row(string text, Action clicked)
        {
            var row = new Button(clicked) { text = text };
            row.AddToClassList("chooser-row");
            return row;
        }
    }
}
