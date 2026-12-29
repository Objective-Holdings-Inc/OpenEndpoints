// Copyright (c) 2026 Objective Holdings Inc.
// SPDX-License-Identifier: LicenseRef-Objective-Holdings-SAL-1.0
// Source-available, not open source. Use is subject to LICENSE.md in the repository root.
using System.Reflection.Metadata;
using System.Reflection.PortableExecutable;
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

    /// <summary>
    /// D8/D9: the runtime registers endpoints through generated code; the metadata of the runtime
    /// assembly names no assembly scan, whatever a suppression would hide.
    /// </summary>
    [Test]
    public async Task RuntimeAssemblyHasNoAssemblyScan()
    {
        using var stream = File.OpenRead(
            typeof(OpenEndpointsServiceCollectionExtensions).Assembly.Location
        );
        using var pe = new PEReader(stream);
        var metadata = pe.GetMetadataReader();
        var referenced = metadata
            .MemberReferences.Select(h => metadata.GetString(metadata.GetMemberReference(h).Name))
            .ToHashSet(StringComparer.Ordinal);

        foreach (
            var scan in new[]
            {
                "GetTypes",
                "GetExportedTypes",
                "MakeGenericMethod",
                "MakeGenericType",
            }
        )
        {
            await Assert.That(referenced.Contains(scan)).IsFalse();
        }
    }

    private static bool IsLibraryReference(string name) =>
        name.StartsWith("System", StringComparison.Ordinal)
        || name.StartsWith("Microsoft", StringComparison.Ordinal)
        || name.StartsWith("OpenEndpoints", StringComparison.Ordinal)
        || name.Equals("OpenTransport.Serialization", StringComparison.Ordinal)
        || name.Equals("netstandard", StringComparison.Ordinal);
}
