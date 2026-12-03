using System;
using System.Collections.Generic;
using System.Text;
using System.Text.RegularExpressions;
using Flint.Core;

namespace Flint.Tools
{
    /// <content>The class that names the widgets of a screen, so that a renamed button is a compile error and not a silent null.</content>
    public static partial class UiBaker
    {
        private static readonly Regex Name = new Regex("^[A-Za-z_][A-Za-z0-9_]*$");

        /// <summary>
        /// The source of a class with a <see cref="UiElementRef"/> property for every button, toggle, slider, scroll area
        /// and free standing text of the screen.
        /// </summary>
        public static string GenerateClass(UiScreen screen, string className, string classNamespace)
        {
            if (screen == null) throw new ArgumentNullException(nameof(screen));
            if (className == null || !Name.IsMatch(className)) throw new ArgumentException($"'{className}' is not a class name.", nameof(className));
            if (string.IsNullOrEmpty(classNamespace) || !Array.TrueForAll(classNamespace.Split('.'), Name.IsMatch))
                throw new ArgumentException($"'{classNamespace}' is not a namespace.", nameof(classNamespace));

            var taken = new HashSet<string> { className, "Screen", "Find", "Equals", "GetHashCode", "GetType", "ToString" };
            var properties = new StringBuilder();
            var assignments = new StringBuilder();
            for (var i = 0; i < screen.Count; i++)
            {
                var node = screen.NodeAt(i);
                if (!Named(screen, node)) continue;
                var name = Identifier(node.Name);
                var unique = name;
                for (var number = 2; !taken.Add(unique); number++) unique = name + number;
                var shown = node.Name.Replace("&", "&amp;").Replace("<", "&lt;").Replace(">", "&gt;").Replace("\n", " ");
                var quoted = node.Name.Replace("\\", "\\\\").Replace("\"", "\\\"").Replace("\n", "\\n");
                properties.Append($"        /// <summary>The {node.Kind.ToString().ToLowerInvariant()} '{shown}'.</summary>\n");
                properties.Append($"        public UiElementRef {unique} {{ get; }}\n");
                assignments.Append($"            {unique} = Find(screen, {i}, \"{quoted}\");\n");
            }

            return "// Written by Flint from a Canvas. Bake it again instead of editing.\n"
                   + "using System;\nusing Flint.Core;\n\n"
                   + $"namespace {classNamespace}\n{{\n"
                   + "    /// <summary>The widgets of a baked screen, by name.</summary>\n"
                   + $"    public sealed class {className}\n    {{\n"
                   + "        /// <summary>Names the widgets of <paramref name=\"screen\"/>.</summary>\n"
                   + $"        public {className}(UiScreen screen)\n        {{\n"
                   + "            Screen = screen ?? throw new ArgumentNullException(nameof(screen));\n"
                   + assignments
                   + "        }\n\n"
                   + "        /// <summary>The screen; draw it every frame.</summary>\n"
                   + "        public UiScreen Screen { get; }\n"
                   + properties
                   + "\n        private static UiElementRef Find(UiScreen screen, int index, string name) =>\n"
                   + "            index < screen.Count && screen.NodeAt(index).Name == name\n"
                   + "                ? screen.Element(index)\n"
                   + $"                : throw new ArgumentException($\"The screen and {className} do not match at '{{name}}': bake both again.\");\n"
                   + "    }\n}\n";
        }

        // The text on a button belongs to the button.
        private static bool Named(UiScreen screen, in UiNode node)
        {
            if (node.Kind == UiNodeKind.Button || node.Kind == UiNodeKind.Toggle || node.Kind == UiNodeKind.Slider
                || node.Kind == UiNodeKind.Scroll) return true;
            if (node.Kind != UiNodeKind.Text) return false;
            if (node.Parent < 0) return true;
            var above = screen.NodeAt(node.Parent).Kind;
            return above != UiNodeKind.Button && above != UiNodeKind.Toggle;
        }

        private static string Identifier(string name)
        {
            var result = new StringBuilder();
            var capital = true;
            foreach (var character in name)
            {
                if (!(character < 128 && char.IsLetterOrDigit(character)))
                {
                    capital = true;
                    continue;
                }

                result.Append(capital ? char.ToUpperInvariant(character) : character);
                capital = false;
            }

            if (result.Length == 0 || char.IsDigit(result[0])) result.Insert(0, 'N');
            return result.ToString();
        }
    }
}
