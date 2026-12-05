using System;
using System.Diagnostics;
using Flint.Core;
using Unity.Profiling;

namespace Flint.Host
{
    /// <summary>Engine-free frame logic: one input poll, fixed steps, one render call, then one draw.</summary>
    public sealed class HostLoop : IDisposable
    {
        private static readonly ProfilerMarker InputMarker = new ProfilerMarker("Flint.Host.Input");
        private static readonly ProfilerMarker StepMarker = new ProfilerMarker("Flint.Host.FixedStep");
        private static readonly ProfilerMarker RenderMarker = new ProfilerMarker("Flint.Host.Render");
        private static readonly ProfilerMarker AudioMarker = new ProfilerMarker("Flint.Host.Audio");
        private static readonly ProfilerMarker DrawMarker = new ProfilerMarker("Flint.Host.Draw");

        private readonly IFlintApp app;
        private readonly ISpriteDrawer drawer;
        private readonly IInputSource input;
        private readonly RenderFrame frame;
        private FixedTimestep time = new FixedTimestep(60);
        private InputLatch latch;
        private RawInput raw;
        private Camera2D camera;
        private readonly SoundCatalog sounds;
        private readonly IAudioOutput audioOutput;
        private readonly VoicePool voices;
        private readonly IMusicOutput musicOutput;
        private readonly IMixedAudioOutput mixedOutput;
        private readonly IMixerApp mixerApp;
        private MixerAsset mixing;
        // What each voice plays and how loud it was asked for, and the voices of this frame's requests.
        private readonly SoundId[] voiceSounds;
        private readonly float[] voiceVolumes;
        private readonly int[] requestVoices;
        private readonly IInputMapApp mapApp;
        private readonly IMappedInputSource mappedInput;
        private InputMap inputMap;
        // Real time, which keeps running while the simulation is paused.
        private double audioClock;
        private bool stepAsked;

        /// <summary>
        /// Creates the world and the sprite queue and initializes the app.
        /// <paramref name="drawer"/> may be null for headless runs, <paramref name="input"/> when there is no input and
        /// <paramref name="audio"/> when nothing should be heard; the loop owns none of them. An app that is an
        /// <see cref="IAudioApp"/> gets <see cref="Audio"/> and <paramref name="sounds"/>, which share
        /// <paramref name="voices"/> voices; an <see cref="IMusicApp"/> gets <see cref="Music"/>, heard when
        /// <paramref name="audio"/> is an <see cref="IMusicOutput"/> too. An <see cref="IMixerApp"/> gets
        /// <see cref="Mixer"/>, and the map of an <see cref="IInputMapApp"/> goes to an <see cref="IMappedInputSource"/>.
        /// </summary>
        public HostLoop(IFlintApp app, int entityCapacity, ISpriteDrawer drawer = null, int spriteCapacity = 1024,
            IInputSource input = null, SoundCatalog sounds = null, IAudioOutput audio = null, int voices = 16)
        {
            this.app = app ?? throw new ArgumentNullException(nameof(app));
            if (spriteCapacity < 0) throw new ArgumentOutOfRangeException(nameof(spriteCapacity));
            this.drawer = drawer;
            this.input = input;
            this.sounds = sounds ?? SoundCatalog.Empty;
            audioOutput = audio;
            this.voices = new VoicePool(voices);
            Audio = new AudioQueue(64);
            requestVoices = new int[64];
            voiceSounds = new SoundId[voices];
            voiceVolumes = new float[voices];
            Mixer = new AudioMixer();
            mixedOutput = audio as IMixedAudioOutput;
            mixerApp = app as IMixerApp;
            mapApp = app as IInputMapApp;
            mappedInput = input as IMappedInputSource;
            World = new World(entityCapacity);
            Sprites = new SpriteRenderQueue(spriteCapacity) { WantsInstances = drawer is SpriteInstanceRenderer };
            frame = new RenderFrame(Sprites) { Screen = ScreenInfo.FromPixels(1920, 1080) };
            camera = frame.Camera;
            musicOutput = audio as IMusicOutput;
            Music = new MusicPlayer();
            Haptics = new HapticQueue();
            try
            {
                (app as IHapticApp)?.BindHaptics(Haptics);
                (app as IAudioApp)?.BindAudio(Audio, this.sounds);
                (app as IMusicApp)?.BindMusic(Music, this.sounds);
                mixerApp?.BindMixer(Mixer);
                app.Initialize(World);
            }
            catch
            {
                Dispose();
                throw;
            }
        }

        /// <summary>The app that runs.</summary>
        public IFlintApp App => app;

        /// <summary>
        /// Stops the game from outside, for inspecting it: frames are still drawn, but no step runs and the app gets no
        /// input and no time. Unlike a <see cref="TimeScale"/> of 0 it is not something the game can undo.
        /// </summary>
        public bool Paused { get; set; }

        /// <summary>The largest <see cref="Speed"/>.</summary>
        public const float MaxSpeed = 16;

        private float speed = 1;

        /// <summary>
        /// A factor on how fast the game runs, set from outside for inspecting it; like <see cref="Paused"/> the game
        /// cannot undo it and does not see it. Held between 0 and <see cref="MaxSpeed"/>.
        /// </summary>
        public float Speed
        {
            get => speed;
            set
            {
                if (!float.IsNaN(value)) speed = Math.Max(0, Math.Min(value, MaxSpeed));
            }
        }

        /// <summary>Where every frame's timings go; null, the default, measures nothing.</summary>
        public FrameProfile Profile { get; set; }

        private static readonly float TicksToMilliseconds = 1000f / Stopwatch.Frequency;

        // 0 without a profile, so that nothing is read from the clock.
        private long Clock() => Profile == null ? 0 : Stopwatch.GetTimestamp();

        private float Since(long start) => start == 0 ? 0 : (Stopwatch.GetTimestamp() - start) * TicksToMilliseconds;

        /// <summary>Lets the next frame of a <see cref="Paused"/> loop simulate one step.</summary>
        public void StepOnce() => stepAsked = Paused;

        internal bool StepPending => stepAsked;

        // Nothing is drawn or heard, for playing recorded frames again.
        internal bool Muted { get; set; }

        /// <summary>The simulated world.</summary>
        public World World { get; }

        /// <summary>The queue handed to <see cref="IFlintApp.Render"/> and drawn afterwards.</summary>
        public SpriteRenderQueue Sprites { get; }

        /// <summary>Sounds waiting for the end of the current frame.</summary>
        public AudioQueue Audio { get; }

        /// <summary>The music asked for, faded in real time after every render.</summary>
        public MusicPlayer Music { get; }

        /// <summary>The buses sounds and music go through; configured from <see cref="IMixerApp.Mixing"/>.</summary>
        public AudioMixer Mixer { get; }

        /// <summary>Vibrations asked for during the current frame.</summary>
        public HapticQueue Haptics { get; }

        /// <summary>Shakes the device after a frame that asked for it; null, the default, means nothing shakes.</summary>
        public IHapticOutput HapticOutput { get; set; }

        /// <summary>Output surface; set it before <see cref="Frame"/> whenever it may have changed.</summary>
        public ScreenInfo Screen
        {
            get => frame.Screen;
            set => frame.Screen = value;
        }

        /// <summary>The camera of the last rendered frame, after pixel-perfect snapping.</summary>
        public Camera2D Camera => camera;

        /// <summary>Same value as <see cref="RenderFrame.TimeScale"/>.</summary>
        public float TimeScale
        {
            get => frame.TimeScale;
            set => frame.TimeScale = value;
        }

        /// <summary>Number of fixed steps simulated so far.</summary>
        public long Tick => time.Tick;

        /// <summary>
        /// Runs one frame: polls input once, simulates the due fixed steps, renders, plays the queued sounds and draws.
        /// Returns the number of steps. Negative, NaN and infinite durations count as zero.
        /// </summary>
        public int Frame(double deltaTime)
        {
            if (!(deltaTime > 0) || double.IsPositiveInfinity(deltaTime)) deltaTime = 0;

            var sample = default(FrameSample);
            var frameStart = Clock();

            var frameInput = default(InputState);
            if (input != null)
            {
                if (input is ITextInputSource typing) typing.Edit(Paused ? null : (app as ITextApp)?.EditedText);
                if (mappedInput != null && mapApp != null && !ReferenceEquals(mapApp.InputMap, inputMap))
                {
                    inputMap = mapApp.InputMap;
                    mappedInput.Use(inputMap);
                }

                var inputStart = Clock();
                using (InputMarker.Auto())
                {
                    input.Poll(ref raw);
                    frameInput = latch.Sample(raw);
                }

                sample.Input = Since(inputStart);
            }

            // The pointer is mapped through what the player saw, the camera of the last render.
            var pointer = camera.ScreenToWorld(frameInput.Pointer, frame.Screen.Aspect);
            frameInput.PointerWorld = pointer;

            int steps;
            if (Paused)
            {
                latch.DiscardEdges();
                steps = stepAsked ? time.Force() : 0;
                stepAsked = false;
                frameInput = default;
                deltaTime = steps * time.Step;
            }
            else
            {
                steps = time.Advance(deltaTime * frame.TimeScale * speed);
                // A press made while paused belongs to the menu, not to the first step after resuming.
                if (frame.TimeScale == 0) latch.DiscardEdges();
            }

            var loading = app as ILoadingApp;
            var wasLoading = loading != null && !loading.IsLoaded;
            var step = (float)time.Step;
            var stepStart = Clock();
            for (var i = 0; i < steps; i++)
            {
                var stepInput = latch.Consume();
                stepInput.PointerWorld = pointer;
                using (StepMarker.Auto()) app.FixedStep(World, stepInput, step);
                if (!wasLoading || !loading.IsLoaded) continue;
                time.Drop(steps - i - 1);
                steps = i + 1;
            }

            sample.Step = Since(stepStart);
            if (wasLoading && loading.IsLoaded)
            {
                latch.DiscardEdges();
                frameInput = default;
                deltaTime = 0;
            }

            frame.Input = frameInput;
            frame.DeltaTime = (float)deltaTime;
            // A stopped game shows where it is, not a moment between two steps.
            frame.Alpha = Paused ? 0.999999f : time.Alpha;
            // Apps register their stores when they like, so the tilts are looked up every frame.
            Sprites.Tilts = World.TryStore<Tilt2D>(out var tilts) ? tilts : null;
            Sprites.Backs = World.TryStore<Back2D>(out var backs) ? backs : null;
            Sprites.Slices = World.TryStore<Sliced2D>(out var slices) ? slices : null;
            Sprites.Masks = World.TryStore<Mask2D>(out var masks) ? masks : null;
            Sprites.Masked = World.TryStore<Masked2D>(out var masked) ? masked : null;
            var renderStart = Clock();
            using (RenderMarker.Auto()) app.Render(World, frame);
            sample.Render = Since(renderStart);
            camera = frame.ResolvedCamera;
            var audioStart = Clock();
            using (AudioMarker.Auto()) PlaySounds(deltaTime);
            sample.Audio = Since(audioStart);
            if (drawer != null && !Muted)
            {
                var drawStart = Clock();
                using (DrawMarker.Auto()) drawer.Draw(Sprites);
                sample.Draw = Since(drawStart);
            }

            // A profile attached while the frame ran has no beginning to measure from.
            if (Profile != null && frameStart != 0)
            {
                sample.Total = Since(frameStart);
                sample.Steps = steps;
                sample.Entities = World.EntityCount;
                sample.Quads = Sprites.QuadCount;
                sample.Batches = Sprites.BatchCount;
                Profile.Add(sample);
            }

            return steps;
        }

        private void PlaySounds(double deltaTime)
        {
            if (mixerApp != null && !ReferenceEquals(mixerApp.Mixing, mixing))
            {
                mixing = mixerApp.Mixing;
                Mixer.Configure(mixing, sounds);
            }

            audioClock += deltaTime;
            // Voices are given out first, so that this frame's sounds already duck what they should.
            for (var i = 0; i < Audio.Count; i++)
            {
                var request = Audio[i];
                var voice = requestVoices[i] = voices.Acquire(request, audioClock, sounds.Length(request.Sound));
                if (voice < 0) continue;
                voiceSounds[voice] = request.Sound;
                voiceVolumes[voice] = request.Volume;
            }

            Music.Update((float)deltaTime);
            var playing = 0u;
            for (var voice = 0; voice < voices.Count; voice++)
                if (voices.IsBusy(voice, audioClock)) playing |= 1u << Mixer.BusOf(voiceSounds[voice]).Index;
            for (var deck = 0; deck < MusicPlayer.Decks; deck++)
                if (Music.Deck(deck).Volume > 0) playing |= 1u << Mixer.MusicBus.Index;
            Mixer.Update((float)deltaTime, playing);

            for (var i = 0; i < Audio.Count; i++)
            {
                var request = Audio[i];
                var voice = requestVoices[i];
                if (voice < 0 || Muted) continue;
                var bus = Mixer.BusOf(request.Sound);
                var volume = request.Volume * Mixer.Gain(bus);
                mixedOutput?.Mix(voice, volume, Mixer.LowPass(bus));
                audioOutput?.Play(voice, request.Sound, volume, request.Pitch);
            }

            Audio.Clear();
            var shake = Haptics.Take(audioClock);
            if (shake != Haptic.None && !Muted) HapticOutput?.Play(shake);
            if (Muted) return;
            if (mixedOutput != null)
            {
                for (var voice = 0; voice < voices.Count; voice++)
                {
                    if (!voices.IsBusy(voice, audioClock)) continue;
                    var bus = Mixer.BusOf(voiceSounds[voice]);
                    mixedOutput.Mix(voice, voiceVolumes[voice] * Mixer.Gain(bus), Mixer.LowPass(bus));
                }
            }

            if (musicOutput == null) return;
            var gain = Mixer.Gain(Mixer.MusicBus);
            for (var deck = 0; deck < MusicPlayer.Decks; deck++)
            {
                musicOutput.Music(deck, Music.Deck(deck).Scaled(gain));
                mixedOutput?.MixMusic(deck, Mixer.LowPass(Mixer.MusicBus));
            }
        }

        // What the loop itself remembers between frames.
        internal LoopState Capture() => new LoopState
        {
            Time = time, Latch = latch, Raw = raw, Camera = camera, TimeScale = frame.TimeScale, Screen = frame.Screen,
        };

        internal void Restore(in LoopState state)
        {
            time = state.Time;
            latch = state.Latch;
            raw = state.Raw;
            camera = state.Camera;
            frame.TimeScale = state.TimeScale;
            frame.Screen = state.Screen;
        }

        internal struct LoopState
        {
            public FixedTimestep Time;
            public InputLatch Latch;
            public RawInput Raw;
            public Camera2D Camera;
            public float TimeScale;
            public ScreenInfo Screen;
        }

        /// <inheritdoc />
        public void Dispose()
        {
            Sprites.Dispose();
            World.Dispose();
        }
    }
}
