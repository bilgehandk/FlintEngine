using Flint.Core;
using Flint.Core3D;
using NUnit.Framework;

namespace Flint.Tools.Tests
{
    // The documentation site quotes the marked regions, so they are compiled and run with every test pass.
    public sealed class DocsExampleSchemaTests
    {
        // snippet:studio-schema
        // In the game's runtime assembly: the component and the one place that lists them all.
        public struct Health
        {
            public int Points;
        }

        public static void AddGameComponents(ComponentSchema schema) =>
            schema.Add("game.health", defaults: new Health { Points = 3 });

        // In the game's editor assembly: this makes Studio and the content compiler know them.
        public sealed class GameContentSchema : IContentSchema
        {
            public void Register(ComponentSchema schema) => AddGameComponents(schema);
        }
        // endsnippet

        [Test]
        public void Docs_SchemaExample_AddsTheComponent()
        {
            var schema = ContentSchemas.Create(new[] { typeof(GameContentSchema) });
            Assert.AreEqual(ComponentSchema.CreateStandard().Add3D().Count + 1, schema.Count);
        }
    }
}
