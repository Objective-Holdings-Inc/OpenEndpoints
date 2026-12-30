// Copyright (c) 2026 Objective Holdings Inc.
// SPDX-License-Identifier: LicenseRef-Objective-Holdings-SAL-1.0
// Source-available, not open source. Use is subject to LICENSE.md in the repository root.
using System.Text.Json.Nodes;
using OpenEndpoints.Merge;
using OpenEndpoints.Merge.Tests.Fixtures;
using TUnit.Assertions;
using TUnit.Core;

namespace OpenEndpoints.Merge.Tests;

public sealed class OpenApiSchemaTests
{
    [Test]
    public async Task MergedDocument_PassesVendoredOpenApi32Schema()
    {
        var result = new MergeEngine(SampleDocuments.Options()).Merge([
            SampleDocuments.OpenApi("orders", "/items", schemaName: "Item"),
            SampleDocuments.OpenApi("notes", "/list", schemaName: "Note"),
        ]);
        await Assert.That(result.Succeeded).IsTrue();
        await Assert.That(SchemaFiles.OpenApi32().IsValid(result.WriteOpenApiUtf8())).IsTrue();
    }

    [Test]
    public async Task ValidatorSeam_CanBeReplaced()
    {
        var called = false;
        var engine = new MergeEngine(
            SampleDocuments.Options(),
            validator: new DelegateValidator(_ =>
            {
                called = true;
                return [];
            })
        );
        var result = engine.Merge([SampleDocuments.OpenApi("orders", "/items")]);
        await Assert.That(result.Succeeded).IsTrue();
        await Assert.That(called).IsTrue();
    }

    private sealed class DelegateValidator(
        Func<JsonNode, IReadOnlyList<OpenEndpoints.Merge.Diagnostics.MergeDiagnostic>> validate
    ) : OpenEndpoints.Merge.Validation.IOpenApiDocumentValidator
    {
        public IReadOnlyList<OpenEndpoints.Merge.Diagnostics.MergeDiagnostic> Validate(
            JsonNode document
        ) => validate(document);
    }
}
