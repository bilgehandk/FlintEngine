using System;
using System.Collections.Generic;
using Flint.TestSupport;
using NUnit.Framework;
using Unity.Mathematics;
using Unity.PerformanceTesting;

namespace Flint.Core.Perf
{
    public sealed class UiScreenPerfTests
    {
        // A busy designed screen of 200 elements: a scrolled column of buttons with labels.
        [Test, Performance, Category("Performance")]
        public void UiScreen_Draw200Elements()
        {
            using var library = new SpriteLibrary();
            library.Add("white", new SpriteInfo { Uv = 1, Size = 1 });
            library.Add("sheet", new SpriteInfo { Uv = 1, Size = new float2(10, 1) });
            using var font = BitmapFont.Create(new FontAsset("sheet", new[] { "0123456789" }), library, "digits");
            using var ui = new Ui(font, library, "white", 2048);
            var nodes = new List<UiNode>
            {
                UiNode.Create("Scroll", UiNodeKind.Scroll),
                UiNode.Create("Content", UiNodeKind.Group),
            };
            var scroll = nodes[0];
            scroll.Mark = 1;
            nodes[0] = scroll;
            var content = nodes[1];
            content.Parent = 0;
            content.Rect = new UiRect { AnchorMin = new float2(0, 1), AnchorMax = 1, Pivot = new float2(0, 1) };
            content.Group = new UiGroup { Kind = UiGroupKind.Vertical, ControlWidth = true, ExpandWidth = true, Spacing = 2 };
            content.FitHeight = true;
            nodes[1] = content;
            for (var i = 0; i < 99; i++)
            {
                var button = UiNode.Create("Row", UiNodeKind.Button);
                button.Parent = 1;
                button.Rect = new UiRect { Size = new float2(100, 12) };
                nodes.Add(button);
                var label = UiNode.Create("Label", UiNodeKind.Text);
                label.Parent = nodes.Count - 1;
                label.Text = "0123456789";
                label.TextHeight = 8;
                nodes.Add(label);
            }

            var screen = new UiScreen(nodes, new UiScaler { Mode = UiScaleMode.Expand, Reference = new float2(200, 100) });
            var view = new Rect2D(0, new float2(200, 100));
            Action frame = () =>
            {
                ui.Begin(view, view, default);
                screen.Draw(ui, new float2(200, 100), 1f / 60);
                ui.End();
            };
            PerfGate.Measure("ui.screen.200", 1.0, frame, samples: 100);
            // The same screen while all of it and its list pop in, so slowly that they never arrive.
            screen.Element("Scroll").Active = false;
            screen.Element("Scroll").Show(UiTransition.Pop, 1e7f);
            screen.Element("Content").Active = false;
            screen.Element("Content").Show(UiTransition.Fade, 1e7f);
            PerfGate.Measure("ui.screen.200.moving", 1.0, frame, samples: 100);
            Assert.IsTrue(screen.Element("Scroll").IsTransitioning);
            Assert.AreEqual(200, screen.Count);
            Assert.AreEqual(0, ui.Stream.GrowthCount);
        }
    }
}
