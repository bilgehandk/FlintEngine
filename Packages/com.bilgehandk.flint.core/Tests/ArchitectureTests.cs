using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using NUnit.Framework;

namespace Flint.Core.Tests
{
    /// <summary>
    /// NativeArray and jobs live in UnityEngine.CoreModule, so Core cannot set noEngineReferences.
    /// These tests enforce the boundary instead.
    /// </summary>
    public sealed class ArchitectureTests
    {
        private static readonly Regex Forbidden = new Regex(@"\bUnityEngine\b|\bUnityEditor\b|\busing\s+System\.Linq\b");

        [Test]
        public void Core_Sources_DoNotUseEngineNamespacesOrLinq()
        {
            var files = Directory.GetFiles(Path.GetFullPath("Packages/com.bilgehandk.flint.core/Runtime"), "*.cs", SearchOption.AllDirectories);
            Assert.IsNotEmpty(files);
            var offenders = files.Where(f => Forbidden.IsMatch(File.ReadAllText(f))).Select(Path.GetFileName).ToArray();
            Assert.IsEmpty(offenders);
        }

        [Test]
        public void Core_Assembly_UsesOnlyAllowedEngineTypes()
        {
            // Unity's job post processor adds the editor reference in editor builds; the source test above forbids using it.
            // Referenced assemblies stay limited to the BCL, DOTS libraries and CoreModule (NativeArray, jobs).
            var allowed = new Regex(@"^(mscorlib|netstandard|System(\..*)?|Unity\.(Burst|Collections|Mathematics)|UnityEngine\.CoreModule|UnityEditor\.CoreModule)$");
            var offenders = typeof(World).Assembly.GetReferencedAssemblies().Select(a => a.Name).Where(n => !allowed.IsMatch(n)).ToArray();
            Assert.IsEmpty(offenders);
        }
    }
}
