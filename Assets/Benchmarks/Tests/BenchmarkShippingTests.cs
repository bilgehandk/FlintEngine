using System.Linq;
using NUnit.Framework;
using UnityEditor.Compilation;

namespace Flint.Benchmarks.Tests
{
    public sealed class BenchmarkShippingTests
    {
        // The benchmarks are tools of the engine. A game must not carry their code to a phone.
        [Test]
        public void AGameBuild_DoesNotContainTheBenchmarks()
        {
            var player = CompilationPipeline.GetAssemblies(AssembliesType.PlayerWithoutTestAssemblies)
                .Select(assembly => assembly.name).ToArray();

            CollectionAssert.Contains(player, "Flint.Host");
            CollectionAssert.DoesNotContain(player, "Flint.Benchmarks");
        }
    }
}
