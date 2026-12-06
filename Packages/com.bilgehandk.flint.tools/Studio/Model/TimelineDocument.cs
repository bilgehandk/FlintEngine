using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using Flint.Core;
using Flint.Core3D;
using Unity.Mathematics;

namespace Flint.Studio
{
    /// <summary>One keyframe clip being edited. Key values are as the file writes them: rotations in degrees.</summary>
    public sealed class EditedTimeline
    {
        private static readonly TimelineKey[] None = new TimelineKey[0];
        private static readonly TimelineMarker[] Quiet = new TimelineMarker[0];
        private readonly TimelineKey[][] tracks;
        private readonly TimelineMarker[] events;

        internal EditedTimeline(string entity, string name, float length, TimelineLoop loop, TimelineKey[][] tracks,
            TimelineMarker[] events = null)
        {
            this.events = events ?? Quiet;
            Entity = entity;
            Name = name;
            Length = length;
            Loop = loop;
            this.tracks = tracks;
        }

        /// <summary>Name of the entity it moves.</summary>
        public string Entity { get; }
        /// <summary>Name the game looks the clip up by.</summary>
        public string Name { get; }
        /// <summary>Seconds from start to end.</summary>
        public float Length { get; }
        /// <summary>What happens at the end.</summary>
        public TimelineLoop Loop { get; }

        /// <summary>The keys of a property in ascending time; empty when it has no track.</summary>
        public IReadOnlyList<TimelineKey> Keys(TimelineProperty property) => tracks[(int)property] ?? None;
        /// <summary>The events in order of time.</summary>
        public IReadOnlyList<TimelineMarker> Events => events;

        internal static TimelineKey[][] NoTracks() => new TimelineKey[(int)TimelineProperty.ScaleZ + 1][];

        internal EditedTimeline With(string entity = null, string name = null, float? length = null, TimelineLoop? loop = null) =>
            new EditedTimeline(entity ?? Entity, name ?? Name, length ?? Length, loop ?? Loop, tracks, events);

        internal EditedTimeline WithKeys(TimelineProperty property, TimelineKey[] keys)
        {
            var copy = (TimelineKey[][])tracks.Clone();
            copy[(int)property] = keys.Length == 0 ? null : keys;
            return new EditedTimeline(Entity, Name, Length, Loop, copy, events);
        }

        internal EditedTimeline WithEvents(TimelineMarker[] next) => new EditedTimeline(Entity, Name, Length, Loop, tracks, next);
    }

    /// <summary>How one entity looks at one moment of a clip, for showing it in the scene view.</summary>
    public sealed class ScenePose
    {
        private readonly EditedTimeline clip;
        private readonly float time;

        internal ScenePose(EditedTimeline clip, float time)
        {
            this.clip = clip;
            this.time = time;
        }

        /// <summary>Name of the posed entity.</summary>
        public string Entity => clip.Entity;

        /// <summary>Moves the posed entity's position, as read from the scene, to where the clip has it.</summary>
        public void Move(ref float2 position)
        {
            position.x += TimelineDocument.Sample(clip, TimelineProperty.PositionX, time);
            position.y += TimelineDocument.Sample(clip, TimelineProperty.PositionY, time);
        }

        // An entity in space, as the clip has it: moved, turned further and sized, as the game does it.
        internal void Place(ref SpaceEntity entity)
        {
            entity.Position += new float3(At(TimelineProperty.PositionX), At(TimelineProperty.PositionY), At(TimelineProperty.PositionZ));
            var turn = new float3(At(TimelineProperty.RotationX), At(TimelineProperty.RotationY), At(TimelineProperty.RotationZ));
            entity.Rotation = TimelineBase3D.Turned(entity.Rotation, math.radians(turn));
            entity.Scale *= new float3(At(TimelineProperty.ScaleX), At(TimelineProperty.ScaleY), At(TimelineProperty.ScaleZ));
        }

        private float At(TimelineProperty property) => TimelineDocument.Sample(clip, property, time);

        // The frame, which is the posed entity's own place within its parent, as the clip has it.
        internal Frame2D Apply(in Frame2D frame)
        {
            var position = frame.Position;
            var scale = frame.Scale;
            var rotation = frame.Rotation;
            float2 tilt = 0;
            uint color = 0;
            Move(ref position);
            Change(ref scale, ref tilt, ref rotation, ref color);
            return new Frame2D(position, rotation, scale);
        }

        internal void Change(ref float2 scale, ref float2 tilt, ref float rotation, ref uint color)
        {
            scale.x *= TimelineDocument.Sample(clip, TimelineProperty.ScaleX, time);
            scale.y *= TimelineDocument.Sample(clip, TimelineProperty.ScaleY, time);
            tilt.x += math.radians(TimelineDocument.Sample(clip, TimelineProperty.RotationX, time));
            tilt.y += math.radians(TimelineDocument.Sample(clip, TimelineProperty.RotationY, time));
            rotation += math.radians(TimelineDocument.Sample(clip, TimelineProperty.RotationZ, time));
            var alpha = (color >> 24) * TimelineDocument.Sample(clip, TimelineProperty.Alpha, time);
            color = color & 0x00FFFFFFu | (uint)math.clamp(alpha + 0.5f, 0, 255) << 24;
        }
    }

    /// <summary>
    /// The keyframe clips of a scene (<c>*.timeline.json</c>) being edited. A change is accepted only when the content
    /// compiler accepts the file it gives.
    /// </summary>
    public sealed class TimelineDocument : IEditedDocument
    {
        // Keys closer than this are the same moment.
        private const float SameTime = 0.0005f;
        // The handles a key gets when it is first given a curve of its own: soft at both ends.
        private static readonly float4 Soft = new float4(0.42f, 0, 0.58f, 1);

        private readonly History<EditedTimeline[]> history;

        private TimelineDocument(EditedTimeline[] clips)
        {
            history = new History<EditedTimeline[]>(clips, Write(clips), () => Changed?.Invoke());
        }

        /// <inheritdoc />
        public event Action Changed;

        /// <summary>The clips in file order; the first one of an entity plays from the start.</summary>
        public IReadOnlyList<EditedTimeline> Clips => history.State;
        /// <inheritdoc />
        public bool IsDirty => history.IsDirty;
        /// <inheritdoc />
        public bool CanUndo => history.Depth > 0;
        /// <inheritdoc />
        public bool CanRedo => history.CanRedo;
        /// <summary>Whether there is no clip.</summary>
        public bool IsEmpty => history.State.Length == 0;
        /// <summary>Name of the change <see cref="Undo"/> would revert, or null.</summary>
        public string UndoName => history.UndoName;
        /// <summary>Name of the change <see cref="Redo"/> would apply again, or null.</summary>
        public string RedoName => history.RedoName;
        internal int UndoDepth => history.Depth;

        /// <summary>A file without clips.</summary>
        public static TimelineDocument Empty() => new TimelineDocument(new EditedTimeline[0]);

        /// <summary>Reads the text of a timeline file.</summary>
        public static TimelineDocument Parse(string json) => new TimelineDocument(Read(json));

        /// <summary>Unsaved work against the text its file holds now.</summary>
        public static TimelineDocument Restore(string unsaved, string saved)
        {
            var document = Parse(unsaved);
            document.history.SetSaved(Write(Read(saved)));
            return document;
        }

        /// <summary>The value a property has without keys: no offset, or the factor one.</summary>
        public static float Rest(TimelineProperty property) => property == TimelineProperty.ScaleX || property == TimelineProperty.ScaleY
            || property == TimelineProperty.ScaleZ || property == TimelineProperty.Alpha ? 1 : 0;

        /// <summary>Indices of the clips of an entity, in file order.</summary>
        public IReadOnlyList<int> ClipsOf(string entity)
        {
            var found = new List<int>();
            for (var i = 0; i < Clips.Count; i++)
                if (Clips[i].Entity == entity) found.Add(i);
            return found;
        }

        /// <summary>The value of a property at a time inside a clip.</summary>
        public float ValueAt(int clip, TimelineProperty property, float time) => Sample(Clips[clip], property, time);

        /// <summary>The entity of a clip as it looks at a time.</summary>
        public ScenePose Pose(int clip, float time) => new ScenePose(Clips[clip], time);

        /// <summary>Adds an empty looping clip of one second for an entity and returns its index.</summary>
        public int Add(string entity)
        {
            var name = "clip";
            for (var i = 2; Clips.Any(c => c.Entity == entity && c.Name == name); i++) name = "clip " + i.ToString(CultureInfo.InvariantCulture);
            var clip = new EditedTimeline(entity ?? string.Empty, name, 1, TimelineLoop.Loop, EditedTimeline.NoTracks());
            Apply("Add clip", history.State.Append(clip).ToArray());
            return Clips.Count - 1;
        }

        /// <summary>Removes a clip.</summary>
        public void Remove(int clip)
        {
            var gone = Clips[clip];
            Apply("Remove clip", history.State.Where(c => c != gone).ToArray());
        }

        /// <summary>Gives a clip another name.</summary>
        public void Rename(int clip, string name) => Replace("Rename clip", clip, c => c.With(name: name ?? string.Empty));

        /// <summary>Sets how long a clip is; keys must still fit.</summary>
        public void SetLength(int clip, float seconds) => Replace("Set length", clip, c => c.With(length: Quantized(seconds, 1000)));

        /// <summary>Sets what a clip does at its end.</summary>
        public void SetLoop(int clip, TimelineLoop loop) => Replace("Set loop", clip, c => c.With(loop: loop));

        /// <summary>Moves a clip before the others of its entity, so the game starts with it; returns its new index.</summary>
        public int PlayFirst(int clip)
        {
            var chosen = Clips[clip];
            var first = ClipsOf(chosen.Entity)[0];
            if (first == clip) return clip;
            var next = history.State.ToList();
            next.RemoveAt(clip);
            next.Insert(first, chosen);
            Apply("Play first", next.ToArray());
            return first;
        }

        /// <summary>Hands the clips of an entity to its new name.</summary>
        public void RenameEntity(string from, string to)
        {
            if (ClipsOf(from).Count == 0) return;
            Apply("Rename entity", history.State.Select(c => c.Entity == from ? c.With(entity: to) : c).ToArray());
        }

        /// <summary>Puts a value at a time: a new key, or another value for the key already there.</summary>
        public void SetKey(int clip, TimelineProperty property, float time, float value)
        {
            time = Quantized(time, 1000);
            value = Quantized(value, 10000);
            Edit("Set key", clip, property, keys =>
            {
                var at = IndexAt(keys, time);
                if (at >= 0) keys[at] = keys[at].With(keys[at].Time, value);
                else keys.Insert(keys.Count(k => k.Time < time), new TimelineKey(time, value));
            });
        }

        /// <summary>Removes a key; the track goes with its last one.</summary>
        public void RemoveKey(int clip, TimelineProperty property, int key) =>
            Edit("Remove key", clip, property, keys => keys.RemoveAt(key));

        /// <summary>Changes how a track leaves a key.</summary>
        public void SetEase(int clip, TimelineProperty property, int key, Ease ease) =>
            Edit("Set easing", clip, property, keys =>
            {
                var old = keys[key];
                keys[key] = ease != Ease.Curve ? new TimelineKey(old.Time, old.Value, ease)
                    : new TimelineKey(old.Time, old.Value, old.Ease == Ease.Curve ? old.Curve : Soft);
            });

        /// <summary>
        /// Moves a key to another time, kept inside the clip; a key already there gives way. Returns the new index.
        /// </summary>
        public int MoveKey(int clip, TimelineProperty property, int key, float time)
        {
            time = Quantized(math.clamp(time, 0, Clips[clip].Length), 1000);
            var index = key;
            Edit("Move key", clip, property, keys =>
            {
                var moved = keys[key];
                keys.RemoveAt(key);
                var there = IndexAt(keys, time);
                if (there >= 0) keys.RemoveAt(there);
                index = keys.Count(k => k.Time < time);
                keys.Insert(index, moved.With(time, moved.Value));
            });
            return index;
        }

        /// <summary>
        /// Gives the way a track leaves a key a curve of its own, see <see cref="Easing.Bezier"/>; the handle times are
        /// kept between 0 and 1.
        /// </summary>
        public void SetCurve(int clip, TimelineProperty property, int key, float4 curve)
        {
            curve.x = math.saturate(curve.x);
            curve.z = math.saturate(curve.z);
            for (var i = 0; i < 4; i++) curve[i] = Quantized(curve[i], 10000);
            Edit("Set curve", clip, property, keys => keys[key] = new TimelineKey(keys[key].Time, keys[key].Value, curve));
        }

        /// <summary>The values of a property at evenly spread times from the start of a clip to its end.</summary>
        public void Trace(int clip, TimelineProperty property, float[] into)
        {
            var edited = Clips[clip];
            var data = edited.Keys(property).Count == 0 ? null : Single(edited, property);
            for (var i = 0; i < into.Length; i++)
            {
                var value = Rest(property);
                data?.TrySample(property, edited.Length * i / math.max(into.Length - 1, 1), out value);
                into[i] = value;
            }
        }

        /// <summary>Adds an event and returns its index among the events of the clip.</summary>
        public int AddEvent(int clip, float time, string name)
        {
            var index = 0;
            EditEvents("Add event", clip, events => index = Insert(events, clip, new TimelineMarker(time, name)));
            return index;
        }

        /// <summary>Moves an event to another time, kept inside the clip, and returns its new index.</summary>
        public int MoveEvent(int clip, int index, float time)
        {
            var moved = index;
            EditEvents("Move event", clip, events =>
            {
                var name = events[index].Name;
                events.RemoveAt(index);
                moved = Insert(events, clip, new TimelineMarker(time, name));
            });
            return moved;
        }

        /// <summary>Gives an event another name.</summary>
        public void RenameEvent(int clip, int index, string name) =>
            EditEvents("Rename event", clip, events => events[index] = new TimelineMarker(events[index].Time, name ?? string.Empty));

        /// <summary>Removes an event.</summary>
        public void RemoveEvent(int clip, int index) => EditEvents("Remove event", clip, events => events.RemoveAt(index));

        private int Insert(List<TimelineMarker> events, int clip, TimelineMarker marker)
        {
            var time = Quantized(math.clamp(marker.Time, 0, Clips[clip].Length), 1000);
            var at = events.Count(e => e.Time <= time);
            events.Insert(at, new TimelineMarker(time, marker.Name ?? string.Empty));
            return at;
        }

        private void EditEvents(string name, int clip, Action<List<TimelineMarker>> edit) => Replace(name, clip, c =>
        {
            var events = c.Events.ToList();
            edit(events);
            return c.WithEvents(events.ToArray());
        });

        /// <summary>Makes every change until the result is disposed a single undo step.</summary>
        public IDisposable Gesture(string name) => history.Gesture(name);

        /// <inheritdoc />
        public void Undo() => history.Undo();

        /// <inheritdoc />
        public void Redo() => history.Redo();

        /// <summary>Remembers the current text as saved.</summary>
        public void MarkSaved() => history.MarkSaved();

        /// <inheritdoc />
        public string ToJson() => history.Text;

        /// <inheritdoc />
        public void Save(string path)
        {
            StudioSession.Write(path, history.Text);
            history.MarkSaved();
            Changed?.Invoke();
        }

        internal static float Sample(EditedTimeline clip, TimelineProperty property, float time)
        {
            if (clip.Keys(property).Count == 0) return Rest(property);
            Single(clip, property).TrySample(property, time, out var value);
            return value;
        }

        // A clip of this one track in the file's units, to sample it as the engine does.
        private static TimelineClipData Single(EditedTimeline clip, TimelineProperty property)
        {
            var keys = clip.Keys(property);
            return new TimelineClipData("pose", "pose", math.max(clip.Length, keys[keys.Count - 1].Time), TimelineLoop.Once,
                new[] { new TimelineTrackData(property, keys) });
        }

        private static int IndexAt(IReadOnlyList<TimelineKey> keys, float time)
        {
            for (var i = 0; i < keys.Count; i++)
                if (math.abs(keys[i].Time - time) <= SameTime) return i;
            return -1;
        }

        private static float Quantized(float value, int steps) => (float)(Math.Round((double)value * steps) / steps);

        private void Edit(string name, int clip, TimelineProperty property, Action<List<TimelineKey>> edit) => Replace(name, clip, c =>
        {
            var keys = c.Keys(property).ToList();
            edit(keys);
            return c.WithKeys(property, keys.ToArray());
        });

        private void Replace(string name, int clip, Func<EditedTimeline, EditedTimeline> change)
        {
            var next = (EditedTimeline[])history.State.Clone();
            next[clip] = change(next[clip]);
            Apply(name, next);
        }

        private void Apply(string name, EditedTimeline[] next)
        {
            var text = Write(next);
            if (text == history.Text) return;
            TimelineJson.Parse(text);
            history.Apply(name, next, text);
        }

        private static EditedTimeline[] Read(string json) => TimelineJson.Parse(json).Clips.Select(clip =>
        {
            var tracks = EditedTimeline.NoTracks();
            foreach (var track in clip.Tracks)
                tracks[(int)track.Property] = track.Keys.Select(k => !TimelineJson.IsAngle(track.Property) ? k
                    : k.With(k.Time, Quantized(math.degrees(k.Value), 10000))).ToArray();
            return new EditedTimeline(clip.Entity, clip.Name, clip.Length, clip.Loop, tracks, clip.Events.ToArray());
        }).ToArray();

        // One key per line, so that version control shows exactly what changed.
        private static string Write(EditedTimeline[] clips)
        {
            var to = new StringBuilder("{\n  \"format\": \"flint.timeline\",\n  \"version\": 1,\n  \"clips\": [");
            for (var c = 0; c < clips.Length; c++)
            {
                var clip = clips[c];
                to.Append(c == 0 ? "\n    { \"entity\": " : ",\n    { \"entity\": ");
                SceneValue.Quote(to, clip.Entity);
                to.Append(", \"name\": ");
                SceneValue.Quote(to, clip.Name);
                to.Append(", \"length\": ").Append(Number(clip.Length));
                to.Append(", \"loop\": \"").Append(TimelineJson.NameOf(clip.Loop)).Append('"');
                if (clip.Events.Count > 0)
                {
                    to.Append(", \"events\": [");
                    for (var e = 0; e < clip.Events.Count; e++)
                    {
                        to.Append(e == 0 ? " { \"t\": " : ", { \"t\": ").Append(Number(clip.Events[e].Time)).Append(", \"name\": ");
                        SceneValue.Quote(to, clip.Events[e].Name);
                        to.Append(" }");
                    }

                    to.Append(" ]");
                }

                to.Append(", \"tracks\": [");
                var first = true;
                for (var p = TimelineProperty.PositionX; p <= TimelineProperty.ScaleZ; p++)
                {
                    var keys = clip.Keys(p);
                    if (keys.Count == 0) continue;
                    to.Append(first ? "\n      { \"property\": \"" : ",\n      { \"property\": \"").Append(TimelineJson.NameOf(p)).Append("\", \"keys\": [");
                    first = false;
                    for (var k = 0; k < keys.Count; k++)
                    {
                        to.Append(k == 0 ? "\n        { \"t\": " : ",\n        { \"t\": ").Append(Number(keys[k].Time));
                        to.Append(", \"v\": ").Append(Number(keys[k].Value));
                        if (keys[k].Ease != Ease.Linear) to.Append(", \"ease\": \"").Append(TimelineJson.NameOf(keys[k].Ease)).Append('"');
                        if (keys[k].Ease == Ease.Curve)
                        {
                            var curve = keys[k].Curve;
                            to.Append(", \"curve\": [").Append(Number(curve.x)).Append(", ").Append(Number(curve.y)).Append(", ")
                                .Append(Number(curve.z)).Append(", ").Append(Number(curve.w)).Append(']');
                        }
                        to.Append(" }");
                    }

                    to.Append(" ] }");
                }

                to.Append(" ] }");
            }

            return to.Append(clips.Length == 0 ? "]\n}\n" : "\n  ]\n}\n").ToString();
        }

        private static string Number(float value) => value.ToString("R", CultureInfo.InvariantCulture);
    }
}
