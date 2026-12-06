using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text;
using Flint.Core;
using Flint.Host;
using Flint.Tools;
using UnityEngine;
using UnityEngine.UIElements;

namespace Flint.Studio
{
    /// <summary>
    /// The profiler and debugger over a playing scene: what the last frames cost, pause, single step and speed, the live
    /// entities and the values of the selected one. It reads the game ten times a second.
    /// </summary>
    public sealed class DebugPanel : VisualElement
    {
        // Three seconds at 60 frames, enough to read and to see a spike.
        private const int Frames = 180;
        // More rows would cost the game more than they tell; the filter finds the others.
        private const int Rows = 100;
        private static readonly float[] Speeds = { 0.1f, 0.25f, 0.5f, 1, 2, 4 };

        private readonly Func<HostLoop> target;
        private readonly PlayModel model = new PlayModel();
        private readonly Button pause, step;
        private readonly DropdownField speed;
        private readonly Label counts, timings, hidden;
        private readonly VisualElement graph, entities, details;
        private readonly List<Entity> listed = new List<Entity>();
        private HostLoop watched;
        private string shape;

        /// <summary>Watches the loop that <paramref name="target"/> returns, which may be null and may change.</summary>
        public DebugPanel(Func<HostLoop> target)
        {
            this.target = target ?? throw new ArgumentNullException(nameof(target));
            name = "debug-panel";
            AddToClassList("debug");
            var bar = new VisualElement();
            bar.AddToClassList("toolbar");
            pause = new Button(() => With(loop => loop.Paused = !loop.Paused)) { name = "debug-pause", text = "Pause" };
            step = new Button(() => With(loop => loop.StepOnce())) { name = "debug-step", text = "Step" };
            speed = new DropdownField { name = "debug-speed", choices = Speeds.Select(Times).ToList(), tooltip = "Speed" };
            speed.SetValueWithoutNotify(Times(1));
            speed.RegisterValueChangedCallback(e => With(loop => loop.Speed = Speeds[speed.choices.IndexOf(e.newValue)]));
            bar.Add(pause);
            bar.Add(step);
            bar.Add(speed);
            Add(bar);
            counts = new Label { name = "debug-counts" };
            timings = new Label { name = "debug-timings" };
            timings.style.whiteSpace = WhiteSpace.Pre;
            graph = new VisualElement { name = "debug-graph", tooltip = "Frame time; the line is 16.7 ms" };
            graph.style.height = 48;
            graph.style.flexShrink = 0;
            graph.generateVisualContent += DrawGraph;
            Add(counts);
            Add(timings);
            Add(graph);
            var filter = new TextField("Find") { name = "debug-filter" };
            filter.RegisterValueChangedCallback(e =>
            {
                model.Filter = e.newValue;
                Refresh();
            });
            Add(filter);
            var list = new ScrollView();
            list.style.maxHeight = 180;
            entities = new VisualElement { name = "debug-entities" };
            list.Add(entities);
            Add(list);
            hidden = new Label();
            Add(hidden);
            var values = new ScrollView();
            values.style.flexGrow = 1;
            details = new VisualElement { name = "debug-details" };
            values.Add(details);
            Add(values);
            schedule.Execute(Refresh).Every(100);
        }

        /// <summary>The entity whose values are shown.</summary>
        public Entity Selected => model.Selected;

        /// <summary>Reads the game again.</summary>
        public void Refresh()
        {
            var loop = target();
            if (!ReferenceEquals(loop, watched)) Watch(loop);
            model.Refresh(loop);
            pause.SetEnabled(loop != null);
            step.SetEnabled(loop != null && loop.Paused);
            pause.text = loop != null && loop.Paused ? "Resume" : "Pause";
            ShowTimings(loop);
            ShowEntities();
            ShowDetails();
            graph.MarkDirtyRepaint();
        }

        /// <summary>Leaves the game as it was found: running, at its own speed and unmeasured.</summary>
        public void Release()
        {
            if (watched == null) return;
            watched.Profile = null;
            watched.Paused = false;
            watched.Speed = 1;
            watched = null;
        }

        /// <summary>Releases the game and frees what the panel holds; the panel cannot be used afterwards.</summary>
        public void Close()
        {
            Release();
            model.Dispose();
            RemoveFromHierarchy();
        }

        private void Watch(HostLoop loop)
        {
            watched = loop;
            if (loop == null) return;
            loop.Profile ??= new FrameProfile(Frames);
            speed.SetValueWithoutNotify(Times(loop.Speed));
        }

        private void With(Action<HostLoop> change)
        {
            var loop = target();
            if (loop != null) change(loop);
            Refresh();
        }

        private static string Times(float value) => value.ToString(CultureInfo.InvariantCulture) + "×";

        private void ShowTimings(HostLoop loop)
        {
            var profile = loop?.Profile;
            if (profile == null)
            {
                counts.text = "Nothing is playing.";
                timings.text = string.Empty;
                return;
            }

            var last = profile.Last;
            counts.text = $"step {loop.Tick} · {loop.World.EntityCount} entities · {last.Quads} quads · {last.Batches} batches";
            var average = profile.Average();
            var worst = profile.Worst();
            var text = new StringBuilder("ms          average    worst");
            Line(text, "Input", average.Input, worst.Input);
            Line(text, "Step", average.Step, worst.Step);
            Line(text, "Render", average.Render, worst.Render);
            Line(text, "Audio", average.Audio, worst.Audio);
            Line(text, "Draw", average.Draw, worst.Draw);
            Line(text, "Total", average.Total, worst.Total);
            timings.text = text.ToString();
        }

        private static void Line(StringBuilder to, string label, float average, float worst) =>
            to.Append('\n').Append(label.PadRight(8))
                .Append(average.ToString("0.00", CultureInfo.InvariantCulture).PadLeft(11))
                .Append(worst.ToString("0.00", CultureInfo.InvariantCulture).PadLeft(9));

        private void DrawGraph(MeshGenerationContext context)
        {
            var profile = watched?.Profile;
            var size = graph.contentRect.size;
            if (profile == null || !(size.x > 0)) return;
            // The graph is two frames of 60 per second high.
            const float top = 1000f / 30;
            var painter = context.painter2D;
            var width = size.x / profile.Capacity;
            for (var i = 0; i < profile.Count; i++)
            {
                var total = profile[i].Total;
                var height = Mathf.Max(1, Mathf.Min(total / top, 1) * size.y);
                painter.fillColor = total > top / 2 ? new Color(0.9f, 0.4f, 0.25f) : new Color(0.4f, 0.75f, 0.45f);
                painter.BeginPath();
                painter.MoveTo(new Vector2(i * width, size.y));
                painter.LineTo(new Vector2(i * width, size.y - height));
                painter.LineTo(new Vector2((i + 1) * width, size.y - height));
                painter.LineTo(new Vector2((i + 1) * width, size.y));
                painter.ClosePath();
                painter.Fill();
            }

            painter.strokeColor = new Color(1, 1, 1, 0.35f);
            painter.BeginPath();
            painter.MoveTo(new Vector2(0, size.y / 2));
            painter.LineTo(new Vector2(size.x, size.y / 2));
            painter.Stroke();
        }

        private void ShowEntities()
        {
            var count = Math.Min(model.Entities.Count, Rows);
            hidden.text = model.Entities.Count > Rows ? $"… and {model.Entities.Count - Rows} more" : string.Empty;
            var same = listed.Count == count;
            for (var i = 0; same && i < count; i++) same = listed[i] == model.Entities[i];
            if (!same)
            {
                listed.Clear();
                entities.Clear();
                for (var i = 0; i < count; i++)
                {
                    var entity = model.Entities[i];
                    listed.Add(entity);
                    entities.Add(new Button(() =>
                    {
                        model.Selected = entity;
                        Refresh();
                    }) { name = "debug-entity-" + i, text = model.Label(entity) });
                }
            }

            for (var i = 0; i < count; i++) entities[i].EnableInClassList("chosen", listed[i] == model.Selected);
        }

        // The fields are built again only when another entity or another set of components is shown.
        private void ShowDetails()
        {
            var parts = model.Components.Cast<object>().Concat(model.Scripts).ToList();
            var next = model.Selected + ":" + string.Join(",", parts.Select(p => p.GetType().Name));
            if (next != shape)
            {
                shape = next;
                details.Clear();
                for (var i = 0; i < parts.Count; i++) AddPart(i, parts[i].GetType());
            }

            for (var i = 0; i < parts.Count; i++)
                foreach (var field in PlayModel.FieldsOf(parts[i].GetType()))
                {
                    var shown = details.Q<TextField>(FieldName(parts[i].GetType(), field.Name));
                    // A field being typed in is left alone.
                    if (shown != null && !Typing(shown)) shown.SetValueWithoutNotify(FieldText.Format(field.GetValue(parts[i])));
                }
        }

        private void AddPart(int index, Type type)
        {
            var title = new Label(type.Name);
            title.AddToClassList("debug-title");
            details.Add(title);
            foreach (var field in PlayModel.FieldsOf(type))
            {
                var input = new TextField(field.Name) { name = FieldName(type, field.Name), isDelayed = true };
                input.SetEnabled(FieldText.CanEdit(field.FieldType));
                input.RegisterValueChangedCallback(e => Write(index, field, e.newValue));
                details.Add(input);
            }
        }

        private void Write(int index, System.Reflection.FieldInfo field, string text)
        {
            var components = model.Components.Count;
            var part = index < components ? model.Components[index] : (object)model.Scripts[index - components];
            if (FieldText.TryParse(field.FieldType, text, out var value))
            {
                field.SetValue(part, value);
                // Scripts are the live objects; components are copies that have to be written back.
                if (index < components) model.Write(part);
            }

            var input = details.Q<TextField>(FieldName(part.GetType(), field.Name));
            input.SetValueWithoutNotify(FieldText.Format(field.GetValue(part)));
        }

        private static string FieldName(Type type, string field) => $"debug-{type.Name}-{field}";

        private static bool Typing(VisualElement field) =>
            field.focusController?.focusedElement is VisualElement focused && (focused == field || field.Contains(focused));
    }
}
