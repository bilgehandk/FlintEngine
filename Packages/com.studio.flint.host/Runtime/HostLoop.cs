using System;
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
        // Real time, which keeps running while the simulation is paused.
        private double audioClock;

        /// <summary>
        /// Creates the world and the sprite queue and initializes the app.
        /// <paramref name="drawer"/> may be null for headless runs, <paramref name="input"/> when there is no input and
        /// <paramref name="audio"/> when nothing should be heard; the loop owns none of them. An app that is an
        /// <see cref="IAudioApp"/> gets <see cref="Audio"/> and <paramref name="sounds"/>, which share
        /// <paramref name="voices"/> voices; an <see cref="IMusicApp"/> gets <see cref="Music"/>, heard when
        /// <paramref name="audio"/> is an <see cref="IMusicOutput"/> too.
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
            World = new World(entityCapacity);
            Sprites = new SpriteRenderQueue(spriteCapacity);
            frame = new RenderFrame(Sprites) { Screen = ScreenInfo.FromPixels(1920, 1080) };
            camera = frame.Camera;
            musicOutput = audio as IMusicOutput;
            Music = new MusicPlayer();
            try
            {
                (app as IAudioApp)?.BindAudio(Audio, this.sounds);
                (app as IMusicApp)?.BindMusic(Music, this.sounds);
                app.Initialize(World);
            }
            catch
            {
                Dispose();
                throw;
            }
        }

        /// <summary>The simulated world.</summary>
        public World World { get; }

        /// <summary>The queue handed to <see cref="IFlintApp.Render"/> and drawn afterwards.</summary>
        public SpriteRenderQueue Sprites { get; }

        /// <summary>Sounds waiting for the end of the current frame.</summary>
        public AudioQueue Audio { get; }

        /// <summary>The music asked for, faded in real time after every render.</summary>
        public MusicPlayer Music { get; }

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

            var frameInput = default(InputState);
            if (input != null)
            {
                using (InputMarker.Auto())
                {
                    input.Poll(ref raw);
                    frameInput = latch.Sample(raw);
                }
            }

            // The pointer is mapped through what the player saw, the camera of the last render.
            var pointer = camera.ScreenToWorld(frameInput.Pointer, frame.Screen.Aspect);
            frameInput.PointerWorld = pointer;

            var steps = time.Advance(deltaTime * frame.TimeScale);
            // A press made while paused belongs to the menu, not to the first step after resuming.
            if (frame.TimeScale == 0) latch.DiscardEdges();

            var step = (float)time.Step;
            for (var i = 0; i < steps; i++)
            {
                var stepInput = latch.Consume();
                stepInput.PointerWorld = pointer;
                using (StepMarker.Auto()) app.FixedStep(World, stepInput, step);
            }

            frame.Input = frameInput;
            frame.DeltaTime = (float)deltaTime;
            frame.Alpha = time.Alpha;
            using (RenderMarker.Auto()) app.Render(World, frame);
            camera = frame.ResolvedCamera;
            using (AudioMarker.Auto()) PlaySounds(deltaTime);
            if (drawer != null)
            {
                using (DrawMarker.Auto()) drawer.Draw(Sprites);
            }

            return steps;
        }

        private void PlaySounds(double deltaTime)
        {
            audioClock += deltaTime;
            for (var i = 0; i < Audio.Count; i++)
            {
                var request = Audio[i];
                var voice = voices.Acquire(request, audioClock, sounds.Length(request.Sound));
                if (voice >= 0) audioOutput?.Play(voice, request.Sound, request.Volume, request.Pitch);
            }

            Audio.Clear();
            Music.Update((float)deltaTime);
            if (musicOutput == null) return;
            for (var deck = 0; deck < MusicPlayer.Decks; deck++) musicOutput.Music(deck, Music.Deck(deck));
        }

        /// <inheritdoc />
        public void Dispose()
        {
            Sprites.Dispose();
            World.Dispose();
        }
    }
}
