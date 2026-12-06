using System;
using Flint.Core;
using Unity.Mathematics;
using UnityEngine;
using UnityEngine.UIElements;

namespace Flint.Studio
{
    /// <summary>
    /// The chosen track as a curve of value over time. Keys are dragged in both directions; the two handles of the
    /// stretch after the chosen key shape the way to the next one.
    /// </summary>
    internal sealed class CurveView : VisualElement
    {
        private const float Margin = 8;
        private const float Reach = 8;
        // Where the handles of a straight stretch are shown, before it is given a curve of its own.
        private static readonly float4 Straight = new float4(1f / 3, 1f / 3, 2f / 3, 2f / 3);

        private readonly TimelinePanel panel;
        private readonly float[] trace = new float[161];
        private float2 range = new float2(-1, 1);
        private IDisposable gesture;
        private int grabbed = -1;

        public CurveView(TimelinePanel panel)
        {
            this.panel = panel;
            AddToClassList("curve-view");
            generateVisualContent += Paint;
            RegisterCallback<PointerDownEvent>(e =>
            {
                if (e.button != 0 || panel.Clip < 0) return;
                this.CapturePointer(e.pointerId);
                Down(e.localPosition, e.actionKey);
                e.StopPropagation();
            });
            RegisterCallback<PointerMoveEvent>(e => Drag(e.localPosition, e.actionKey));
            RegisterCallback<PointerUpEvent>(e =>
            {
                this.ReleasePointer(e.pointerId);
                Up();
            });
            RegisterCallback<PointerCaptureOutEvent>(_ => Up());
        }

        private float2 Size => float.IsNaN(contentRect.width) || contentRect.width < 4 * Margin
            ? new float2(400, 160) : new float2(contentRect.width, contentRect.height);

        /// <summary>Where a time and a value are drawn.</summary>
        public Vector2 PointOf(float seconds, float value)
        {
            Fit();
            var size = Size;
            return new Vector2(Margin + seconds / panel.Length * (size.x - 2 * Margin),
                math.remap(range.x, range.y, size.y - Margin, Margin, value));
        }

        /// <summary>Where handle 0 or 1 of the stretch after the chosen key is drawn.</summary>
        public Vector2 HandlePoint(int handle)
        {
            if (!Stretch(out var from, out var to)) return default;
            var share = from.Ease == Ease.Curve ? from.Curve : Straight;
            var at = handle == 0 ? share.xy : share.zw;
            return PointOf(math.lerp(from.Time, to.Time, at.x), math.lerp(from.Value, to.Value, at.y));
        }

        public void Down(Vector2 point, bool free)
        {
            if (!panel.Key.HasValue) return;
            if (Stretch(out _, out _))
                for (var h = 0; h < 2; h++)
                {
                    if (Vector2.Distance(HandlePoint(h), point) > Reach) continue;
                    gesture = panel.BeginCurveDrag("Bend curve");
                    grabbed = h;
                    return;
                }

            var property = panel.Key.Value.property;
            var keys = panel.KeysOf(property);
            for (var i = 0; i < keys.Count; i++)
            {
                if (Vector2.Distance(PointOf(keys[i].Time, keys[i].Value), point) > Reach) continue;
                panel.Pick(property, i);
                gesture = panel.BeginCurveDrag("Move key");
                return;
            }
        }

        public void Drag(Vector2 point, bool free)
        {
            if (gesture == null) return;
            var size = Size;
            var seconds = math.clamp((point.x - Margin) / (size.x - 2 * Margin), 0, 1) * panel.Length;
            var value = math.remap(size.y - Margin, Margin, range.x, range.y, point.y);
            if (grabbed < 0)
            {
                panel.DragKeyTo(seconds, value, free);
                return;
            }

            if (!Stretch(out var from, out var to)) return;
            var handles = from.Ease == Ease.Curve ? from.Curve : Straight;
            var rise = to.Value - from.Value;
            var at = new float2((seconds - from.Time) / (to.Time - from.Time),
                // A flat stretch has no height to give a handle.
                math.abs(rise) < 1e-4f ? (grabbed == 0 ? handles.y : handles.w) : (value - from.Value) / rise);
            if (grabbed == 0) handles.xy = at;
            else handles.zw = at;
            panel.Bend(handles);
        }

        public void Up()
        {
            grabbed = -1;
            gesture?.Dispose();
            gesture = null;
            MarkDirtyRepaint();
        }

        // The chosen key and the one after it.
        private bool Stretch(out TimelineKey from, out TimelineKey to)
        {
            from = to = default;
            if (!panel.Key.HasValue) return false;
            var keys = panel.KeysOf(panel.Key.Value.property);
            var index = panel.Key.Value.index;
            if (index + 1 >= keys.Count) return false;
            from = keys[index];
            to = keys[index + 1];
            return true;
        }

        // The values on show: everything the track passes, with room around it. Held still while something is dragged.
        private void Fit()
        {
            if (gesture != null || !panel.Key.HasValue) return;
            panel.Trace(panel.Key.Value.property, trace);
            var low = trace[0];
            var high = trace[0];
            foreach (var value in trace)
            {
                low = math.min(low, value);
                high = math.max(high, value);
            }

            var room = high - low < 1e-3f ? 1 : (high - low) * 0.25f;
            range = new float2(low - room, high + room);
        }

        private void Paint(MeshGenerationContext context)
        {
            if (panel.Clip < 0 || !panel.Key.HasValue) return;
            Fit();
            var painter = context.painter2D;
            var property = panel.Key.Value.property;
            painter.lineWidth = 1;
            painter.strokeColor = new Color(1, 1, 1, 0.12f);
            TimelineLane.Line(painter, PointOf(0, 0), PointOf(panel.Length, 0));
            panel.Trace(property, trace);
            painter.lineWidth = 2;
            painter.strokeColor = new Color(1, 0.62f, 0.3f);
            painter.BeginPath();
            for (var i = 0; i < trace.Length; i++)
            {
                var point = PointOf(panel.Length * i / (trace.Length - 1), trace[i]);
                if (i == 0) painter.MoveTo(point);
                else painter.LineTo(point);
            }

            painter.Stroke();
            var keys = panel.KeysOf(property);
            if (Stretch(out var from, out var to))
                for (var h = 0; h < 2; h++)
                {
                    var end = h == 0 ? from : to;
                    painter.strokeColor = new Color(0.55f, 0.8f, 1, 0.8f);
                    painter.lineWidth = 1;
                    TimelineLane.Line(painter, PointOf(end.Time, end.Value), HandlePoint(h));
                    TimelineLane.Diamond(painter, HandlePoint(h), new Color(0.55f, 0.8f, 1));
                }

            for (var i = 0; i < keys.Count; i++)
                TimelineLane.Diamond(painter, PointOf(keys[i].Time, keys[i].Value),
                    panel.Key.Value.index == i ? Color.white : new Color(1, 0.62f, 0.3f));
            painter.lineWidth = 2;
            painter.strokeColor = new Color(0.4f, 0.75f, 1);
            TimelineLane.Line(painter, new Vector2(PointOf(panel.Shown, 0).x, 0), new Vector2(PointOf(panel.Shown, 0).x, Size.y));
        }
    }
}
