using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Flint.Core;
using Unity.Mathematics;
#if UNITY_EDITOR
using UnityEditor.UIElements;
#endif
using UnityEngine;
using UnityEngine.UIElements;

namespace Flint.Studio
{
    /// <summary>The atlas pages: picture with the sprite rectangles, fill, memory per format and the page settings.</summary>
    internal sealed class AtlasPanel : VisualElement
    {
        private const float PageSide = 260;

        private readonly string folder;
        private readonly Func<ScenePreview> preview;
        private readonly Action rebuild;
        private readonly Action<string, bool> report;
        private readonly DropdownField choice = new DropdownField { name = "atlas" };
        private readonly Image page = new Image { name = "atlas-page", scaleMode = ScaleMode.ScaleToFit };
        private readonly VisualElement outlines = new VisualElement { pickingMode = PickingMode.Ignore };
        private readonly Label under = new Label("Point at the page to name a sprite.") { name = "atlas-under" };
        private readonly Label stats = new Label { name = "atlas-stats" };
        private readonly Label advice = new Label { name = "atlas-advice" };
        private readonly FloatField pixels = new FloatField("Pixels per unit") { name = "pixels-per-unit" };
        private readonly IntegerField padding = new IntegerField("Padding") { name = "padding" };
        private readonly DropdownField maxSize = new DropdownField("Max size",
            new List<string> { "16", "32", "64", "128", "256", "512", "1024", "2048", "4096", "8192" }, 8) { name = "max-size" };
        private readonly DropdownField compression = new DropdownField("Phone format", AtlasSettings.Compressions.ToList(), 0)
            { name = "compression" };
        private AtlasSettings settings;
        private AtlasReport shown;

        public AtlasPanel(string folder, Func<ScenePreview> preview, Action rebuild, Action<string, bool> report)
        {
            this.folder = folder;
            this.preview = preview;
            this.rebuild = rebuild;
            this.report = report;
            AddToClassList("panel");
            var scroll = new ScrollView();
            scroll.AddToClassList("tab-scroll");
            Add(scroll);

            choice.RegisterValueChangedCallback(_ => ShowAtlas());
            scroll.Add(choice);
            page.AddToClassList("atlas-page");
            page.style.height = PageSide;
            outlines.AddToClassList("atlas-outlines");
            outlines.generateVisualContent += Paint;
            page.Add(outlines);
            page.RegisterCallback<PointerMoveEvent>(e => Point((Vector2)e.localPosition));
            page.RegisterCallback<GeometryChangedEvent>(_ => outlines.MarkDirtyRepaint());
            scroll.Add(page);
            under.AddToClassList("hint");
            scroll.Add(under);
            stats.AddToClassList("report");
            scroll.Add(stats);
            advice.AddToClassList("advice");
            scroll.Add(advice);

            pixels.RegisterValueChangedCallback(e => Edit(() => settings.PixelsPerUnit = e.newValue));
            padding.RegisterValueChangedCallback(e => Edit(() => settings.Padding = e.newValue));
            maxSize.RegisterValueChangedCallback(e => Edit(() => settings.MaxSize = int.Parse(e.newValue)));
            compression.RegisterValueChangedCallback(e => Edit(() => settings.MobileCompression = e.newValue));
            scroll.Add(pixels);
            scroll.Add(padding);
            scroll.Add(maxSize);
            scroll.Add(compression);
            var apply = new Button(Apply) { name = "apply", text = "Apply and repack" };
            apply.AddToClassList("primary");
            scroll.Add(apply);
        }

        /// <summary>Reads the pages again, after pictures or settings changed.</summary>
        public void Refresh()
        {
            var names = preview()?.AtlasNames ?? (IReadOnlyList<string>)Array.Empty<string>();
            choice.choices = names.ToList();
            choice.SetValueWithoutNotify(names.Contains(choice.value) ? choice.value : names.FirstOrDefault() ?? string.Empty);
            ShowAtlas();
        }

        /// <summary>Saves the settings of the page on show and packs it again.</summary>
        public void Apply()
        {
            if (settings == null) return;
            try
            {
                settings.Apply(Folder, rebuild);
                report($"Repacked the {choice.value} atlas.", false);
            }
            catch (Exception exception) when (exception is FlintAssetException || exception is IOException)
            {
                report(exception.Message, true);
            }

            Refresh();
        }

        private string Folder => Path.Combine(folder, choice.value + ".atlas");

        private void ShowAtlas()
        {
            var found = preview()?.Atlas(choice.value);
            page.image = found?.texture;
            shown = found?.report;
            settings = null;
            if (shown != null)
            {
                try
                {
                    settings = AtlasSettings.Load(Folder);
                }
                catch (FlintAssetException exception)
                {
                    report(exception.Message, true);
                }
            }

            ShowSettings();
            ShowReport();
            outlines.MarkDirtyRepaint();
        }

        private void ShowSettings()
        {
            if (settings == null) return;
            pixels.SetValueWithoutNotify(settings.PixelsPerUnit);
            padding.SetValueWithoutNotify(settings.Padding);
            maxSize.SetValueWithoutNotify(settings.MaxSize.ToString());
            compression.SetValueWithoutNotify(settings.MobileCompression);
        }

        private void ShowReport()
        {
            if (shown == null)
            {
                stats.text = "There is no atlas page to show.";
                advice.text = string.Empty;
                return;
            }

            var size = shown.Size;
            var count = shown.Regions.Count;
            var phone = settings?.MobileCompression ?? "none";
            stats.text = $"{count} {(count == 1 ? "sprite" : "sprites")} · {size.x}×{size.y} · {shown.Occupancy:P0} used\n"
                         + $"Desktop memory {Size(AtlasReport.Bytes(size, "none"))}\n"
                         + $"Phone memory {Size(AtlasReport.Bytes(size, phone))} ({phone})";
            advice.text = string.Join("\n", shown.Advice(phone).Select(a => "⚠ " + a));
        }

        private static string Size(long bytes) => bytes >= 1 << 20
            ? $"{bytes / 1048576.0:0.0} MB" : $"{bytes / 1024.0:0.#} KB";

        // A refused value goes back to what the settings hold.
        private void Edit(Action change)
        {
            if (settings == null) return;
            try
            {
                change();
            }
            catch (FlintAssetException exception)
            {
                report(exception.Message, true);
                ShowSettings();
                return;
            }

            ShowReport();
        }

        // Where the page picture lies inside its element: fitted and centered.
        private bool TryFit(out float2 origin, out float scale)
        {
            origin = default;
            scale = 0;
            if (shown == null) return false;
            var area = new float2(page.contentRect.width, page.contentRect.height);
            if (!math.all(area > 0)) return false;
            scale = math.cmin(area / shown.Size);
            origin = (area - (float2)shown.Size * scale) * 0.5f;
            return true;
        }

        private void Point(Vector2 local)
        {
            if (!TryFit(out var origin, out var scale)) return;
            var pixel = ((float2)local - origin) / scale;
            // The page counts rows from the bottom.
            pixel.y = shown.Size.y - pixel.y;
            under.text = shown.SpriteAt(pixel) ?? "—";
        }

        private void Paint(MeshGenerationContext context)
        {
            if (!TryFit(out var origin, out var scale)) return;
            var painter = context.painter2D;
            painter.lineWidth = 1;
            painter.strokeColor = new Color(1, 0.55f, 0.2f, 0.8f);
            foreach (var region in shown.Regions)
            {
                var left = origin.x + region.Min.x * scale;
                var top = origin.y + (shown.Size.y - region.Min.y - region.Size.y) * scale;
                var right = left + region.Size.x * scale;
                var bottom = top + region.Size.y * scale;
                painter.BeginPath();
                painter.MoveTo(new Vector2(left, top));
                painter.LineTo(new Vector2(right, top));
                painter.LineTo(new Vector2(right, bottom));
                painter.LineTo(new Vector2(left, bottom));
                painter.ClosePath();
                painter.Stroke();
            }
        }
    }
}
