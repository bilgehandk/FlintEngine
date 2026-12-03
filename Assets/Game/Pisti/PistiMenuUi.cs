// Written by Flint from a Canvas. Bake it again instead of editing.
using System;
using Flint.Core;

namespace Game.Pisti
{
    /// <summary>The widgets of a baked screen, by name.</summary>
    public sealed class PistiMenuUi
    {
        /// <summary>Names the widgets of <paramref name="screen"/>.</summary>
        public PistiMenuUi(UiScreen screen)
        {
            Screen = screen ?? throw new ArgumentNullException(nameof(screen));
            Title = Find(screen, 0, "Title");
            Hint = Find(screen, 1, "Hint");
            Play = Find(screen, 2, "Play");
            Sound = Find(screen, 4, "Sound");
            WinsLabel = Find(screen, 8, "WinsLabel");
            Wins = Find(screen, 9, "Wins");
        }

        /// <summary>The screen; draw it every frame.</summary>
        public UiScreen Screen { get; }
        /// <summary>The text 'Title'.</summary>
        public UiElementRef Title { get; }
        /// <summary>The text 'Hint'.</summary>
        public UiElementRef Hint { get; }
        /// <summary>The button 'Play'.</summary>
        public UiElementRef Play { get; }
        /// <summary>The toggle 'Sound'.</summary>
        public UiElementRef Sound { get; }
        /// <summary>The text 'WinsLabel'.</summary>
        public UiElementRef WinsLabel { get; }
        /// <summary>The text 'Wins'.</summary>
        public UiElementRef Wins { get; }

        private static UiElementRef Find(UiScreen screen, int index, string name) =>
            index < screen.Count && screen.NodeAt(index).Name == name
                ? screen.Element(index)
                : throw new ArgumentException($"The screen and PistiMenuUi do not match at '{name}': bake both again.");
    }
}
