using System;
using System.Collections.Generic;

namespace Flint.Studio
{
    /// <summary>Something the editor can do, listed in menus and the command palette.</summary>
    public sealed class StudioCommand
    {
        /// <summary>Creates a command.</summary>
        public StudioCommand(string name, string shortcut, Action run, Func<bool> canRun = null)
        {
            Name = name ?? throw new ArgumentNullException(nameof(name));
            Shortcut = shortcut ?? string.Empty;
            Run = run ?? throw new ArgumentNullException(nameof(run));
            CanRun = canRun ?? (() => true);
        }

        /// <summary>What it is called.</summary>
        public string Name { get; }
        /// <summary>Keys that run it, for display.</summary>
        public string Shortcut { get; }
        /// <summary>Does it.</summary>
        public Action Run { get; }
        /// <summary>Whether it makes sense now.</summary>
        public Func<bool> CanRun { get; }
    }

    /// <summary>The matching of the command palette.</summary>
    public static class CommandSearch
    {
        /// <summary>
        /// Commands whose name contains the letters of the query in order, ignoring case and spaces; matches that start
        /// earlier and have fewer gaps come first. An empty query lists everything.
        /// </summary>
        public static IReadOnlyList<StudioCommand> Find(IReadOnlyList<StudioCommand> commands, string query)
        {
            var letters = (query ?? string.Empty).Replace(" ", string.Empty);
            var matches = new List<(int cost, int index)>();
            for (var i = 0; i < commands.Count; i++)
            {
                var cost = Cost(commands[i].Name, letters);
                if (cost >= 0) matches.Add((cost, i));
            }

            matches.Sort((a, b) => a.cost != b.cost ? a.cost.CompareTo(b.cost) : a.index.CompareTo(b.index));
            var result = new List<StudioCommand>(matches.Count);
            foreach (var match in matches) result.Add(commands[match.index]);
            return result;
        }

        // Where the first letter matched plus the letters skipped afterwards; -1 without a match.
        private static int Cost(string name, string letters)
        {
            int cost = 0, at = 0, previous = -1;
            foreach (var letter in letters)
            {
                while (at < name.Length && char.ToUpperInvariant(name[at]) != char.ToUpperInvariant(letter)) at++;
                if (at == name.Length) return -1;
                cost += previous < 0 ? at : at - previous - 1;
                previous = at++;
            }

            return cost;
        }
    }
}
