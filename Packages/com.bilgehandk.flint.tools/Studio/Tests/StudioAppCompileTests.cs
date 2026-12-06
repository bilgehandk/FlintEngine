using System.IO;
using System.Linq;
using NUnit.Framework;
using UnityEditor;
using UnityEditor.Build.Player;

namespace Flint.Studio.Tests
{
    public sealed class StudioAppCompileTests
    {
        private static string[] PlayerAssemblies(string[] defines)
        {
            var folder = Path.Combine("Temp", "FlintStudioScripts" + (defines.Length == 0 ? "Game" : "App"));
            try
            {
                var settings = new ScriptCompilationSettings
                {
                    target = BuildTarget.StandaloneOSX,
                    group = BuildTargetGroup.Standalone,
                    options = ScriptCompilationOptions.DevelopmentBuild,
                    // Compiled from inside the editor, the engine libraries want the safety handles of these checks.
                    extraScriptingDefines = defines.Append("ENABLE_UNITY_COLLECTIONS_CHECKS").ToArray(),
                };
                var result = PlayerBuildInterface.CompilePlayerScripts(settings, folder);
                return result.assemblies.Select(Path.GetFileNameWithoutExtension).ToArray();
            }
            finally
            {
                if (Directory.Exists(folder)) Directory.Delete(folder, true);
            }
        }

        [Test]
        public void TheStudioApp_CompilesWithoutTheUnityEditor()
        {
            var assemblies = PlayerAssemblies(new[] { StudioAppBuild.Define });

            Assert.That(assemblies, Is.SupersetOf(new[] { "Flint.Studio", "Flint.Studio.Model", "Flint.Tools" }));
        }

        [Test]
        public void AGameBuild_CarriesNoneOfTheStudio()
        {
            var assemblies = PlayerAssemblies(new string[0]);

            Assert.That(assemblies, Does.Contain("Flint.Host"));
            Assert.That(assemblies, Has.None.EqualTo("Flint.Studio").Or.EqualTo("Flint.Studio.Model").Or.EqualTo("Flint.Tools"));
        }
    }
}
