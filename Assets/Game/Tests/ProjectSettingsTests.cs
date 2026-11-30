using System.IO;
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

        // Regression: the module was added for the editor tool, which does not need it, and grew the Android bundle
        // by 1.7 MB because a module in the manifest ships with the player.
        [Test]
        public void Project_ShipsNoUiToolkitModule()
        {
            StringAssert.DoesNotContain("com.unity.modules.uielements", File.ReadAllText("Packages/manifest.json"));
        }
    }
}
