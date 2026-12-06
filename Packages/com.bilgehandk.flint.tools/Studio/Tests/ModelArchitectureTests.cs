using System.IO;
using NUnit.Framework;

namespace Flint.Studio.Tests
{
    public sealed class ModelArchitectureTests
    {
        // The editing model must stay free of the editor so that it is testable and another front end can reuse it.
        [Test]
        public void Model_UsesNoUnityEngineOrEditorTypes()
        {
            var files = Directory.GetFiles("Packages/com.bilgehandk.flint.tools/Studio/Model", "*.cs", SearchOption.AllDirectories);
            Assert.IsNotEmpty(files);
            foreach (var file in files) StringAssert.DoesNotMatch(@"\bUnity(Engine|Editor)\b", File.ReadAllText(file), file);
        }
    }
}
