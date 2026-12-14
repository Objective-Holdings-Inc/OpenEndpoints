// Copyright (c) 2026 Objective Holdings Inc.
// SPDX-License-Identifier: LicenseRef-Objective-Holdings-SAL-1.0
// Source-available, not open source. Use is subject to LICENSE.md in the repository root.
using Microsoft.OpenApi;
using TUnit.Assertions;
using TUnit.Core;

namespace OpenEndpoints.Generator.Tests;

public sealed class OpenApi32ValidationTests
{
    [Test]
    public async Task Sample_document_matches_official_oas_32_schema()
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
        await AssertValid(json);
    }

    [Test]
    public async Task Composed_document_matches_official_oas_32_schema()
    {
        var (json, diagnostics, _) = CompilationHost.Compose(Snippets.GetEndpoint());
        await Assert.That(diagnostics.IsDefaultOrEmpty).IsTrue();
        await Assert.That(json).IsNotNull();
        await AssertValid(json!);
    }

    [Test]
    public async Task Microsoft_open_api_reads_the_document()
    {
        var (json, diagnostics, _) = CompilationHost.Compose(Snippets.GetEndpoint());
        await Assert.That(diagnostics.IsDefaultOrEmpty).IsTrue();
        await Assert.That(json).IsNotNull();
        using var stream = new MemoryStream(System.Text.Encoding.UTF8.GetBytes(json!));
        var read = OpenApiDocument.Load(stream, "json");
        await Assert.That(read.Document).IsNotNull();
        var diagnostic = read.Diagnostic
            ?? throw new InvalidOperationException("OpenAPI diagnostic is missing.");
        await Assert.That(diagnostic.SpecificationVersion).IsEqualTo(OpenApiSpecVersion.OpenApi3_2);
        await Assert.That(diagnostic.Errors.Count).IsEqualTo(0);
    }

    internal static async Task AssertValid(string json)
    {
        var schemaPath = Path.Combine(AppContext.BaseDirectory, "Vendor", "oas-3.2-schema.json");
        await Assert.That(File.Exists(schemaPath)).IsTrue();
        var schema = CompiledSchema.FromText(await File.ReadAllTextAsync(schemaPath));
        var details = schema.Explain(json);
        if (details.Length > 0)
        {
            throw new InvalidOperationException("OAS 3.2 schema refused the document:\n" + details);
        }
    }
}
