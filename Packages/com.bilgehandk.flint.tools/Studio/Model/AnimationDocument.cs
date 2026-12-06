using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using Flint.Core;

namespace Flint.Studio
{
    /// <summary>One frame of a clip being edited.</summary>
    public readonly struct EditedFrame
    {
        /// <summary>Sprite name.</summary>
        public readonly string Sprite;
        /// <summary>Seconds the frame lasts, or null to follow the clip's frames per second.</summary>
        public readonly float? Duration;

        internal EditedFrame(string sprite, float? duration)
        {
            Sprite = sprite;
            Duration = duration;
        }
    }

    /// <summary>One clip being edited.</summary>
    public sealed class EditedClip
    {
        internal EditedClip(string name, bool loop, float fps, EditedFrame[] frames)
        {
            Name = name;
            Loop = loop;
            Fps = fps;
            Frames = Array.AsReadOnly(frames);
        }

        /// <summary>Name the game looks the clip up by.</summary>
        public string Name { get; }
        /// <summary>Whether it starts over at its end.</summary>
        public bool Loop { get; }
        /// <summary>Frames per second of the frames without their own duration; zero when the file names none.</summary>
        public float Fps { get; }
        /// <summary>Frames in playing order.</summary>
        public IReadOnlyList<EditedFrame> Frames { get; }
        /// <summary>Seconds from start to end.</summary>
        public float Length => StartOf(Frames.Count);

        /// <summary>Seconds a frame lasts.</summary>
        public float DurationOf(int frame) => Frames[frame].Duration ?? 1 / Fps;

        /// <summary>The time at which a frame begins; the frame count gives the end of the clip.</summary>
        public float StartOf(int frame)
        {
            var start = 0f;
            for (var i = 0; i < frame; i++) start += DurationOf(i);
            return start;
        }

        /// <summary>The frame the game shows this long after starting the clip.</summary>
        public int FrameAt(float time)
        {
            if (float.IsNaN(time) || float.IsInfinity(time)) return 0;
            var length = Length;
            if (Loop && (time >= length || time < 0))
            {
                time -= length * (float)Math.Floor(time / length);
                if (!(time >= 0 && time < length)) time = 0;
            }

            var end = 0f;
            for (var i = 0; i < Frames.Count - 1; i++)
            {
                end += DurationOf(i);
                if (end > time) return i;
            }

            return Frames.Count - 1;
        }
    }

    /// <summary>
    /// An animation file (<c>*.anim.json</c>) being edited. A change is accepted only when the content compiler accepts
    /// the file it gives.
    /// </summary>
    public sealed class AnimationDocument : IEditedDocument
    {
        /// <summary>Frames per second of a new clip.</summary>
        public const float DefaultFps = 8;

        private readonly History<EditedClip[]> history;

        private AnimationDocument(EditedClip[] clips)
        {
            history = new History<EditedClip[]>(clips, Write(clips), () => Changed?.Invoke());
        }

        /// <inheritdoc />
        public event Action Changed;

        /// <summary>The clips in file order.</summary>
        public IReadOnlyList<EditedClip> Clips => history.State;
        /// <inheritdoc />
        public bool IsDirty => history.IsDirty;
        /// <inheritdoc />
        public bool CanUndo => history.Depth > 0;
        /// <inheritdoc />
        public bool CanRedo => history.CanRedo;

        /// <summary>A file without clips.</summary>
        public static AnimationDocument Empty() => new AnimationDocument(Array.Empty<EditedClip>());

        /// <summary>Reads the text of an animation file.</summary>
        public static AnimationDocument Parse(string json) => new AnimationDocument(Read(json));

        /// <summary>Reads an animation file.</summary>
        public static AnimationDocument Open(string path) => Parse(File.ReadAllText(path));

        /// <summary>Unsaved work against the text its file holds now.</summary>
        public static AnimationDocument Restore(string unsaved, string saved)
        {
            var document = Parse(unsaved);
            document.history.SetSaved(Write(Read(saved)));
            return document;
        }

        /// <summary>The clip of this name, or null.</summary>
        public EditedClip Find(string name) => history.State.FirstOrDefault(c => c.Name == name);

        /// <summary>Adds a looping clip of these sprites, named after the first, and returns its name.</summary>
        public string AddClip(IReadOnlyList<string> sprites)
        {
            if (sprites == null || sprites.Count == 0) throw new FlintAssetException("A clip needs at least one frame.");
            var stem = sprites[0].TrimEnd('0', '1', '2', '3', '4', '5', '6', '7', '8', '9');
            if (stem.Length == 0) stem = "clip";
            var name = stem;
            for (var i = 2; Find(name) != null; i++) name = stem + "-" + i.ToString(CultureInfo.InvariantCulture);
            var clip = new EditedClip(name, true, DefaultFps, sprites.Select(s => new EditedFrame(s, null)).ToArray());
            Apply("Add clip", history.State.Append(clip).ToArray());
            return name;
        }

        /// <summary>Removes a clip.</summary>
        public void RemoveClip(string name)
        {
            var clip = Require(name);
            Apply("Remove clip", history.State.Where(c => c != clip).ToArray());
        }

        /// <summary>Gives a clip another name.</summary>
        public void Rename(string name, string newName) =>
            Replace("Rename clip", name, c => new EditedClip(newName ?? string.Empty, c.Loop, c.Fps, c.Frames.ToArray()));

        /// <summary>Switches looping.</summary>
        public void SetLoop(string name, bool loop) =>
            Replace("Set loop", name, c => new EditedClip(c.Name, loop, c.Fps, c.Frames.ToArray()));

        /// <summary>Sets the frames per second.</summary>
        public void SetFps(string name, float fps)
        {
            if (!(fps > 0) || float.IsInfinity(fps)) throw new FlintAssetException("Frames per second must be positive.");
            Replace("Set frames per second", name, c => new EditedClip(c.Name, c.Loop, fps, c.Frames.ToArray()));
        }

        /// <summary>Puts a frame before position <paramref name="at"/>; the frame count appends it.</summary>
        public void InsertFrame(string name, int at, string sprite) => ReplaceFrames("Add frame", name, frames =>
        {
            Check(at, frames.Count + 1);
            frames.Insert(at, new EditedFrame(sprite ?? string.Empty, null));
        });

        /// <summary>Removes a frame; a clip keeps at least one.</summary>
        public void RemoveFrame(string name, int at) => ReplaceFrames("Remove frame", name, frames =>
        {
            Check(at, frames.Count);
            frames.RemoveAt(at);
        });

        /// <summary>Moves a frame to another position.</summary>
        public void MoveFrame(string name, int from, int to) => ReplaceFrames("Move frame", name, frames =>
        {
            Check(from, frames.Count);
            Check(to, frames.Count);
            var frame = frames[from];
            frames.RemoveAt(from);
            frames.Insert(to, frame);
        });

        /// <summary>Changes the sprite of a frame.</summary>
        public void SetSprite(string name, int at, string sprite) => ReplaceFrames("Set sprite", name, frames =>
        {
            Check(at, frames.Count);
            frames[at] = new EditedFrame(sprite ?? string.Empty, frames[at].Duration);
        });

        /// <summary>Gives a frame its own duration, or null to follow the clip.</summary>
        public void SetDuration(string name, int at, float? seconds) => ReplaceFrames("Set duration", name, frames =>
        {
            Check(at, frames.Count);
            if (seconds.HasValue && (!(seconds > 0) || float.IsInfinity(seconds.Value)))
                throw new FlintAssetException("A duration must be positive.");
            frames[at] = new EditedFrame(frames[at].Sprite, seconds);
        });

        /// <summary>
        /// Missing sprites, and clip names that another file also uses, which the game refuses to load together.
        /// </summary>
        public IReadOnlyList<string> Problems(Func<string, bool> spriteExists, IReadOnlyCollection<string> otherClips)
        {
            if (spriteExists == null) throw new ArgumentNullException(nameof(spriteExists));
            if (otherClips == null) throw new ArgumentNullException(nameof(otherClips));
            var problems = new List<string>();
            foreach (var clip in history.State)
            {
                foreach (var sprite in clip.Frames.Select(f => f.Sprite).Distinct())
                    if (!spriteExists(sprite)) problems.Add($"{clip.Name} uses the missing sprite '{sprite}'.");
                if (otherClips.Contains(clip.Name)) problems.Add($"{clip.Name} is also a clip of another file.");
            }

            return problems;
        }

        /// <summary>Groups the changes until disposal into one undo step.</summary>
        public IDisposable Gesture(string name) => history.Gesture(name);

        /// <inheritdoc />
        public void Undo() => history.Undo();

        /// <inheritdoc />
        public void Redo() => history.Redo();

        /// <inheritdoc />
        public string ToJson() => history.Text;

        /// <inheritdoc />
        public void Save(string path)
        {
            File.WriteAllText(path, ToJson());
            history.MarkSaved();
        }

        private EditedClip Require(string name) =>
            Find(name) ?? throw new FlintAssetException($"There is no clip '{name}'.");

        private static void Check(int index, int count)
        {
            if ((uint)index >= (uint)count) throw new FlintAssetException($"There is no frame {index}.");
        }

        private void Replace(string step, string name, Func<EditedClip, EditedClip> change)
        {
            var clip = Require(name);
            Apply(step, history.State.Select(c => c == clip ? change(c) : c).ToArray());
        }

        private void ReplaceFrames(string step, string name, Action<List<EditedFrame>> change) => Replace(step, name, clip =>
        {
            var frames = clip.Frames.ToList();
            change(frames);
            return new EditedClip(clip.Name, clip.Loop, clip.Fps, frames.ToArray());
        });

        private void Apply(string step, EditedClip[] clips)
        {
            var text = Write(clips);
            // The compiler is the judge of what a valid file is.
            AnimationJson.Compile(text);
            if (text != history.Text) history.Apply(step, clips, text);
        }

        private static EditedClip[] Read(string json)
        {
            AnimationJson.Compile(json);
            var root = JsonParser.Parse(json);
            return root.Member("clips").Items.Select(clip => new EditedClip(
                clip.Member("name").Text,
                clip.Member("loop")?.Boolean ?? false,
                clip.Member("fps") == null ? 0 : Number(clip.Member("fps")),
                clip.Member("frames").Items.Select(frame => frame.Kind == JsonKind.String
                    ? new EditedFrame(frame.Text, null)
                    : new EditedFrame(frame.Member("sprite").Text,
                        frame.Member("duration") == null ? (float?)null : Number(frame.Member("duration")))).ToArray())).ToArray();
        }

        private static float Number(JsonValue value) => float.Parse(value.Text, NumberStyles.Float, CultureInfo.InvariantCulture);

        // One clip per line, frames without their own duration as plain names.
        private static string Write(EditedClip[] clips)
        {
            var json = new StringBuilder("{\"format\": \"flint.animations\", \"version\": 1, \"clips\": [");
            for (var c = 0; c < clips.Length; c++)
            {
                var clip = clips[c];
                json.Append(c == 0 ? "\n  {\"name\": " : ",\n  {\"name\": ");
                SceneValue.Quote(json, clip.Name);
                if (clip.Loop) json.Append(", \"loop\": true");
                if (clip.Fps > 0) json.Append(", \"fps\": ").Append(SceneValue.Number(clip.Fps));
                json.Append(", \"frames\": [");
                for (var f = 0; f < clip.Frames.Count; f++)
                {
                    var frame = clip.Frames[f];
                    if (f > 0) json.Append(", ");
                    if (frame.Duration == null)
                    {
                        SceneValue.Quote(json, frame.Sprite);
                        continue;
                    }

                    json.Append("{\"sprite\": ");
                    SceneValue.Quote(json, frame.Sprite);
                    json.Append(", \"duration\": ").Append(SceneValue.Number(frame.Duration.Value)).Append('}');
                }

                json.Append("]}");
            }

            return json.Append(clips.Length == 0 ? "]}\n" : "\n]}\n").ToString();
        }
    }
}
