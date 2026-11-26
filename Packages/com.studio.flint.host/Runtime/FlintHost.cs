using System;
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

        private SpriteMeshRenderer spriteRenderer;

        /// <summary>The running loop, or null before <see cref="Run"/> and after destruction.</summary>
        public HostLoop Loop { get; private set; }

        /// <summary>Material used for sprites. Changing it only takes effect before <see cref="Run"/>.</summary>
        public Material SpriteMaterial
        {
            get => spriteMaterial;
            set => spriteMaterial = value;
        }

        /// <summary>Starts driving <paramref name="app"/>. May be called once.</summary>
        public void Run(IFlintApp app)
        {
            if (Loop != null) throw new InvalidOperationException("The host is already running.");
            // vSync overrides targetFrameRate on desktop, so it is switched off deliberately.
            QualitySettings.vSyncCount = 0;
            Application.targetFrameRate = targetFrameRate;
            spriteRenderer = spriteMaterial != null ? new SpriteMeshRenderer(spriteMaterial, gameObject.layer) : null;
            try
            {
                Loop = new HostLoop(app, entityCapacity, spriteRenderer, spriteCapacity);
            }
            catch
            {
                spriteRenderer?.Dispose();
                spriteRenderer = null;
                throw;
            }
        }

        private void Update() => Loop?.Frame(Time.unscaledDeltaTime);

        private void OnDestroy()
        {
            Loop?.Dispose();
            Loop = null;
            spriteRenderer?.Dispose();
            spriteRenderer = null;
        }
    }
}
