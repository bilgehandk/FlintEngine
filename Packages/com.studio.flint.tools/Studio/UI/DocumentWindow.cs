using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Flint.Core;
#if UNITY_EDITOR
using UnityEditor;
using UnityEditor.UIElements;
#endif
using UnityEngine;
using UnityEngine.UIElements;

namespace Flint.Studio
{
    /// <summary>A window that shows files, which something else may change.</summary>
    internal interface IFileView
    {
        /// <summary>Files changed; <paramref name="from"/> is now <paramref name="to"/>, or gone if that is null.</summary>
        void ReadAgain(string from, string to);
    }

    /// <summary>
    /// A window that edits one file of a kind at a time: choosing, creating and saving it, undo and redo, unsaved work
    /// that survives script reloads, and a status line.
    /// </summary>
    /// <typeparam name="TDocument">The document of the file.</typeparam>
    public abstract class DocumentWindow<TDocument> : EditorWindow, IFileView where TDocument : class, IEditedDocument
    {
        void IFileView.ReadAgain(string from, string to)
        {
            if (files == null || Document == null || Document.IsDirty) return;
            if (from != null && Path.GetFullPath(path) == Path.GetFullPath(from)) path = to;
            if (path == null || !File.Exists(path)) path = Files().FirstOrDefault();
            if (path != null) Load(path, null);
            else
            {
                Document = null;
                Refresh();
            }
        }

        /// <summary>Where the files are.</summary>
        [SerializeField] private protected string folder = "Assets/Game/Source";
        // Survive script reloads, including unsaved work.
        [SerializeField] private protected string path;
        [SerializeField] private string unsaved;

        private DropdownField files;
        private ToolbarButton save, undo, redo;
        private Label status;

        /// <summary>The open document, or null.</summary>
        public TDocument Document { get; private set; }

        /// <summary>The ending of the file names, such as <c>.ui.json</c>.</summary>
        private protected abstract string Suffix { get; }
        /// <summary>The name of a new file, without the ending.</summary>
        private protected abstract string NewName { get; }
        private protected abstract TDocument CreateEmpty();
        private protected abstract TDocument OpenDocument(string file);
        private protected abstract TDocument RestoreDocument(string unsavedText, string savedText);
        /// <summary>Adds what is below the file toolbar.</summary>
        private protected abstract void BuildBody(VisualElement root, VisualElement toolbar);
        /// <summary>Shows the document again after it changed or another one was opened.</summary>
        private protected abstract void ShowDocument();

        /// <summary>Creates an empty file and opens it.</summary>
        public void New() => Leaving(() => Attempt(() =>
            {
                var file = FileToCreate();
                if (!File.Exists(file))
                {
                    var made = CreateFor(file);
                    Directory.CreateDirectory(Path.GetDirectoryName(file));
                    made.Save(file);
                }

                Load(file, null);
            }));

        /// <summary>What the choice of files calls one; <c>folder/</c> and it are the file.</summary>
        private protected virtual string Choice(string file) => Path.GetFileName(file);

        /// <summary>The empty document New writes into a file.</summary>
        private protected virtual TDocument CreateFor(string file) => CreateEmpty();

        /// <summary>The file New makes: by default the first free name. A kind with one file per folder names that one.</summary>
        private protected virtual string FileToCreate()
        {
            var file = folder + "/" + NewName + Suffix;
            for (var i = 2; File.Exists(file); i++) file = folder + "/" + NewName + "-" + i + Suffix;
            return file;
        }

        /// <inheritdoc />
        public override void SaveChanges()
        {
            Save();
            // A file that refused leaves the work unsaved.
            if (Document == null || !Document.IsDirty) base.SaveChanges();
        }

        /// <inheritdoc />
        public override void DiscardChanges()
        {
            unsaved = null;
            base.DiscardChanges();
        }

        private protected void Switch(string file)
        {
            if (file == path && Document != null) return;
            // The choice shows the file that is open until the other one really opens.
            if (Document != null) files.SetValueWithoutNotify(Choice(path));
            Leaving(() => Load(file, null));
        }

        private protected void Save()
        {
            if (Document == null) return;
            Attempt(() =>
            {
                Document.Save(path);
                Refresh();
                Report("Saved " + path);
                Saved();
            });
        }

        /// <summary>Whether something holds the document, such as a drag: undo and redo wait for it.</summary>
        private protected virtual bool Busy => false;

        private protected void Undo()
        {
            if (!Busy) Document?.Undo();
        }

        private protected void Redo()
        {
            if (!Busy) Document?.Redo();
        }

        private protected virtual List<string> Files() => Directory.Exists(folder)
            ? Directory.GetFiles(folder, "*" + Suffix).Select(p => p.Replace('\\', '/')).OrderBy(p => p, StringComparer.Ordinal).ToList()
            : new List<string>();

        private protected void Refresh()
        {
            if (files == null) return;
            unsaved = Document != null && Document.IsDirty ? Document.ToJson() : null;
            hasUnsavedChanges = unsaved != null;
            saveChangesMessage = $"{Path.GetFileName(path)} has unsaved changes.";
            save.SetEnabled(hasUnsavedChanges);
            undo.SetEnabled(Document?.CanUndo ?? false);
            redo.SetEnabled(Document?.CanRedo ?? false);
            ShowDocument();
        }

        // A refused change says why, and the window shows what the document holds again.
        private protected void Attempt(Action action)
        {
            try
            {
                action();
            }
            catch (Exception exception) when (exception is FlintAssetException || exception is IOException
                                              || exception is UnauthorizedAccessException)
            {
                Report(exception.Message, true);
                if (Document != null) ShowDocument();
            }
        }

        private protected void Report(string message, bool error = false)
        {
            if (status == null) return;
            status.text = message;
            status.EnableInClassList("error", error);
        }

        private void CreateGUI()
        {
            var root = rootVisualElement;
            root.Clear();
            root.AddToClassList("studio");
            var style = StudioShell.Style;
            if (style != null) root.styleSheets.Add(style);

            var bar = new VisualElement();
            bar.AddToClassList("toolbar");
            files = new DropdownField { name = "file", tooltip = "File" };
            files.style.width = 180;
            files.RegisterValueChangedCallback(e => Switch(folder + "/" + e.newValue));
            bar.Add(files);
            bar.Add(new Button(New) { text = "New" });
            save = new ToolbarButton(Save) { text = "Save", tooltip = "⌘S" };
            undo = new ToolbarButton(Undo) { text = "↶ Undo", tooltip = "⌘Z" };
            redo = new ToolbarButton(Redo) { text = "↷ Redo", tooltip = "⇧⌘Z" };
            bar.Add(save);
            bar.Add(undo);
            bar.Add(redo);
            var spacer = new VisualElement();
            spacer.AddToClassList("spacer");
            bar.Add(spacer);
            root.Add(bar);
            status = new Label();
            status.AddToClassList("status");
            BuildBody(root, bar);
            root.Add(status);

            if (string.IsNullOrEmpty(path) || !File.Exists(path)) path = Files().FirstOrDefault();
            if (path != null) Load(path, unsaved);
            else
            {
                Document = null;
                Refresh();
                Report("Press New to make the first file.");
            }
        }

        // Runs at once when nothing would be lost, and otherwise once the question is answered with Discard.
        private void Leaving(Action leave)
        {
            if (Document == null || !Document.IsDirty) leave();
            else StudioShell.Confirm(titleContent.text, $"Discard the unsaved changes of {Path.GetFileName(path)}?", "Discard", leave);
        }

        /// <summary>Reads the file again, after something outside the document changed it.</summary>
        private protected void Reopen(string file) => Load(file, null);

        private void Load(string file, string restore)
        {
            Attempt(() =>
            {
                var next = string.IsNullOrEmpty(restore) ? OpenDocument(file) : RestoreDocument(restore, File.ReadAllText(file));
                path = file;
                Document = next;
                Document.Changed += Refresh;
                files.choices = Files().Select(Choice).ToList();
                files.SetValueWithoutNotify(Choice(file));
                Opened();
                Refresh();
                Report("Opened " + file);
            });
        }

#if !UNITY_EDITOR
        internal override bool Shortcut(string command)
        {
            if (command == "Save") Save();
            else if (command == "Undo") Undo();
            else if (command == "Redo") Redo();
            else return false;
            return true;
        }

#endif
        /// <summary>The file was written.</summary>
        private protected virtual void Saved()
        {
        }

        /// <summary>Another document was opened; called before it is shown.</summary>
        private protected virtual void Opened()
        {
        }
    }
}
