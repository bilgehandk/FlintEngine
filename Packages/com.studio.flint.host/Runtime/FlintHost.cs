using System;
using System.IO;
using Flint.Core;
using Unity.Mathematics;
using UnityEngine;

namespace Flint.Host
{
    /// <summary>How a <see cref="FlintHost"/> hands its sprites to the GPU. Both give the same picture.</summary>
    public enum SpriteDrawing
    {
        /// <summary>
        /// Records of 24 bytes a sprite (<see cref="SpriteInstanceRenderer"/>) where the device can do it and every page
        /// uses <see cref="SpriteMeshRenderer.ShaderName"/>; meshes otherwise, so on the Web and with a shader of a game's own.
        /// </summary>
        Automatic = 0,

        /// <summary>Always four vertices a sprite (<see cref="SpriteMeshRenderer"/>).</summary>
        Mesh = 1,

        /// <summary>
        /// Records through textures (32 bytes a sprite) where vertex shaders read no buffers, which is WebGL 2. On the
        /// Web it measured 21% shorter than meshes at 100,000 sprites (below the 30% that makes a default), and the
        /// same on every other device that reads buffers anyway; meshes where textures cannot do it either.
        /// </summary>
        Textures = 2,
    }

    /// <summary>The single MonoBehaviour that drives a Flint application.</summary>
    [DisallowMultipleComponent]
    public sealed class FlintHost : MonoBehaviour
    {
        [SerializeField, Min(1)] private int targetFrameRate = 60;
        [SerializeField, Min(1)] private int entityCapacity = 1024;
        [SerializeField, Min(1)] private int spriteCapacity = 1024;
        [SerializeField, Tooltip("Material with the Flint/Sprite shader. Without it nothing is drawn.")]
        private Material spriteMaterial;
        [SerializeField, Tooltip("Materials of atlas pages 1 and up.")]
        private Material[] additionalPageMaterials;
        [SerializeField, Tooltip("Automatic sends 24 bytes a sprite to the GPU where it can. Mesh always sends vertices.")]
        private SpriteDrawing spriteDrawing;

        [SerializeField, Min(1), Tooltip("While an app that implements IRestingApp rests, a picture is drawn every this many frames. 1 draws every frame. 4 at 60 Hz draws 15 pictures a second, which keeps a phone cooler and spares its battery; input still runs every frame.")]
        private int restingFrameInterval = 1;
        [SerializeField, Tooltip("Sounds the app can play, found by clip name.")]
        private AudioClip[] sounds;
        [SerializeField, Min(1), Tooltip("Most sounds playing at the same time.")]
        private int voices = 16;
        [SerializeField, Tooltip("Camera that follows the app's Camera2D.")]
        private Camera viewCamera;
        [SerializeField, Tooltip("Application started automatically in Start. Leave empty to call Run from code.")]
        private FlintAppAsset appAsset;
        [SerializeField, Tooltip("A scene authored in the editor. Used when no app asset is set.")]
        private FlintSceneRoot sceneRoot;
        [SerializeField, Tooltip("Remember the frames while playing in the editor, so that the Play Inspector can go back.")]
        private bool keepHistory = true;

        private ISpriteDrawer spriteRenderer;
        private IDisposable ownedApp;
        private UnityAudioOutput audioOutput;
        private bool startupLogged;
        private int? previousVSync;
        private int previousFrameRate;
        // The view camera's own way of clearing, while a layer lies under it.
        private CameraClearFlags? previousClear;

        private HostLoop plainLoop;

        /// <summary>
        /// The running loop, or null before <see cref="Run"/> and after destruction. With a <see cref="History"/>, going
        /// back replaces it.
        /// </summary>
        public HostLoop Loop => History != null ? History.Loop : plainLoop;

        /// <summary>The remembered frames, or null when the host runs without remembering.</summary>
        public FlintRewind History { get; private set; }

        /// <summary>
        /// Whether a scene or asset started by the host remembers its frames in the editor. Players never do. Set it
        /// before <c>Start</c>.
        /// </summary>
        public bool KeepHistory
        {
            get => keepHistory;
            set => keepHistory = value;
        }

        /// <summary>Material used for sprites. Changing it only takes effect before <see cref="Run"/>.</summary>
        public Material SpriteMaterial
        {
            get => spriteMaterial;
            set => spriteMaterial = value;
        }

        /// <summary>
        /// Materials of atlas pages 1 and up; page 0 uses <see cref="SpriteMaterial"/>.
        /// Changing them only takes effect before <see cref="Run"/>.
        /// </summary>
        public Material[] AdditionalPageMaterials
        {
            get => additionalPageMaterials;
            set => additionalPageMaterials = value;
        }

        /// <summary>How sprites reach the GPU. Changing it only takes effect before <see cref="Run"/>.</summary>
        public SpriteDrawing SpriteDrawing
        {
            get => spriteDrawing;
            set => spriteDrawing = value;
        }

        /// <summary>
        /// Sounds the app can play; each clip needs its own name. Changing them only takes effect before <see cref="Run"/>.
        /// </summary>
        public AudioClip[] Sounds
        {
            get => sounds;
            set => sounds = value;
        }

        /// <summary>Camera that shows the app's <see cref="Camera2D"/>; may be null.</summary>
        public Camera ViewCamera
        {
            get => viewCamera;
            set => viewCamera = value;
        }

        /// <summary>Application started in <c>Start</c> unless <see cref="Run"/> was called before.</summary>
        public FlintAppAsset AppAsset
        {
            get => appAsset;
            set => appAsset = value;
        }

        /// <summary>The authored scene to play when there is no <see cref="AppAsset"/>.</summary>
        public FlintSceneRoot SceneRoot
        {
            get => sceneRoot;
            set => sceneRoot = value;
        }

        /// <summary>Input for the app. Set it before <see cref="Run"/>; null means the platform's input.</summary>
        public IInputSource InputSource { get; set; }

        /// <summary>Starts driving <paramref name="app"/>. May be called once. The caller keeps ownership of the app.</summary>
        public void Run(IFlintApp app)
        {
            if (app == null) throw new ArgumentNullException(nameof(app));
            Begin(source => plainLoop = new HostLoop(app, entityCapacity, spriteRenderer, spriteCapacity, source,
                audioOutput?.Catalog, audioOutput, voices));
        }

        /// <summary>
        /// Starts driving the app that <paramref name="create"/> makes and remembers its frames in <see cref="History"/>.
        /// May be called once, instead of <see cref="Run"/>. The history owns and disposes the apps; see
        /// <see cref="FlintRewind"/> for what <paramref name="create"/> has to do.
        /// </summary>
        public void RunWithHistory(Func<ISaveStore, IFlintApp> create, ISaveStore save)
        {
            if (create == null) throw new ArgumentNullException(nameof(create));
            if (save == null) throw new ArgumentNullException(nameof(save));
            Begin(source => History = new FlintRewind(create, save, new RewindSettings
            {
                EntityCapacity = entityCapacity, SpriteCapacity = spriteCapacity, Drawer = spriteRenderer, Input = source,
                Sounds = audioOutput?.Catalog, Audio = audioOutput, Voices = voices, Haptics = new UnityHapticOutput(),
            }));
        }

        private void Begin(Action<IInputSource> open)
        {
            if (Loop != null) throw new InvalidOperationException("The host is already running.");
            // vSync overrides targetFrameRate on desktop, so it is switched off deliberately.
            previousVSync = QualitySettings.vSyncCount;
            previousFrameRate = Application.targetFrameRate;
            QualitySettings.vSyncCount = 0;
            Application.targetFrameRate = targetFrameRate;
            spriteRenderer = spriteMaterial != null ? CreateDrawer() : null;
            try
            {
#if !ENABLE_LEGACY_INPUT_MANAGER
                if (InputSource == null) throw new InvalidOperationException(UnityInputBackend.Switched);
#endif
                var source = InputSource ?? new UnityInputSource(new UnityInputBackend());
                if (sounds != null && sounds.Length > 0) audioOutput = new UnityAudioOutput(gameObject, sounds, voices);
                open(source);
                if (History == null) Loop.HapticOutput = new UnityHapticOutput();
                Loop.Screen = ReadScreen();
            }
            catch
            {
                (spriteRenderer as IDisposable)?.Dispose();
                spriteRenderer = null;
                audioOutput?.Dispose();
                audioOutput = null;
                throw;
            }
        }

        private void Start()
        {
            if (Loop != null || appAsset == null && sceneRoot == null) return;
            if (keepHistory && Application.isEditor && StartRemembering()) return;
            var app = appAsset != null ? appAsset.CreateApp() : sceneRoot.CreateApp();
            // Remembered before Run so that a failing start does not leak it.
            ownedApp = app as IDisposable;
            Run(app);
        }

        // False when the asset cannot make an app from given content and saves.
        private bool StartRemembering()
        {
            // Read at once: going back in time cannot wait for the frames of the engine.
            var files = new FileAssetProvider(Path.Combine(Application.streamingAssetsPath, "Flint"));
            var store = new PlayerPrefsSaveStore();
            Func<ISaveStore, IFlintApp> create;
            if (appAsset == null) create = save => sceneRoot.CreateApp(files, save);
            else create = save => appAsset.CreateApp(files, save);
            var first = create(new MemorySaveStore());
            if (first == null) return false;
            (first as IDisposable)?.Dispose();
            RunWithHistory(create, store);
            return true;
        }

        private void Update()
        {
            if (Loop == null) return;
            Loop.Screen = ReadScreen();
            if (History != null) History.Frame(Time.unscaledDeltaTime);
            else plainLoop.Frame(Time.unscaledDeltaTime);
            ApplyRestingInterval();
            LogStats();
            if (!startupLogged && Loop.Sprites.QuadCount > 0) LogStartup();
            if (viewCamera == null) return;
            CameraDriver.Apply(viewCamera, Loop.Camera);
            PresentUnderlay((Loop.App as IUnderlayApp)?.Underlay);
        }

        private void PresentUnderlay(IUnderlay underlay)
        {
            if (underlay == null)
            {
                RestoreClearing();
                return;
            }

            if (previousClear == null) previousClear = viewCamera.clearFlags;
            viewCamera.clearFlags = CameraClearFlags.Depth;
            underlay.Present(viewCamera);
        }

        private void RestoreClearing()
        {
            if (previousClear == null) return;
            if (viewCamera != null) viewCamera.clearFlags = previousClear.Value;
            previousClear = null;
        }

        /// <summary>The interval between drawn frames while the app rests; 1 means every frame.</summary>
        public int RestingFrameInterval
        {
            get => restingFrameInterval;
            set => restingFrameInterval = Mathf.Max(1, value);
        }

        private bool restingApplied;
        private float statsStart = -1, statsEvery;
        private int statsUpdated, statsDrawn;

        // FLINT_STATS=<seconds> in the environment of a player prints how many frames ran and how many were drawn, for
        // checking on a phone that a resting game draws less (tools read the lines FLINT_STATS).
        private void LogStats()
        {
            if (statsStart < 0)
            {
                float.TryParse(Environment.GetEnvironmentVariable("FLINT_STATS"), System.Globalization.NumberStyles.Float,
                    System.Globalization.CultureInfo.InvariantCulture, out statsEvery);
                statsStart = Time.realtimeSinceStartup;
            }

            if (statsEvery <= 0) return;
            statsUpdated++;
            if (UnityEngine.Rendering.OnDemandRendering.willCurrentFrameRender) statsDrawn++;
            var now = Time.realtimeSinceStartup;
            if (now - statsStart < statsEvery) return;
            var seconds = now - statsStart;
            Debug.Log(string.Format(System.Globalization.CultureInfo.InvariantCulture,
                "FLINT_STATS frames={0:F1}/s drawn={1:F1}/s resting={2}", statsUpdated / seconds, statsDrawn / seconds, restingApplied));
            statsStart = now;
            statsUpdated = statsDrawn = 0;
        }

        private void ApplyRestingInterval()
        {
            var resting = restingFrameInterval > 1 && Loop.App is IRestingApp app && app.Resting;
            if (resting == restingApplied) return;
            restingApplied = resting;
            UnityEngine.Rendering.OnDemandRendering.renderFrameInterval = resting ? restingFrameInterval : 1;
        }

        private void OnDestroy()
        {
            if (restingApplied) UnityEngine.Rendering.OnDemandRendering.renderFrameInterval = 1;
            restingApplied = false;
            RestoreClearing();
            History?.Dispose();
            History = null;
            plainLoop?.Dispose();
            plainLoop = null;
            (spriteRenderer as IDisposable)?.Dispose();
            spriteRenderer = null;
            audioOutput?.Dispose();
            audioOutput = null;
            // After the loop: the app's resources outlive the world that refers to them.
            ownedApp?.Dispose();
            ownedApp = null;
            if (previousVSync == null) return;
            // In the editor a changed quality setting would stay in the project.
            QualitySettings.vSyncCount = previousVSync.Value;
            Application.targetFrameRate = previousFrameRate;
            previousVSync = null;
        }

        // Once per run: the moment the player has something to see. tools/measure.py waits for this line.
        private void LogStartup()
        {
            startupLogged = true;
            var seconds = Time.realtimeSinceStartupAsDouble.ToString("F3", System.Globalization.CultureInfo.InvariantCulture);
            Debug.Log($"FLINT_FIRST_SPRITES t={seconds} frame={Time.frameCount}");
        }

        private ISpriteDrawer CreateDrawer()
        {
            var pages = PageMaterials();
            var records = spriteDrawing == SpriteDrawing.Automatic ? SpriteInstanceRenderer.BuffersSupported
                : spriteDrawing == SpriteDrawing.Textures && SpriteInstanceRenderer.IsSupported;
            // Only Flint's own shader has a twin that reads records; anything else must keep getting vertices.
            foreach (var page in pages) records &= page != null && page.shader.name == SpriteMeshRenderer.ShaderName;
            return records ? new SpriteInstanceRenderer(pages, gameObject.layer) : (ISpriteDrawer)new SpriteMeshRenderer(pages, gameObject.layer);
        }

        private Material[] PageMaterials()
        {
            var extra = additionalPageMaterials?.Length ?? 0;
            var pages = new Material[extra + 1];
            pages[0] = spriteMaterial;
            for (var i = 0; i < extra; i++) pages[i + 1] = additionalPageMaterials[i];
            return pages;
        }

        private ScreenInfo ReadScreen()
        {
            var safe = UnityEngine.Screen.safeArea;
            var offset = float2.zero;
            var width = UnityEngine.Screen.width;
            var height = UnityEngine.Screen.height;
            if (viewCamera != null)
            {
                width = viewCamera.pixelWidth;
                height = viewCamera.pixelHeight;
                // Notches belong to the physical screen, not to a render texture.
                if (viewCamera.targetTexture != null) return ScreenInfo.FromPixels(width, height);
                offset = new float2(viewCamera.pixelRect.x, viewCamera.pixelRect.y);
            }

            var min = new float2(safe.xMin, safe.yMin) - offset;
            var max = new float2(safe.xMax, safe.yMax) - offset;
            return ScreenInfo.FromPixels(width, height, new Rect2D(min, max));
        }
    }
}
