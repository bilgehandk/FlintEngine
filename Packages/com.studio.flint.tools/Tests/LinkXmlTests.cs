using System.IO;
using System.Linq;
using System.Xml.Linq;
using NUnit.Framework;

namespace Flint.Tools.Tests
{
    public sealed class LinkXmlTests
    {
        // Regression: with High stripping and no link.xml, lib_burst_generated was empty in every player build
        // and all jobs ran 30-70x slower on Mono/IL2CPP.
        [Test]
        public void LinkXml_PreservesUnityBurstForAheadOfTimeCompilation()
        {
            var path = Path.GetFullPath("Assets/Game/link.xml");
            Assert.IsTrue(File.Exists(path), $"{path} is missing");
            var preserved = XDocument.Load(path).Descendants("assembly")
                .Where(a => (string)a.Attribute("preserve") == "all")
                .Select(a => (string)a.Attribute("fullname"));
            CollectionAssert.Contains(preserved.ToArray(), "Unity.Burst");
        }
    }
}
