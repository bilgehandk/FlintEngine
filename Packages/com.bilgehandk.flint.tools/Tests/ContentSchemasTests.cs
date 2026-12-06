using System;
using System.Linq;
using Flint.Core;
using Flint.Core3D;
using NUnit.Framework;

namespace Flint.Tools.Tests
{
    public sealed class ContentSchemasTests
    {
        private struct Health
        {
            public int Points;
        }

        private sealed class AddsHealth : IContentSchema
        {
            public void Register(ComponentSchema schema) => schema.Add<Health>("test.health");
        }

        private sealed class TakesAStandardKey : IContentSchema
        {
            public void Register(ComponentSchema schema) => schema.Add<Health>("flint.position");
        }

        private sealed class NeedsAnArgument : IContentSchema
        {
            public NeedsAnArgument(int unused) { }
            public void Register(ComponentSchema schema) { }
        }

        private abstract class Unfinished : IContentSchema
        {
            public abstract void Register(ComponentSchema schema);
        }

        [Test]
        public void Create_AddsTheComponentsOfEveryProviderToTheStandardOnes()
        {
            var schema = ContentSchemas.Create(new[] { typeof(AddsHealth), typeof(Unfinished) });
            Assert.AreEqual(ComponentSchema.CreateStandard().Add3D().Count + 1, schema.Count);
        }

        [TestCase(typeof(TakesAStandardKey))]
        [TestCase(typeof(NeedsAnArgument))]
        public void Create_NamesTheProviderThatFails(Type provider)
        {
            var error = Assert.Throws<FlintAssetException>(() => ContentSchemas.Create(new[] { provider }));
            StringAssert.Contains(provider.Name, error.Message);
        }

        [Test]
        public void Create_IgnoresProvidersThatBelongToTests()
        {
            // The providers above are in a test assembly: they must never reach the project's content.
            CollectionAssert.DoesNotContain(ContentSchemas.Providers().Select(t => t.Name).ToArray(), nameof(AddsHealth));
            Assert.DoesNotThrow(() => ContentSchemas.Create());
        }
    }
}
