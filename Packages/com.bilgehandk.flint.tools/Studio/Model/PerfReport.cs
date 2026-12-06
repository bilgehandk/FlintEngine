using System;
using System.Collections.Generic;
using System.Globalization;
using Flint.Core;
using Unity.Mathematics;

namespace Flint.Studio
{
    /// <summary>What a scene asks of a device when the game's camera starts.</summary>
    public struct SceneLoad
    {
        /// <summary>Sprites and tiles inside the camera frame.</summary>
        public int Sprites;
        /// <summary>Draw calls for them.</summary>
        public int DrawCalls;
        /// <summary>How many times an average pixel of the frame is painted by a sprite quad.</summary>
        public float Overdraw;
        /// <summary>Memory of the atlas pages.</summary>
        public long TextureBytes;
        /// <summary>Entities with a collider.</summary>
        public int Colliders;
    }

    /// <summary>
    /// The budgets of a class of devices. Sprites and draw calls are the budgets the engine is built and tested for;
    /// overdraw, texture memory and colliders are planning figures to keep a game comfortable.
    /// </summary>
    public sealed class PerfProfile
    {
        private PerfProfile(string title, int sprites, int drawCalls, float overdraw, long textureBytes, int colliders)
        {
            Title = title;
            Sprites = sprites;
            DrawCalls = drawCalls;
            Overdraw = overdraw;
            TextureBytes = textureBytes;
            Colliders = colliders;
        }

        /// <summary>A mid range phone.</summary>
        public static PerfProfile Phone { get; } = new PerfProfile("Phone", 10000, 10, 2.5f, 64L << 20, 2000);
        /// <summary>A desktop computer.</summary>
        public static PerfProfile Desktop { get; } = new PerfProfile("Desktop", 50000, 10, 4, 256L << 20, 5000);

        /// <summary>Name shown to people.</summary>
        public string Title { get; }
        /// <summary>Most sprites in view.</summary>
        public int Sprites { get; }
        /// <summary>Most draw calls.</summary>
        public int DrawCalls { get; }
        /// <summary>Most overdraw.</summary>
        public float Overdraw { get; }
        /// <summary>Most texture memory.</summary>
        public long TextureBytes { get; }
        /// <summary>Most colliders.</summary>
        public int Colliders { get; }

        /// <summary>The budgets that go with a kind of screen.</summary>
        public static PerfProfile For(ScreenKind kind) => kind == ScreenKind.Desktop ? Desktop : Phone;
    }

    /// <summary>Whether a value fits its budget.</summary>
    public enum PerfState
    {
        /// <summary>Comfortably inside.</summary>
        Fine,
        /// <summary>Inside, with less than a fifth to spare.</summary>
        Close,
        /// <summary>Above the budget.</summary>
        Over,
    }

    /// <summary>One judged value.</summary>
    public readonly struct PerfLine
    {
        /// <summary>What was measured.</summary>
        public readonly string Label;
        /// <summary>The value, readable.</summary>
        public readonly string Value;
        /// <summary>The budget, readable.</summary>
        public readonly string Budget;
        /// <summary>Whether it fits.</summary>
        public readonly PerfState State;
        /// <summary>What to do about it; empty when it is fine.</summary>
        public readonly string Advice;

        internal PerfLine(string label, string value, string budget, PerfState state, string advice)
        {
            Label = label;
            Value = value;
            Budget = budget;
            State = state;
            Advice = state == PerfState.Fine ? string.Empty : advice;
        }
    }

    /// <summary>Compares a scene's load with the budgets of a device class.</summary>
    public static class PerfReport
    {
        private const double CloseShare = 0.8;

        /// <summary>One line each for sprites, draw calls, overdraw, texture memory and colliders.</summary>
        public static IReadOnlyList<PerfLine> Judge(in SceneLoad load, PerfProfile profile)
        {
            if (profile == null) throw new ArgumentNullException(nameof(profile));
            return new[]
            {
                Line("Sprites in view", load.Sprites, profile.Sprites, v => Whole(v),
                    "Show fewer sprites at once: a nearer camera, larger tiles or one picture for a static background."),
                Line("Draw calls", load.DrawCalls, profile.DrawCalls, v => Whole(v),
                    "Put sprites that share layers into the same atlas: every change of page is another draw call."),
                Line("Overdraw", load.Overdraw, profile.Overdraw, v => v.ToString("0.00", CultureInfo.InvariantCulture) + "×",
                    "Remove sprites hidden behind others and large mostly transparent pictures."),
                Line("Texture memory", load.TextureBytes, profile.TextureBytes,
                    v => (v / 1048576).ToString("0.0", CultureInfo.InvariantCulture) + " MB",
                    "Shrink or merge atlases; for painted art try an ASTC phone format in the Atlas tab."),
                Line("Colliders", load.Colliders, profile.Colliders, v => Whole(v),
                    "Use solid tiles for walls and give colliders only to things that touch."),
            };
        }

        /// <summary>Quad area inside the view divided by the view area; transparent pixels count, as the GPU fills them too.</summary>
        public static float Overdraw(IEnumerable<Rect2D> quads, in Rect2D view)
        {
            if (quads == null) throw new ArgumentNullException(nameof(quads));
            double whole = Area(view.Min, view.Max);
            if (!(whole > 0)) return 0;
            double covered = 0;
            foreach (var quad in quads)
                covered += Area(math.max(quad.Min, view.Min), math.min(quad.Max, view.Max));
            return (float)(covered / whole);
        }

        private static float Area(float2 min, float2 max)
        {
            var size = math.max(max - min, 0);
            return size.x * size.y;
        }

        private static string Whole(double value) => value.ToString("0", CultureInfo.InvariantCulture);

        private static PerfLine Line(string label, double value, double budget, Func<double, string> text, string advice)
        {
            var state = value > budget ? PerfState.Over : value > budget * CloseShare ? PerfState.Close : PerfState.Fine;
            return new PerfLine(label, text(value), text(budget), state, advice);
        }
    }
}
