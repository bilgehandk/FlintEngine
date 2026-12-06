using System;

namespace Flint.Studio
{
    /// <summary>A file being edited: what a document window needs to show, undo and save it.</summary>
    public interface IEditedDocument
    {
        /// <summary>The document was changed, undone or redone.</summary>
        event Action Changed;

        /// <summary>Whether there are unsaved changes.</summary>
        bool IsDirty { get; }
        /// <summary>Whether <see cref="Undo"/> would do something.</summary>
        bool CanUndo { get; }
        /// <summary>Whether <see cref="Redo"/> would do something.</summary>
        bool CanRedo { get; }

        /// <summary>Takes back the latest change.</summary>
        void Undo();

        /// <summary>Repeats the change taken back last.</summary>
        void Redo();

        /// <summary>The file text.</summary>
        string ToJson();

        /// <summary>Writes the file and marks the state as saved.</summary>
        void Save(string path);
    }
}
