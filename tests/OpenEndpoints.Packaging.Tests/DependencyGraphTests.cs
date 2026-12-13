// Copyright (c) 2026 Objective Holdings Inc.
// SPDX-License-Identifier: LicenseRef-Objective-Holdings-SAL-1.0
// Source-available, not open source. Use is subject to LICENSE.md in the repository root.
using OpenEndpoints.Abstractions;
using OpenEndpoints.AI;
using OpenEndpoints.FluentValidation;
using OpenEndpoints.StartupExtensions;
using TUnit.Assertions;
using TUnit.Core;

namespace OpenEndpoints.Packaging.Tests;

public sealed class DependencyGraphTests
{
    [Test]
    public async Task Abstractions_references_only_the_framework()
    {
        foreach (var name in Names(typeof(Outcome).Assembly))
        {
            await Assert.That(IsFramework(name)).IsTrue();
        }
    }

    [Test]
    public async Task Runtime_references_abstractions_and_does_not_reference_adapters()
    {
        var names = Names(typeof(OpenEndpointsServiceCollectionExtensions).Assembly);
        await Assert.That(names.Contains("OpenEndpoints.Abstractions")).IsTrue();
        await Assert.That(names.Contains("FluentValidation")).IsFalse();
        await Assert.That(names.Contains("OpenEndpoints.FluentValidation")).IsFalse();
        await Assert.That(names.Contains("OpenEndpoints.AI")).IsFalse();
        await Assert
            .That(
                names.Any(static n =>
                    n.StartsWith("Microsoft.Extensions.AI", StringComparison.Ordinal)
                )
            )
            .IsFalse();
    }

    [Test]
    public async Task FluentValidation_adapter_references_abstractions_and_fluent_validation()
    {
        var names = Names(typeof(FluentValidationRequestValidator<>).Assembly);
        await Assert.That(names.Contains("OpenEndpoints.Abstractions")).IsTrue();
        await Assert.That(names.Contains("FluentValidation")).IsTrue();
        await Assert.That(names.Contains("OpenEndpoints")).IsFalse();
        await Assert.That(names.Contains("OpenEndpoints.AI")).IsFalse();
    }

    [Test]
    public async Task Ai_adapter_references_runtime_and_meai()
    {
        var names = Names(typeof(AIExtensions).Assembly);
        await Assert.That(names.Contains("OpenEndpoints")).IsTrue();
        await Assert
            .That(
                names.Any(static n =>
                    n.StartsWith("Microsoft.Extensions.AI", StringComparison.Ordinal)
                )
            )
            .IsTrue();
        await Assert.That(names.Contains("FluentValidation")).IsFalse();
        await Assert.That(names.Contains("OpenEndpoints.FluentValidation")).IsFalse();
    }

    private static HashSet<string> Names(System.Reflection.Assembly assembly) =>
        assembly
            .GetReferencedAssemblies()
            .Select(static r => r.Name ?? string.Empty)
            .ToHashSet(StringComparer.Ordinal);

    private static bool IsFramework(string name) =>
        name.StartsWith("System", StringComparison.Ordinal)
        || name.Equals("netstandard", StringComparison.Ordinal);
}
