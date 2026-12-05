using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using Flint.Core;
using Unity.Mathematics;
using UnityEngine;
using UnityEngine.UIElements;

namespace Flint.Studio
{
    /// <summary>
    /// The keyframe animator: the clips of the selected entity, one row per property with its value at the playhead and
    /// its keys, playing, and recording what is dragged in the scene view.
    /// </summary>
    internal sealed class TimelinePanel : VisualElement
    {
        private const float SnapSeconds = 0.05f;

        private static readonly (TimelineProperty property, string title, string axis)[] Rows =
        {
            (TimelineProperty.PositionX, "Position X", "x"), (TimelineProperty.PositionY, "Position Y", "y"),
            (TimelineProperty.PositionZ, "Position Z", "z"),
            (TimelineProperty.RotationX, "Rotation X °", "x"), (TimelineProperty.RotationY, "Rotation Y °", "y"),
            (TimelineProperty.RotationZ, "Rotation Z °", "z"), (TimelineProperty.ScaleX, "Scale ×X", "x"),
            (TimelineProperty.ScaleY, "Scale ×Y", "y"), (TimelineProperty.ScaleZ, "Scale ×Z", "z"),
            (TimelineProperty.Alpha, "Opacity ×", "z"),
        };

        private readonly Action<Action> attempt;
        private readonly DropdownField clips, loop, ease;
        private readonly TextField clipName, eventName;
        private readonly FloatField length, time;
        private readonly Button add, remove, first, removeKey;
        private readonly Toggle play, record, curves;
        private readonly CurveView curve;
        private int? marker;
        private readonly Label empty;
        private readonly VisualElement body;
        private readonly TimelineLane ruler, events;
        private readonly List<(TimelineProperty property, FloatField value, TimelineLane lane)> rows =
            new List<(TimelineProperty, FloatField, TimelineLane)>();

        private StudioSession session;
        private bool active;
        // Whether the selected entity is one of space, which has depth and no opacity.
        private bool spatial;
        private int chosen;
        private float head;
        private (TimelineProperty property, int index)? key;
        private IVisualElementScheduledItem ticking;
        private double ticked;

        public TimelinePanel(Action<Action> attempt)
        {
            this.attempt = attempt;
            AddToClassList("timeline");

            var bar = new VisualElement();
            bar.AddToClassList("timeline-bar");
            clips = new DropdownField { name = "timeline-clip", tooltip = "Clip of the selected entity" };
            clips.AddToClassList("timeline-clip");
            clips.RegisterValueChangedCallback(_ =>
            {
                chosen = math.max(clips.index, 0);
                key = null;
                marker = null;
                head = 0;
                Refresh();
            });
            add = Press("timeline-new", "+ Clip", "Add a clip for the selected entity", NewClip);
            remove = Press("timeline-delete", "Delete", "Delete this clip", () => attempt(() => session.Timeline.Remove(Clip)));
            first = Press("timeline-first", "★ Plays first", "The game starts every entity with its first clip",
                () => attempt(() => { session.Timeline.PlayFirst(Clip); chosen = 0; Refresh(); }));
            clipName = new TextField { name = "timeline-name", isDelayed = true, tooltip = "Clip name" };
            clipName.AddToClassList("timeline-name");
            clipName.RegisterValueChangedCallback(e => attempt(() => session.Timeline.Rename(Clip, e.newValue.Trim())));
            length = new FloatField("Length") { name = "timeline-length", isDelayed = true, tooltip = "Seconds" };
            length.AddToClassList("timeline-number");
            length.RegisterValueChangedCallback(e => attempt(() => session.Timeline.SetLength(Clip, e.newValue)));
            loop = new DropdownField(new List<string> { "once", "loop", "pingpong" }, 1) { name = "timeline-loop", tooltip = "At the end" };
            loop.RegisterValueChangedCallback(_ => attempt(() => session.Timeline.SetLoop(Clip, (TimelineLoop)loop.index)));
            play = new Toggle { name = "timeline-play", text = "▶ Play", tooltip = "Play the clip in the scene view" };
            play.AddToClassList("timeline-switch");
            play.RegisterValueChangedCallback(e => Playing = e.newValue);
            record = new Toggle { name = "timeline-record", text = "● Record", tooltip = "Move, turn and scale in the scene view write keys at the playhead" };
            record.AddToClassList("timeline-switch");
            record.AddToClassList("timeline-record");
            record.RegisterValueChangedCallback(_ => Posed?.Invoke());
            time = new FloatField("At") { name = "timeline-time", tooltip = "Playhead, seconds" };
            time.AddToClassList("timeline-number");
            time.RegisterValueChangedCallback(e => Seek(e.newValue));
            ease = new DropdownField(Enum.GetValues(typeof(Ease)).Cast<Ease>().Select(TimelineJson.NameOf).ToList(), 0)
                { name = "timeline-ease", tooltip = "How the track leaves the chosen key" };
            ease.RegisterValueChangedCallback(_ =>
            {
                if (key.HasValue) attempt(() => session.Timeline.SetEase(Clip, key.Value.property, key.Value.index, (Ease)ease.index));
            });
            removeKey = Press("timeline-remove-key", "Delete key", "Delete the chosen key or event", DeleteKey);
            eventName = new TextField { name = "timeline-event", isDelayed = true, tooltip = "Name of the chosen event" };
            eventName.AddToClassList("timeline-name");
            eventName.RegisterValueChangedCallback(e =>
            {
                if (marker.HasValue) attempt(() => session.Timeline.RenameEvent(Clip, marker.Value, e.newValue.Trim()));
            });
            curves = new Toggle { name = "timeline-curve", text = "∿ Curve", tooltip = "The chosen track as a curve, with its keys and handles" };
            curves.AddToClassList("timeline-switch");
            curves.RegisterValueChangedCallback(_ => ShowCurve());
            foreach (var item in new VisualElement[] { clips, add, clipName, length, loop, first, remove, play, record, curves, time, ease, removeKey, eventName })
                bar.Add(item);
            Add(bar);

            empty = new Label { name = "timeline-empty" };
            empty.AddToClassList("hint");
            Add(empty);

            body = new ScrollView();
            body.AddToClassList("timeline-body");
            var top = Row(out var corner);
            corner.Add(new Label("Property"));
            ruler = new TimelineLane(this, null) { name = "timeline-ruler" };
            top.Add(ruler);
            body.Add(top);
            var moments = Row(out var told);
            told.Add(new Label("Events"));
            events = new TimelineLane(this, null, true) { name = "lane-events" };
            moments.Add(events);
            body.Add(moments);
            foreach (var (property, title, axis) in Rows)
            {
                var file = TimelineJson.NameOf(property);
                var row = Row(out var side);
                var label = new Label(title);
                label.AddToClassList("timeline-label");
                label.AddToClassList("axis-" + axis);
                var value = new FloatField { name = "key-value-" + file, isDelayed = true, tooltip = "Value at the playhead; typing writes a key" };
                value.AddToClassList("timeline-value");
                var changed = property;
                value.RegisterValueChangedCallback(e => attempt(() => session.Timeline.SetKey(Clip, changed, head, e.newValue)));
                var pin = Press("key-add-" + file, "◆", "Key the current value here",
                    () => attempt(() => session.Timeline.SetKey(Clip, changed, head, session.Timeline.ValueAt(Clip, changed, head))));
                pin.AddToClassList("timeline-pin");
                side.Add(label);
                side.Add(value);
                side.Add(pin);
                var lane = new TimelineLane(this, property) { name = "lane-" + file };
                row.Add(lane);
                body.Add(row);
                rows.Add((property, value, lane));
            }

            curve = new CurveView(this) { name = "curve-view" };
            body.Add(curve);
            Add(body);
            RegisterCallback<KeyDownEvent>(e =>
            {
                if (e.target is TextElement) return;
                if (e.keyCode == KeyCode.Space) Playing = !Playing;
                else if (e.keyCode == KeyCode.Delete || e.keyCode == KeyCode.Backspace) DeleteKey();
                else return;
                e.StopPropagation();
            });
            focusable = true;
            Refresh();
        }

        /// <summary>The scene view should be drawn again: the pose, or whether dragging records, changed.</summary>
        public event Action Posed;

        /// <summary>The clip on show as an index into the session's timeline, or -1.</summary>
        public int Clip { get; private set; } = -1;

        /// <summary>The playhead in seconds.</summary>
        public float Head => head;

        /// <summary>The key picked in the lanes.</summary>
        public (TimelineProperty property, int index)? Key => key;

        /// <summary>Whether the panel is on show; only then does the scene view show the pose.</summary>
        public bool Active
        {
            get => active;
            set
            {
                if (active == value) return;
                active = value;
                if (!value) Playing = false;
                Posed?.Invoke();
            }
        }

        /// <summary>Whether dragging in the scene view writes keys.</summary>
        public bool Recording
        {
            get => active && Clip >= 0 && record.value;
            set => record.value = value;
        }

        /// <summary>Whether the clip is running.</summary>
        public bool Playing
        {
            get => ticking != null;
            set
            {
                value &= active && Clip >= 0;
                play.SetValueWithoutNotify(value);
                if (value == Playing) return;
                if (!value)
                {
                    ticking.Pause();
                    ticking = null;
                    return;
                }

                ticked = Time.realtimeSinceStartupAsDouble;
                ticking = schedule.Execute(() =>
                {
                    var now = Time.realtimeSinceStartupAsDouble;
                    Advance((float)(now - ticked));
                    ticked = now;
                }).Every(15);
            }
        }

        /// <summary>What the scene view should show, or null.</summary>
        public ScenePose Pose => active && Clip >= 0 ? session.Timeline.Pose(Clip, Shown) : null;

        // Where the playhead is inside the clip: a ping pong runs back.
        public float Shown => Clip < 0 ? 0
            : TimelineClipData.LocalTime(session.Timeline.Clips[Clip].Length, session.Timeline.Clips[Clip].Loop, head);

        public void Show(StudioSession value)
        {
            session = value;
            chosen = 0;
            head = 0;
            key = null;
            marker = null;
            Playing = false;
            Refresh();
        }

        /// <summary>Runs the playhead on, as playing does.</summary>
        public void Advance(float seconds)
        {
            if (Clip < 0) return;
            var clip = session.Timeline.Clips[Clip];
            var period = clip.Loop == TimelineLoop.PingPong ? 2 * clip.Length : clip.Length;
            var next = head + seconds;
            if (clip.Loop == TimelineLoop.Once && next >= clip.Length)
            {
                next = clip.Length;
                Playing = false;
            }
            else if (clip.Loop != TimelineLoop.Once) next -= period * math.floor(next / period);

            head = next;
            ShowHead();
        }

        /// <summary>Puts the playhead at a time inside the clip.</summary>
        public void Seek(float seconds)
        {
            if (Clip < 0) return;
            head = float.IsNaN(seconds) ? 0 : math.clamp(seconds, 0, session.Timeline.Clips[Clip].Length);
            ShowHead();
        }

        public void Refresh()
        {
            var entity = session != null && session.Selection.Count > 0 ? session.Document.Find(session.Selection[0]) : null;
            spatial = entity?.Component(SceneSpace.PositionKey) != null;
            var found = entity == null || entity.Name.Length == 0 ? (IReadOnlyList<int>)new int[0] : session.Timeline.ClipsOf(entity.Name);
            chosen = math.clamp(chosen, 0, math.max(found.Count - 1, 0));
            Clip = found.Count == 0 ? -1 : found[chosen];
            clips.choices = found.Select(i => session.Timeline.Clips[i].Name).ToList();
            clips.SetValueWithoutNotify(Clip < 0 ? "—" : session.Timeline.Clips[Clip].Name);
            add.SetEnabled(entity != null);
            foreach (var item in new VisualElement[] { clips, clipName, length, loop, first, remove, play, record, time })
                item.SetEnabled(Clip >= 0);
            empty.style.display = Clip < 0 ? DisplayStyle.Flex : DisplayStyle.None;
            empty.text = entity == null ? "Select an entity to animate it." : "This entity has no clip yet: press + Clip.";
            body.style.display = Clip < 0 ? DisplayStyle.None : DisplayStyle.Flex;
            if (Clip < 0)
            {
                key = null;
                marker = null;
                Playing = false;
                clipName.SetValueWithoutNotify(string.Empty);
            }
            else
            {
                var clip = session.Timeline.Clips[Clip];
                clipName.SetValueWithoutNotify(clip.Name);
                length.SetValueWithoutNotify(clip.Length);
                loop.SetValueWithoutNotify(TimelineJson.NameOf(clip.Loop));
                first.SetEnabled(chosen > 0);
                head = math.min(head, clip.Loop == TimelineLoop.PingPong ? 2 * clip.Length : clip.Length);
                if (key.HasValue && key.Value.index >= clip.Keys(key.Value.property).Count) key = null;
                if (marker >= clip.Events.Count) marker = null;
            }

            ShowKey();
            ShowCurve();
            ShowHead();
        }

        // Picks a key and puts the playhead on it.
        internal void Pick(TimelineProperty property, int index)
        {
            key = (property, index);
            marker = null;
            ShowKey();
            ShowCurve();
            Seek(session.Timeline.Clips[Clip].Keys(property)[index].Time);
        }

        // Picks an event and puts the playhead on it.
        internal void PickEvent(int index)
        {
            marker = index;
            key = null;
            ShowKey();
            ShowCurve();
            Seek(session.Timeline.Clips[Clip].Events[index].Time);
        }

        /// <summary>The event picked in its lane.</summary>
        public int? Event => marker;

        internal IReadOnlyList<TimelineMarker> Events => Clip < 0 ? new TimelineMarker[0] : session.Timeline.Clips[Clip].Events;

        internal IDisposable BeginEventDrag() => session.Timeline.Gesture("Move event");

        internal void DragEvent(float seconds, bool free)
        {
            if (!marker.HasValue) return;
            if (!free) seconds = Snap(seconds);
            attempt(() =>
            {
                marker = session.Timeline.MoveEvent(Clip, marker.Value, seconds);
                Seek(session.Timeline.Clips[Clip].Events[marker.Value].Time);
            });
        }

        internal void AddEvent(float seconds) =>
            attempt(() => PickEvent(session.Timeline.AddEvent(Clip, math.clamp(Snap(seconds), 0, Length), "event")));

        // The values of a track, evenly spread over the clip.
        internal void Trace(TimelineProperty property, float[] into) => session.Timeline.Trace(Clip, property, into);

        internal IDisposable BeginCurveDrag(string name) => session.Timeline.Gesture(name);

        // Moves the chosen key to a time and a value.
        internal void DragKeyTo(float seconds, float value, bool free)
        {
            if (!key.HasValue) return;
            DragKey(seconds, free);
            var (property, index) = key.Value;
            attempt(() => session.Timeline.SetKey(Clip, property, session.Timeline.Clips[Clip].Keys(property)[index].Time, value));
        }

        internal void Bend(float4 handles)
        {
            if (!key.HasValue) return;
            attempt(() => session.Timeline.SetCurve(Clip, key.Value.property, key.Value.index, handles));
        }

        private static float Snap(float seconds) => math.round(seconds / SnapSeconds) * SnapSeconds;

        // The curve of the chosen key's track stands where the rows of the properties are.
        private void ShowCurve()
        {
            var on = curves.value && Clip >= 0;
            foreach (var (property, _, lane) in rows)
                lane.parent.style.display = on || !Offered(property) ? DisplayStyle.None : DisplayStyle.Flex;
            curve.style.display = on ? DisplayStyle.Flex : DisplayStyle.None;
            curve.MarkDirtyRepaint();
        }

        // Depth belongs to space and opacity to sprites; a track the clip has anyway is never hidden.
        private bool Offered(TimelineProperty property)
        {
            if (KeysOf(property).Count > 0) return true;
            if (property == TimelineProperty.PositionZ || property == TimelineProperty.ScaleZ) return spatial;
            return property != TimelineProperty.Alpha || !spatial;
        }

        internal IReadOnlyList<TimelineKey> KeysOf(TimelineProperty property) =>
            Clip < 0 ? new TimelineKey[0] : session.Timeline.Clips[Clip].Keys(property);

        internal float Length => Clip < 0 ? 1 : session.Timeline.Clips[Clip].Length;

        internal IDisposable BeginKeyDrag() => session.Timeline.Gesture("Move key");

        internal void DragKey(float seconds, bool free)
        {
            if (!key.HasValue) return;
            if (!free) seconds = Snap(seconds);
            var property = key.Value.property;
            attempt(() =>
            {
                var index = session.Timeline.MoveKey(Clip, property, key.Value.index, seconds);
                key = (property, index);
                Seek(session.Timeline.Clips[Clip].Keys(property)[index].Time);
            });
        }

        internal void Scrub(float seconds, bool free) => Seek(free ? seconds : Snap(seconds));

        internal void AddKey(TimelineProperty property, float seconds)
        {
            seconds = math.clamp(Snap(seconds), 0, Length);
            attempt(() =>
            {
                session.Timeline.SetKey(Clip, property, seconds, session.Timeline.ValueAt(Clip, property, seconds));
                var keys = session.Timeline.Clips[Clip].Keys(property);
                for (var i = 0; i < keys.Count; i++)
                    if (math.abs(keys[i].Time - seconds) < 0.001f) Pick(property, i);
            });
        }

        private void DeleteKey()
        {
            if (marker.HasValue)
            {
                var index = marker.Value;
                marker = null;
                attempt(() => session.Timeline.RemoveEvent(Clip, index));
                return;
            }

            if (!key.HasValue) return;
            var gone = key.Value;
            key = null;
            attempt(() => session.Timeline.RemoveKey(Clip, gone.property, gone.index));
        }

        private void NewClip() => attempt(() =>
        {
            var index = session.AddTimeline(session.Selection[0]);
            var entity = session.Timeline.Clips[index].Entity;
            chosen = session.Timeline.ClipsOf(entity).Count - 1;
            head = 0;
            Refresh();
        });

        private void ShowKey()
        {
            ease.SetEnabled(key.HasValue);
            removeKey.SetEnabled(key.HasValue || marker.HasValue);
            eventName.SetEnabled(marker.HasValue);
            eventName.SetValueWithoutNotify(marker.HasValue ? session.Timeline.Clips[Clip].Events[marker.Value].Name : string.Empty);
            if (key.HasValue)
                ease.SetValueWithoutNotify(TimelineJson.NameOf(session.Timeline.Clips[Clip].Keys(key.Value.property)[key.Value.index].Ease));
        }

        // The parts that follow the playhead.
        private void ShowHead()
        {
            var shown = Shown;
            time.SetValueWithoutNotify((float)Math.Round(shown, 3));
            if (Clip >= 0)
                foreach (var (property, value, _) in rows)
                {
                    value.SetValueWithoutNotify((float)Math.Round(session.Timeline.ValueAt(Clip, property, shown), 3));
                    value.EnableInClassList("keyed", session.Timeline.Clips[Clip].Keys(property).Count > 0);
                }

            ruler.Show();
            events.Show();
            foreach (var (_, _, lane) in rows) lane.Show();
            curve.MarkDirtyRepaint();
            if (active) Posed?.Invoke();
        }

        private static VisualElement Row(out VisualElement side)
        {
            var row = new VisualElement();
            row.AddToClassList("timeline-row");
            side = new VisualElement();
            side.AddToClassList("timeline-side");
            row.Add(side);
            return row;
        }

        private static Button Press(string name, string text, string tooltip, Action run) =>
            new Button(run) { name = name, text = text, tooltip = tooltip };

        internal static string Seconds(float value) => value.ToString("0.##", CultureInfo.InvariantCulture) + " s";
    }

    /// <summary>
    /// The strip of one property, of the events, or the ruler when it is neither: the playhead, and the keys or events as
    /// diamonds. Press to scrub, drag a diamond to move it, double click to add one.
    /// </summary>
    internal sealed class TimelineLane : VisualElement
    {
        private const float Margin = 8;
        private const float Reach = 7;
        private const int Ticks = 10;

        private readonly TimelinePanel panel;
        private readonly TimelineProperty? property;
        private readonly bool events;
        private readonly List<Label> marks = new List<Label>();
        private IDisposable gesture;
        private bool scrubbing;

        public TimelineLane(TimelinePanel panel, TimelineProperty? property, bool events = false)
        {
            this.panel = panel;
            this.property = property;
            this.events = events;
            AddToClassList("timeline-lane");
            if (property == null && !events)
            {
                AddToClassList("timeline-ruler");
                for (var i = 0; i <= Ticks; i += 2)
                {
                    var mark = new Label { pickingMode = PickingMode.Ignore };
                    mark.AddToClassList("timeline-mark");
                    marks.Add(mark);
                    Add(mark);
                }
            }

            generateVisualContent += Paint;
            RegisterCallback<GeometryChangedEvent>(_ => Show());
            RegisterCallback<PointerDownEvent>(e =>
            {
                if (e.button != 0 || panel.Clip < 0) return;
                this.CapturePointer(e.pointerId);
                Down(e.localPosition.x, e.clickCount, e.actionKey);
                e.StopPropagation();
            });
            RegisterCallback<PointerMoveEvent>(e => Drag(e.localPosition.x, e.actionKey));
            RegisterCallback<PointerUpEvent>(e =>
            {
                this.ReleasePointer(e.pointerId);
                Up();
            });
            RegisterCallback<PointerCaptureOutEvent>(_ => Up());
        }

        private float Width => float.IsNaN(contentRect.width) || contentRect.width < 2 * Margin + 1 ? 400 : contentRect.width;

        public float At(float seconds) => Margin + seconds / panel.Length * (Width - 2 * Margin);

        public float TimeAt(float x) => math.clamp((x - Margin) / (Width - 2 * Margin), 0, 1) * panel.Length;

        public void Down(float x, int clicks, bool free)
        {
            if (property.HasValue || events)
            {
                var times = Times();
                for (var i = 0; i < times.Count; i++)
                {
                    if (math.abs(At(times[i]) - x) > Reach) continue;
                    if (events) panel.PickEvent(i);
                    else panel.Pick(property.Value, i);
                    gesture = events ? panel.BeginEventDrag() : panel.BeginKeyDrag();
                    return;
                }

                if (clicks == 2)
                {
                    if (events) panel.AddEvent(TimeAt(x));
                    else panel.AddKey(property.Value, TimeAt(x));
                    return;
                }
            }

            scrubbing = true;
            panel.Scrub(TimeAt(x), free);
        }

        public void Drag(float x, bool free)
        {
            if (gesture != null && events) panel.DragEvent(TimeAt(x), free);
            else if (gesture != null) panel.DragKey(TimeAt(x), free);
            else if (scrubbing) panel.Scrub(TimeAt(x), free);
        }

        private IReadOnlyList<float> Times() => events
            ? panel.Events.Select(e => e.Time).ToList()
            : panel.KeysOf(property.Value).Select(k => k.Time).ToList();

        public void Up()
        {
            scrubbing = false;
            gesture?.Dispose();
            gesture = null;
        }

        public void Show()
        {
            for (var i = 0; i < marks.Count; i++)
            {
                var seconds = panel.Length * i / (marks.Count - 1);
                marks[i].text = TimelinePanel.Seconds(seconds);
                marks[i].style.left = math.clamp(At(seconds) - 14, 0, math.max(Width - 34, 0));
            }

            MarkDirtyRepaint();
        }

        private void Paint(MeshGenerationContext context)
        {
            if (panel.Clip < 0) return;
            var painter = context.painter2D;
            var height = contentRect.height;
            painter.lineWidth = 1;
            for (var i = 0; i <= Ticks; i++)
            {
                var x = At(panel.Length * i / Ticks);
                painter.strokeColor = new Color(1, 1, 1, i % 2 == 0 ? 0.16f : 0.07f);
                Line(painter, new Vector2(x, property.HasValue ? 0 : height - 5), new Vector2(x, height));
            }

            if (property.HasValue || events)
            {
                var times = Times();
                var middle = height / 2;
                if (property.HasValue && times.Count > 1)
                {
                    painter.strokeColor = new Color(1, 0.62f, 0.3f, 0.45f);
                    painter.lineWidth = 2;
                    Line(painter, new Vector2(At(times[0]), middle), new Vector2(At(times[times.Count - 1]), middle));
                }

                for (var i = 0; i < times.Count; i++)
                {
                    var chosen = events ? panel.Event == i
                        : panel.Key.HasValue && panel.Key.Value.property == property && panel.Key.Value.index == i;
                    Diamond(painter, new Vector2(At(times[i]), middle),
                        chosen ? Color.white : events ? new Color(0.55f, 0.85f, 0.5f) : new Color(1, 0.62f, 0.3f));
                }
            }

            painter.strokeColor = new Color(0.4f, 0.75f, 1);
            painter.lineWidth = 2;
            var head = At(panel.Shown);
            Line(painter, new Vector2(head, 0), new Vector2(head, height));
        }

        internal static void Diamond(Painter2D painter, Vector2 center, Color color)
        {
            painter.fillColor = color;
            painter.BeginPath();
            painter.MoveTo(center + new Vector2(0, -6));
            painter.LineTo(center + new Vector2(5, 0));
            painter.LineTo(center + new Vector2(0, 6));
            painter.LineTo(center + new Vector2(-5, 0));
            painter.ClosePath();
            painter.Fill();
        }

        internal static void Line(Painter2D painter, Vector2 from, Vector2 to)
        {
            painter.BeginPath();
            painter.MoveTo(from);
            painter.LineTo(to);
            painter.Stroke();
        }
    }
}
