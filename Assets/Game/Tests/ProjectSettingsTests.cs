using NUnit.Framework;
using UnityEditor;

namespace Game.Tests
{
    public sealed class ProjectSettingsTests
    {
        // The splash screen was about two seconds of the start-up (docs, Build and CI); the owner switched it off.
        [Test]
        public void Project_ShowsNoUnitySplashScreen()
        {
            Assert.IsFalse(PlayerSettings.SplashScreen.show);
        }
    }
}
