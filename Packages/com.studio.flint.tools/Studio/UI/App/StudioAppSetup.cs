using UnityEngine;
using UnityEngine.UIElements;

namespace Flint.Studio
{
    /// <summary>
    /// The one object of the application's scene: it carries what the build must include, and starts the application. In
    /// the Unity editor it only holds those references.
    /// </summary>
    public sealed class StudioAppSetup : MonoBehaviour
    {
        [SerializeField] internal PanelSettings panel;
        [SerializeField] internal StyleSheet studioStyle;
        [SerializeField] internal StyleSheet appStyle;
        // Referencing a material keeps the sprite shader in the build.
        [SerializeField] internal Material spriteMaterial;

#if !UNITY_EDITOR
        private void Awake() => gameObject.AddComponent<StudioApp>().Run(this);
#endif
    }
}
