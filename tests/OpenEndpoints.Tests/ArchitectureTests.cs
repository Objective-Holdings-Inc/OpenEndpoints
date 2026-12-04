using OpenEndpoints.StartupExtensions;
using TUnit.Assertions;
using TUnit.Core;

namespace OpenEndpoints.Tests;

public sealed class ArchitectureTests
{
    [Test]
    public async Task NoReferenceToAnyProductProject()
    {
        var runtime = typeof(OpenEndpointsServiceCollectionExtensions).Assembly;
        var abstractions = typeof(OpenEndpoints.Abstractions.Outcome).Assembly;

        foreach (var assembly in new[] { runtime, abstractions })
        {
            foreach (var reference in assembly.GetReferencedAssemblies())
            {
                var name = reference.Name ?? string.Empty;
                await Assert.That(IsLibraryReference(name)).IsTrue();
            }
        }
    }

    private static bool IsLibraryReference(string name) =>
        name.StartsWith("System", StringComparison.Ordinal)
        || name.StartsWith("Microsoft", StringComparison.Ordinal)
        || name.StartsWith("OpenEndpoints", StringComparison.Ordinal)
        || name.Equals("FluentValidation", StringComparison.Ordinal)
        || name.StartsWith("Raven", StringComparison.Ordinal)
        || name.Equals("Sparrow", StringComparison.Ordinal)
        || name.Equals("netstandard", StringComparison.Ordinal);
}
