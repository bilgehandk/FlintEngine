using System;
using System.Collections.Generic;
using System.Linq;

namespace Flint.Studio
{
    /// <summary>How serious a console message is.</summary>
    public enum ConsoleLevel
    {
        /// <summary>What happened.</summary>
        Info,
        /// <summary>Something to look at.</summary>
        Warning,
        /// <summary>Something failed.</summary>
        Error,
    }

    /// <summary>One message of the console.</summary>
    public sealed class ConsoleEntry
    {
        internal ConsoleEntry(ConsoleLevel level, string message, string detail)
        {
            Level = level;
            Message = message;
            Detail = detail;
        }

        /// <summary>How serious it is.</summary>
        public ConsoleLevel Level { get; }
        /// <summary>The text.</summary>
        public string Message { get; }
        /// <summary>More about it, such as where it came from; empty when there is nothing.</summary>
        public string Detail { get; }
        /// <summary>How many times in a row it came.</summary>
        public int Repeats { get; internal set; } = 1;
    }

    /// <summary>The latest messages of the editor and of the game; the same one in a row is counted, not listed again.</summary>
    public sealed class ConsoleLog
    {
        private readonly List<ConsoleEntry> entries = new List<ConsoleEntry>();
        private readonly int capacity;

        /// <summary>A log that keeps at most <paramref name="capacity"/> entries.</summary>
        public ConsoleLog(int capacity = 500) => this.capacity = Math.Max(capacity, 1);

        /// <summary>Raised after a message arrived or the log was cleared.</summary>
        public event Action Changed;

        /// <summary>The entries, oldest first.</summary>
        public IReadOnlyList<ConsoleEntry> Entries => entries;

        /// <summary>Takes a message.</summary>
        public void Add(ConsoleLevel level, string message, string detail = null)
        {
            message = message ?? string.Empty;
            detail = detail ?? string.Empty;
            var last = entries.Count > 0 ? entries[entries.Count - 1] : null;
            if (last != null && last.Level == level && last.Message == message && last.Detail == detail) last.Repeats++;
            else
            {
                if (entries.Count == capacity) entries.RemoveAt(0);
                entries.Add(new ConsoleEntry(level, message, detail));
            }

            Changed?.Invoke();
        }

        /// <summary>How many messages of a level are in the log, repeats included.</summary>
        public int Count(ConsoleLevel level) => entries.Where(e => e.Level == level).Sum(e => e.Repeats);

        /// <summary>The entries of the wanted levels that hold <paramref name="text"/>, whatever its case.</summary>
        public IReadOnlyList<ConsoleEntry> Filter(bool infos, bool warnings, bool errors, string text) => entries
            .Where(e => e.Level == ConsoleLevel.Info ? infos : e.Level == ConsoleLevel.Warning ? warnings : errors)
            .Where(e => string.IsNullOrEmpty(text) || e.Message.IndexOf(text, StringComparison.OrdinalIgnoreCase) >= 0)
            .ToList();

        /// <summary>Forgets every message.</summary>
        public void Clear()
        {
            entries.Clear();
            Changed?.Invoke();
        }
    }
}
