using Flint.Core;
using UnityEngine;

namespace Flint.Host
{
    /// <summary>
    /// Vibration of a phone: on Android a short pulse whose length and force follow the strength; on iOS only
    /// <see cref="Haptic.Heavy"/> does anything, with the system's own long buzz. Elsewhere nothing shakes.
    /// </summary>
    public sealed class UnityHapticOutput : IHapticOutput
    {
        private AndroidJavaObject vibrator;
        private AndroidJavaClass effects;
        private bool looked;

        /// <inheritdoc />
        public void Play(Haptic strength)
        {
            if (strength == Haptic.None) return;
            if (Application.platform == RuntimePlatform.Android) Pulse(strength);
#if UNITY_IOS || UNITY_ANDROID
            // Only phone players have Handheld. Naming Vibrate also makes Unity ask Android for the permission to vibrate.
            else if (strength == Haptic.Heavy && Application.platform == RuntimePlatform.IPhonePlayer) Handheld.Vibrate();
#endif
        }

        private void Pulse(Haptic strength)
        {
            if (!looked)
            {
                looked = true;
                using var player = new AndroidJavaClass("com.unity3d.player.UnityPlayer");
                using var activity = player.GetStatic<AndroidJavaObject>("currentActivity");
                vibrator = activity.Call<AndroidJavaObject>("getSystemService", "vibrator");
                using var version = new AndroidJavaClass("android.os.Build$VERSION");
                if (version.GetStatic<int>("SDK_INT") >= 26) effects = new AndroidJavaClass("android.os.VibrationEffect");
            }

            if (vibrator == null) return;
            var milliseconds = strength == Haptic.Light ? 12L : strength == Haptic.Medium ? 25L : 45L;
            var force = strength == Haptic.Light ? 60 : strength == Haptic.Medium ? 140 : 255;
            if (effects == null)
            {
                vibrator.Call("vibrate", milliseconds);
                return;
            }

            using var effect = effects.CallStatic<AndroidJavaObject>("createOneShot", milliseconds, force);
            vibrator.Call("vibrate", effect);
        }
    }
}
