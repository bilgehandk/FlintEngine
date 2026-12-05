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

        // Regression: the Flint tool package depends on the UI Toolkit module, which switches the physics module on,
        // and players then carried PhysX: 4 MB of the iOS app. Nothing in Flint uses Unity's physics.
        [Test]
        public void Project_ShipsNoPhysicsEngine()
        {
            const string none = "3737844653"; // The id Unity lists for the physics SDK "None".
            StringAssert.Contains("m_CurrentBackendId: " + none, File.ReadAllText("ProjectSettings/DynamicsManager.asset"));
        }
    }
}
