using System;
using System.Collections.Generic;
using Flint.Core;
using Unity.Mathematics;

namespace Flint.Studio
{
    /// <summary>The family of a screen.</summary>
    public enum ScreenKind
    {
        /// <summary>A handheld phone.</summary>
        Phone,
        /// <summary>A tablet.</summary>
        Tablet,
        /// <summary>A monitor or a handheld computer.</summary>
        Desktop,
    }

    /// <summary>
    /// A screen to design for: its size in pixels and the strips that notches, round corners and home bars take away. The
    /// insets are the usual values of each device, to plan with; the game reads the real ones at run time.
    /// </summary>
    public sealed class DeviceScreen
    {
        // Upright size; desktop screens have only their wide one.
        private readonly int2 pixels;
        // Pixels lost upright (top, bottom) and turned (left and right each, bottom).
        private readonly int2 upright;
        private readonly int2 turned;

        private DeviceScreen(string id, string title, ScreenKind kind, int2 pixels, int2 upright = default, int2 turned = default)
        {
            Id = id;
            Title = title;
            Kind = kind;
            this.pixels = pixels;
            this.upright = upright;
            this.turned = turned;
        }

        /// <summary>The screens Studio offers.</summary>
        public static IReadOnlyList<DeviceScreen> All { get; } = Array.AsReadOnly(new[]
        {
            new DeviceScreen("iphone-se", "iPhone SE", ScreenKind.Phone, new int2(750, 1334)),
            new DeviceScreen("iphone-16e", "iPhone 16e", ScreenKind.Phone, new int2(1170, 2532), new int2(141, 102), new int2(141, 63)),
            new DeviceScreen("iphone-16-pro-max", "iPhone 16 Pro Max", ScreenKind.Phone, new int2(1320, 2868),
                new int2(186, 102), new int2(186, 63)),
            new DeviceScreen("android-tall", "Android phone 20:9", ScreenKind.Phone, new int2(1080, 2400), new int2(90, 48), new int2(90, 48)),
            new DeviceScreen("android-small", "Android phone 16:9", ScreenKind.Phone, new int2(720, 1280)),
            new DeviceScreen("ipad-11", "iPad 11\"", ScreenKind.Tablet, new int2(1640, 2360), new int2(48, 40), new int2(0, 40)),
            new DeviceScreen("desktop-1080p", "Desktop 1080p", ScreenKind.Desktop, new int2(1920, 1080)),
            new DeviceScreen("desktop-1440p", "Desktop 1440p", ScreenKind.Desktop, new int2(2560, 1440)),
            new DeviceScreen("desktop-ultrawide", "Ultrawide 21:9", ScreenKind.Desktop, new int2(2560, 1080)),
            new DeviceScreen("steam-deck", "Steam Deck", ScreenKind.Desktop, new int2(1280, 800)),
        });

        /// <summary>Stable name, for settings.</summary>
        public string Id { get; }
        /// <summary>Name shown to people.</summary>
        public string Title { get; }
        /// <summary>Family.</summary>
        public ScreenKind Kind { get; }
        /// <summary>Whether it can be held upright and sideways.</summary>
        public bool CanTurn => Kind != ScreenKind.Desktop;

        /// <summary>The screen of this name, or null.</summary>
        public static DeviceScreen Find(string id)
        {
            foreach (var screen in All)
                if (screen.Id == id) return screen;
            return null;
        }

        /// <summary>Size in pixels, upright or turned sideways.</summary>
        public int2 Pixels(bool landscape) => CanTurn && landscape ? pixels.yx : pixels;

        /// <summary>The usable part of the screen from 0 to 1, y upwards.</summary>
        public Rect2D SafeArea(bool landscape)
        {
            if (!CanTurn) return new Rect2D(0, 1);
            float2 size = Pixels(landscape);
            if (landscape) return new Rect2D(new float2(turned.x, turned.y) / size, new float2(size.x - turned.x, size.y) / size);
            return new Rect2D(new float2(0, upright.y) / size, new float2(size.x, size.y - upright.x) / size);
        }

        /// <summary>The world rectangle this screen shows for a camera.</summary>
        public Rect2D View(float2 center, float halfHeight, bool landscape)
        {
            if (!(halfHeight > 0) || float.IsPositiveInfinity(halfHeight)) throw new ArgumentOutOfRangeException(nameof(halfHeight));
            var size = Pixels(landscape);
            return Rect2D.FromCamera(center, halfHeight, (float)size.x / size.y);
        }

        /// <summary>The part of <see cref="View"/> that nothing covers.</summary>
        public Rect2D SafeView(float2 center, float halfHeight, bool landscape) =>
            Flint.Core.SafeArea.ToWorld(View(center, halfHeight, landscape), SafeArea(landscape));
    }
}
