using System;
using NUnit.Framework;
using UnityEditor;
using UnityEditor.Build;

namespace Flint.Tools.Tests
{
    public sealed class BuildScriptTests
    {
        private static readonly string[] Scenes = { "Assets/Game/Scenes/Main.unity" };

        [TestCase(BuildTarget.StandaloneWindows64, "Builds/Windows/Flint.exe")]
        [TestCase(BuildTarget.StandaloneOSX, "Builds/macOS/Flint.app")]
        [TestCase(BuildTarget.Android, "Builds/Android/Flint.aab")]
        [TestCase(BuildTarget.iOS, "Builds/iOS")]
        [TestCase(BuildTarget.WebGL, "Builds/Web")]
        public void BuildProfile_For_UsesReleaseSettings(BuildTarget target, string output)
        {
            var profile = BuildProfile.For(target);
            Assert.AreEqual(target, profile.Target);
            Assert.AreEqual(output, profile.DefaultOutput);
            Assert.AreEqual(ManagedStrippingLevel.High, profile.Stripping);
            var expected = target == BuildTarget.WebGL ? Il2CppCodeGeneration.OptimizeSize : Il2CppCodeGeneration.OptimizeSpeed;
            Assert.AreEqual(expected, profile.CodeGeneration);
        }

        [Test]
        public void BuildProfile_For_RejectsUnsupportedTarget()
        {
            Assert.Throws<ArgumentException>(() => BuildProfile.For(BuildTarget.tvOS));
        }

        [Test]
        public void BuildProfile_Apply_WritesPlayerSettings()
        {
            var named = NamedBuildTarget.Android;
            var backend = PlayerSettings.GetScriptingBackend(named);
            var arch = PlayerSettings.Android.targetArchitectures;
            var stripping = PlayerSettings.GetManagedStrippingLevel(named);
            var generation = PlayerSettings.GetIl2CppCodeGeneration(named);
            var bundle = EditorUserBuildSettings.buildAppBundle;
            var texture = EditorUserBuildSettings.androidBuildSubtarget;
            try
            {
                BuildProfile.For(BuildTarget.Android).Apply();
                Assert.AreEqual(ScriptingImplementation.IL2CPP, PlayerSettings.GetScriptingBackend(named));
                Assert.AreEqual(AndroidArchitecture.ARM64, PlayerSettings.Android.targetArchitectures);
                Assert.AreEqual(ManagedStrippingLevel.High, PlayerSettings.GetManagedStrippingLevel(named));
                Assert.IsTrue(EditorUserBuildSettings.buildAppBundle);
                Assert.AreEqual(MobileTextureSubtarget.ASTC, EditorUserBuildSettings.androidBuildSubtarget);
            }
            finally
            {
                PlayerSettings.SetScriptingBackend(named, backend);
                PlayerSettings.Android.targetArchitectures = arch;
                PlayerSettings.SetManagedStrippingLevel(named, stripping);
                PlayerSettings.SetIl2CppCodeGeneration(named, generation);
                EditorUserBuildSettings.buildAppBundle = bundle;
                EditorUserBuildSettings.androidBuildSubtarget = texture;
            }
        }

        [Test]
        public void BuildProfile_IOSSimulator_TargetsTheArm64Simulator_AndTheDeviceProfileSwitchesBack()
        {
            var named = NamedBuildTarget.iOS;
            var backend = PlayerSettings.GetScriptingBackend(named);
            var stripping = PlayerSettings.GetManagedStrippingLevel(named);
            var generation = PlayerSettings.GetIl2CppCodeGeneration(named);
            var sdk = PlayerSettings.iOS.sdkVersion;
            var architecture = PlayerSettings.iOS.simulatorSdkArchitecture;
            try
            {
                var simulator = BuildProfile.IOSSimulator();
                Assert.AreEqual(BuildTarget.iOS, simulator.Target);
                Assert.AreEqual("Builds/iOSSimulator", simulator.DefaultOutput);
                Assert.AreEqual(ManagedStrippingLevel.High, simulator.Stripping, "the simulator tests what ships");
                simulator.Apply();
                Assert.AreEqual(iOSSdkVersion.SimulatorSDK, PlayerSettings.iOS.sdkVersion);
                Assert.AreEqual(AppleMobileArchitectureSimulator.ARM64, PlayerSettings.iOS.simulatorSdkArchitecture);
                Assert.AreEqual(ScriptingImplementation.IL2CPP, PlayerSettings.GetScriptingBackend(named));
                BuildProfile.For(BuildTarget.iOS).Apply();
                Assert.AreEqual(iOSSdkVersion.DeviceSDK, PlayerSettings.iOS.sdkVersion);
            }
            finally
            {
                PlayerSettings.SetScriptingBackend(named, backend);
                PlayerSettings.SetManagedStrippingLevel(named, stripping);
                PlayerSettings.SetIl2CppCodeGeneration(named, generation);
                PlayerSettings.iOS.sdkVersion = sdk;
                PlayerSettings.iOS.simulatorSdkArchitecture = architecture;
            }
        }

        [TestCase(new[] { "Unity", "-flintOutput", "out/x" }, "out/x")]
        [TestCase(new[] { "Unity", "-batchmode" }, "fallback")]
        public void BuildScript_ReadOutput_ParsesArgument(string[] args, string expected)
        {
            Assert.AreEqual(expected, BuildScript.ReadOutput(args, "fallback"));
        }

        [Test]
        public void BuildScript_ReadOutput_RejectsMissingValue()
        {
            Assert.Throws<ArgumentException>(() => BuildScript.ReadOutput(new[] { "-flintOutput" }, "x"));
        }

        [Test]
        public void BuildScript_Run_ReturnsDistinctExitCodes()
        {
            // Never applies settings for unsupported or scene-less builds.
            Assert.AreEqual(2, BuildScript.Run(BuildTarget.StandaloneOSX, Scenes, "o", _ => true, _ => false));
            Assert.AreEqual(3, BuildScript.Run(BuildTarget.StandaloneOSX, new string[0], "o", _ => true, _ => true));
        }

        [TestCase(true, 0)]
        [TestCase(false, 1)]
        public void BuildScript_Run_MapsBuildResult(bool success, int expected)
        {
            var named = NamedBuildTarget.Standalone;
            var backend = PlayerSettings.GetScriptingBackend(named);
            var stripping = PlayerSettings.GetManagedStrippingLevel(named);
            var generation = PlayerSettings.GetIl2CppCodeGeneration(named);
            try
            {
                BuildPlayerOptions seen = default;
                var code = BuildScript.Run(BuildTarget.StandaloneOSX, Scenes, "o", o => { seen = o; return success; }, _ => true);
                Assert.AreEqual(expected, code);
                Assert.AreEqual("o", seen.locationPathName);
                Assert.AreEqual(BuildOptions.None, seen.options & BuildOptions.Development);
            }
            finally
            {
                PlayerSettings.SetScriptingBackend(named, backend);
                PlayerSettings.SetManagedStrippingLevel(named, stripping);
                PlayerSettings.SetIl2CppCodeGeneration(named, generation);
            }
        }

        [Test]
        public void BuildScript_Run_ReturnsFailureWhenBuildThrows()
        {
            var named = NamedBuildTarget.Standalone;
            var backend = PlayerSettings.GetScriptingBackend(named);
            var stripping = PlayerSettings.GetManagedStrippingLevel(named);
            var generation = PlayerSettings.GetIl2CppCodeGeneration(named);
            try
            {
                UnityEngine.TestTools.LogAssert.ignoreFailingMessages = true;
                Assert.AreEqual(1, BuildScript.Run(BuildTarget.StandaloneOSX, Scenes, "o", _ => throw new InvalidOperationException("boom"), _ => true));
            }
            finally
            {
                UnityEngine.TestTools.LogAssert.ignoreFailingMessages = false;
                PlayerSettings.SetScriptingBackend(named, backend);
                PlayerSettings.SetManagedStrippingLevel(named, stripping);
                PlayerSettings.SetIl2CppCodeGeneration(named, generation);
            }
        }
    }
}
