using System.Runtime.CompilerServices;

[assembly: InternalsVisibleTo("Flint.Core.Tests")]
// Flint 3D keeps its meshes in the same container and reads glTF with the same JSON parser.
[assembly: InternalsVisibleTo("Flint.Core3D")]
[assembly: InternalsVisibleTo("Flint.Core3D.Tests")]
// The editor model reads the schema and parses scene text with the compiler's own parser.
[assembly: InternalsVisibleTo("Flint.Studio.Model")]
// The render benchmarks prototype alternative writers on top of the shared culling code.
[assembly: InternalsVisibleTo("Flint.Benchmarks")]
[assembly: InternalsVisibleTo("Flint.Benchmarks.Tests")]
