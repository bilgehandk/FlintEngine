using System;
using System.Collections.Generic;
using Flint.Core;
using Unity.Mathematics;

namespace Flint.Host
{
    /// <summary>What a <see cref="FlintRewind"/> gives its loops, and how much it remembers.</summary>
    public sealed class RewindSettings
    {
        /// <summary>Most frames remembered; ten minutes at 60 frames a second unless told otherwise.</summary>
        public int Capacity = 36000;
        /// <summary>Entity capacity of the world.</summary>
        public int EntityCapacity = 1024;
        /// <summary>Sprite capacity of the render queue.</summary>
        public int SpriteCapacity = 1024;
        /// <summary>Draws the frames; may be null.</summary>
        public ISpriteDrawer Drawer;
        /// <summary>Where live input comes from; may be null.</summary>
        public IInputSource Input;
        /// <summary>The sounds of the app; may be null.</summary>
        public SoundCatalog Sounds;
        /// <summary>Plays the sounds; may be null.</summary>
        public IAudioOutput Audio;
        /// <summary>Most sounds at once.</summary>
        public int Voices = 16;
        /// <summary>Shakes the device; may be null.</summary>
        public IHapticOutput Haptics;
    }

    /// <summary>
    /// Runs an app while remembering the input, duration and screen of every frame, and goes back to any of them by
    /// making the app again and playing the frames up to it: a Flint game depends on nothing else, so it arrives at the
    /// same state. Recording starts when the app has loaded and stops when it is full; a recorded frame allocates nothing.
    /// </summary>
    public sealed class FlintRewind : IDisposable
    {
        // Frames a new app may take to load before something is taken to be wrong.
        private const int LoadingLimit = 600;

        private readonly Func<ISaveStore, IFlintApp> create;
        private readonly RewindSaveStore save;
        private readonly RewindSettings settings;
        private readonly Moment[] moments;
        private readonly Source source;
        private HostLoop.LoopState start;
        private bool started;

        /// <summary>
        /// Starts an app made by <paramref name="create"/>, which is called again for every <see cref="Seek"/> and must
        /// hand the app the store it is given. Its content has to be there without waiting for the next frame of the
        /// engine, as with a <see cref="MemoryAssetProvider"/>.
        /// </summary>
        public FlintRewind(Func<ISaveStore, IFlintApp> create, ISaveStore save, RewindSettings settings)
        {
            this.create = create ?? throw new ArgumentNullException(nameof(create));
            this.settings = settings ?? throw new ArgumentNullException(nameof(settings));
            if (settings.Capacity < 1) throw new ArgumentOutOfRangeException(nameof(settings), "A history needs room.");
            this.save = new RewindSaveStore(save ?? throw new ArgumentNullException(nameof(save)));
            moments = new Moment[settings.Capacity];
            source = new Source(settings.Input);
            Open();
        }

        /// <summary>The loop of the running app. <see cref="Seek"/> replaces it.</summary>
        public HostLoop Loop { get; private set; }

        /// <summary>The running app. <see cref="Seek"/> replaces it.</summary>
        public IFlintApp App => Loop?.App;

        /// <summary>Frames remembered since the app loaded.</summary>
        public int Count { get; private set; }

        /// <summary>Whether there is no room for more; the game goes on, unrecorded.</summary>
        public bool Full => Count == moments.Length;

        /// <summary>Runs one frame of <paramref name="deltaTime"/> seconds, and remembers it.</summary>
        public int Frame(double deltaTime)
        {
            ThrowIfDisposed();
            var loading = App as ILoadingApp;
            if (!started && (loading == null || loading.IsLoaded))
            {
                start = Loop.Capture();
                started = true;
            }

            var record = started && !Full;
            var paused = Loop.Paused;
            var step = Loop.StepPending;
            var screen = Loop.Screen;
            var steps = Loop.Frame(deltaTime);
            if (record)
            {
                var moment = new Moment { Raw = source.Last, Delta = deltaTime, Screen = screen, Paused = paused, Step = step };
                // Standing still changes nothing but what was held last, so a long look takes one frame of room.
                if (moment.Idle && Count > 0 && moments[Count - 1].Idle && Same(moments[Count - 1].Screen, screen))
                    moments[Count - 1] = moment;
                else moments[Count++] = moment;
            }

            return steps;
        }

        /// <summary>
        /// Goes back to how the game was after <paramref name="frame"/> recorded frames and forgets what came later. It
        /// takes as long as simulating those frames. The saved values are put back too.
        /// </summary>
        public void Seek(int frame)
        {
            ThrowIfDisposed();
            if (frame < 0 || frame > Count) throw new ArgumentOutOfRangeException(nameof(frame));
            if (!started) return;
            var paused = Loop.Paused;
            Close();
            save.BeginReplay();
            Open();
            Loop.Muted = true;
            source.Replaying = true;
            try
            {
                Loop.Screen = start.Screen;
                for (var i = 0; App is ILoadingApp loading && !loading.IsLoaded; i++)
                {
                    if (i == LoadingLimit) throw new InvalidOperationException("The app did not load again.");
                    source.Last = default;
                    Loop.Frame(1.0 / 60);
                }

                Loop.Restore(start);
                for (var i = 0; i < frame; i++)
                {
                    ref readonly var moment = ref moments[i];
                    source.Last = moment.Raw;
                    Loop.Screen = moment.Screen;
                    Loop.Paused = moment.Paused;
                    if (moment.Step) Loop.StepOnce();
                    Loop.Frame(moment.Delta);
                }
            }
            finally
            {
                source.Replaying = false;
                Loop.Muted = false;
                Loop.Paused = paused;
                save.EndReplay();
                Count = frame;
            }
        }

        /// <summary>Disposes the loop and then the app.</summary>
        public void Dispose()
        {
            if (Loop != null) Close();
        }

        // Compared by hand: the default equality of a struct boxes it.
        private static bool Same(in ScreenInfo a, in ScreenInfo b) =>
            math.all(a.Size == b.Size) && math.all(a.SafeArea.Min == b.SafeArea.Min) && math.all(a.SafeArea.Max == b.SafeArea.Max);

        private void Open()
        {
            var app = create(save);
            try
            {
                Loop = new HostLoop(app, settings.EntityCapacity, settings.Drawer, settings.SpriteCapacity, source,
                    settings.Sounds, settings.Audio, settings.Voices) { HapticOutput = settings.Haptics };
            }
            catch
            {
                (app as IDisposable)?.Dispose();
                throw;
            }
        }

        private void Close()
        {
            var app = Loop.App;
            Loop.Dispose();
            Loop = null;
            (app as IDisposable)?.Dispose();
        }

        private void ThrowIfDisposed()
        {
            if (Loop == null) throw new ObjectDisposedException(nameof(FlintRewind));
        }

        private struct Moment
        {
            public RawInput Raw;
            public double Delta;
            public ScreenInfo Screen;
            public bool Paused;
            public bool Step;
            public bool Idle => Paused && !Step;
        }

        // Live input, remembered as it passes; or a remembered one handed out again.
        private sealed class Source : ITextInputSource
        {
            private readonly IInputSource live;
            public RawInput Last;
            public bool Replaying;

            public Source(IInputSource live) => this.live = live;

            public void Edit(TextBuffer text)
            {
                if (!Replaying) (live as ITextInputSource)?.Edit(text);
            }

            public void Poll(ref RawInput input)
            {
                if (!Replaying)
                {
                    live?.Poll(ref input);
                    Last = input;
                }
                else input = Last;
            }
        }

        // Remembers what every value was before the run touched it, so that playing the run again reads the same, and
        // writes nothing outside while doing so.
        private sealed class RewindSaveStore : ISaveStore, ISaveFiles
        {
            private readonly ISaveStore live;
            private readonly Memory<int> numbers;
            private readonly Memory<byte[]> files;
            private bool replaying;

            public RewindSaveStore(ISaveStore live)
            {
                this.live = live;
                numbers = new Memory<int>(key =>
                {
                    // A store cannot be asked whether it has a key; two different fallbacks tell.
                    var first = live.Read(key, int.MinValue);
                    return (first != int.MinValue || live.Read(key, int.MaxValue) != int.MaxValue, first);
                });
                files = new Memory<byte[]>(name =>
                {
                    var bytes = Files.ReadFile(name);
                    return (bytes != null, bytes);
                });
            }

            private ISaveFiles Files => live as ISaveFiles ?? throw new InvalidOperationException(SaveFiles.NoFiles);

            public int Read(string key, int fallback = 0)
            {
                var value = numbers.Look(key);
                return value.Exists ? value.Value : fallback;
            }

            public void Write(string key, int value)
            {
                numbers.Set(key, value);
                if (!replaying) live.Write(key, value);
            }

            public byte[] ReadFile(string name)
            {
                var value = files.Look(name);
                return value.Exists ? (byte[])value.Value.Clone() : null;
            }

            public void WriteFile(string name, byte[] bytes)
            {
                if (bytes == null) throw new ArgumentNullException(nameof(bytes));
                var before = files.Look(name);
                files.Look(name + SaveFiles.Backup);
                if (before.Exists) files.Set(name + SaveFiles.Backup, before.Value);
                files.Set(name, (byte[])bytes.Clone());
                if (!replaying) Files.WriteFile(name, bytes);
            }

            public void BeginReplay()
            {
                replaying = true;
                numbers.Rewind();
                files.Rewind();
            }

            public void EndReplay()
            {
                replaying = false;
                foreach (var pair in numbers.Now)
                    if (pair.Value.Exists)
                        live.Write(pair.Key, pair.Value.Value);
                foreach (var pair in files.Now)
                    // Backups follow from writing the files themselves.
                    if (pair.Value.Exists && !pair.Key.EndsWith(SaveFiles.Backup, StringComparison.Ordinal))
                        Files.WriteFile(pair.Key, pair.Value.Value);
            }
        }

        // Values by key as the run sees them, and as they were before it.
        private sealed class Memory<T>
        {
            private readonly Func<string, (bool Exists, T Value)> read;
            private readonly Dictionary<string, (bool Exists, T Value)> before =
                new Dictionary<string, (bool, T)>(StringComparer.Ordinal);
            public readonly Dictionary<string, (bool Exists, T Value)> Now =
                new Dictionary<string, (bool, T)>(StringComparer.Ordinal);

            public Memory(Func<string, (bool, T)> read) => this.read = read;

            public (bool Exists, T Value) Look(string key)
            {
                if (Now.TryGetValue(key, out var value)) return value;
                value = read(key);
                Now.Add(key, value);
                before[key] = value;
                return value;
            }

            public void Set(string key, T value)
            {
                Look(key);
                Now[key] = (true, value);
            }

            public void Rewind()
            {
                Now.Clear();
                foreach (var pair in before) Now.Add(pair.Key, pair.Value);
            }
        }
    }
}
