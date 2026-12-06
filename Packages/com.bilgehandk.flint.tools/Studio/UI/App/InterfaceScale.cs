using UnityEngine;

namespace Flint.Studio
{
    /// <summary>
    /// How large the application draws itself: what suits the density of the screen, times what was chosen. The Unity
    /// editor has a setting of its own for this.
    /// </summary>
    internal static class InterfaceScale
    {
        public const string Key = "Flint.Studio.InterfaceScale";
        public static readonly float[] Choices = { 0.8f, 0.9f, 1, 1.1f, 1.25f, 1.5f };

        public static float Chosen
        {
            get
            {
                var kept = PlayerPrefs.GetFloat(Key, 1);
                return System.Array.IndexOf(Choices, kept) < 0 ? 1 : kept;
            }
            set => PlayerPrefs.SetFloat(Key, value);
        }

        /// <summary>The scale on a screen of a density, in quarter steps: 1 on a plain monitor, 2 on a dense laptop.</summary>
        public static float Of(float dpi) => Mathf.Clamp(Mathf.Round(dpi / 120f * 4) / 4, 1, 3) * Chosen;
    }
}
