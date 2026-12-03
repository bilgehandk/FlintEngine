using System;
using Flint.Core;
using Unity.Mathematics;
using UnityEngine;

namespace Flint.Host
{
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

        private SpriteMeshRenderer spriteRenderer;
        private IDisposable ownedApp;
        private UnityAudioOutput audioOutput;
        private bool startupLogged;
        private int? previousVSync;
        private int previousFrameRate;

        /// <summary>The running loop, or null before <see cref="Run"/> and after destruction.</summary>
        public HostLoop Loop { get; private set; }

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
            if (Loop != null) throw new InvalidOperationException("The host is already running.");
            // vSync overrides targetFrameRate on desktop, so it is switched off deliberately.
            previousVSync = QualitySettings.vSyncCount;
            previousFrameRate = Application.targetFrameRate;
            QualitySettings.vSyncCount = 0;
            Application.targetFrameRate = targetFrameRate;
            spriteRenderer = spriteMaterial != null ? new SpriteMeshRenderer(PageMaterials(), gameObject.layer) : null;
            try
            {
#if !ENABLE_LEGACY_INPUT_MANAGER
                if (InputSource == null) throw new InvalidOperationException(UnityInputBackend.Switched);
#endif
                var source = InputSource ?? new UnityInputSource(new UnityInputBackend());
                if (sounds != null && sounds.Length > 0) audioOutput = new UnityAudioOutput(gameObject, sounds, voices);
                Loop = new HostLoop(app, entityCapacity, spriteRenderer, spriteCapacity, source,
                    audioOutput?.Catalog, audioOutput, voices);
                Loop.Screen = ReadScreen();
            }
            catch
            {
                spriteRenderer?.Dispose();
                spriteRenderer = null;
                audioOutput?.Dispose();
                audioOutput = null;
                throw;
            }
        }

        private void Start()
        {
            if (Loop != null || appAsset == null && sceneRoot == null) return;
            var app = appAsset != null ? appAsset.CreateApp() : sceneRoot.CreateApp();
            // Remembered before Run so that a failing start does not leak it.
            ownedApp = app as IDisposable;
            Run(app);
        }

        private void Update()
        {
            if (Loop == null) return;
            Loop.Screen = ReadScreen();
            Loop.Frame(Time.unscaledDeltaTime);
            if (!startupLogged && Loop.Sprites.QuadCount > 0) LogStartup();
            if (viewCamera != null) CameraDriver.Apply(viewCamera, Loop.Camera);
        }

        private void OnDestroy()
        {
            Loop?.Dispose();
            Loop = null;
            spriteRenderer?.Dispose();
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
