// Copyright (c) 2026 Objective Holdings Inc.
// SPDX-License-Identifier: LicenseRef-Objective-Holdings-SAL-1.0
// Source-available, not open source. Use is subject to LICENSE.md in the repository root.
using Microsoft.CodeAnalysis;
using TUnit.Assertions;
using TUnit.Core;

namespace OpenEndpoints.Generator.Tests;

public sealed class BuildTimeGenerationTests
{
    [Test]
    public async Task DocumentIsProducedWithoutStartingAHost()
    {
        var path = Path.Combine(
            RepoRoot.Path,
            "samples",
            "Sample.Orders",
            "wwwroot",
            "help",
            "v1",
            "openapi.json"
        );
        await Assert.That(File.Exists(path)).IsTrue();
        var json = await File.ReadAllTextAsync(path);
        await Assert
            .That(json.StartsWith("{\n  \"openapi\": \"3.2.0\"", StringComparison.Ordinal))
            .IsTrue();
        await Assert.That(json.Contains("\"/orders\"", StringComparison.Ordinal)).IsTrue();
        await Assert.That(json.Contains("\"/orders/{Id}\"", StringComparison.Ordinal)).IsTrue();
        await Assert.That(json.Contains("\"/orders/items\"", StringComparison.Ordinal)).IsTrue();
        await Assert.That(json.Contains("\"/health\"", StringComparison.Ordinal)).IsTrue();
        await Assert.That(json.Contains("\"GetHealth\"", StringComparison.Ordinal)).IsTrue();
        await Assert.That(json.Contains("\"CreateOrder\"", StringComparison.Ordinal)).IsTrue();
        await Assert.That(json.Contains("\"x-roles\"", StringComparison.Ordinal)).IsTrue();
        await Assert.That(json.Contains("ProblemDetails", StringComparison.Ordinal)).IsTrue();
        await Assert
            .That(
                File.Exists(Path.Combine(RepoRoot.Path, "samples", "Sample.Orders", "Program.cs"))
            )
            .IsTrue();
    }

    [Test]
    public async Task Generator_emits_the_document_constant_when_enabled()
    {
        var result = CompilationHost.RunGenerator(Snippets.GetEndpoint());
        await Assert
            .That(
                result.Diagnostics.IsDefaultOrEmpty
                    || result.Diagnostics.All(static d => d.Severity != DiagnosticSeverity.Error)
            )
            .IsTrue();
        var source = result
            .Results[0]
            .GeneratedSources.Single(static s => s.HintName == "OpenEndpointsDocument.g.cs")
            .SourceText.ToString();
        await Assert
            .That(source.Contains("internal const string Json", StringComparison.Ordinal))
            .IsTrue();
        await Assert
            .That(source.Contains("\"openapi\": \"3.2.0\"", StringComparison.Ordinal))
            .IsTrue();
    }

    [Test]
    public async Task Generator_emits_nothing_when_disabled()
    {
        var properties = CompilationHost.Defaults();
        properties["build_property.OpenEndpointsDocument"] = "false";
        var result = CompilationHost.RunGenerator(Snippets.GetEndpoint(), properties);
        await Assert
            .That(
                result
                    .Results[0]
                    .GeneratedSources.Any(static s => s.HintName == "OpenEndpointsDocument.g.cs")
            )
            .IsFalse();
    }
}
