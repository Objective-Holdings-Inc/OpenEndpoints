// Copyright (c) 2026 Objective Holdings Inc.
// SPDX-License-Identifier: LicenseRef-Objective-Holdings-SAL-1.0
// Source-available, not open source. Use is subject to LICENSE.md in the repository root.
using OpenEndpoints.Merge;
using OpenEndpoints.Merge.Diagnostics;
using OpenEndpoints.Merge.Documents;
using OpenEndpoints.Merge.Tests.Fixtures;
using TUnit.Assertions;
using TUnit.Core;

namespace OpenEndpoints.Merge.Tests;

public sealed class ConflictMatrixTests
{
    [Test]
    public async Task DuplicatePathAndMethod_IsError()
    {
        var a = SampleDocuments.OpenApi("orders", "/items", mountPrefix: "/api");
        var b = SampleDocuments.OpenApi("billing", "/items", mountPrefix: "/api");
        var result = new MergeEngine(SampleDocuments.Options()).Merge([a, b]);
        await Assert.That(result.Succeeded).IsFalse();
        await Assert
            .That(result.Report.Diagnostics.Any(static d => d.Code == OemCodes.DuplicatePathMethod))
            .IsTrue();
    }

    [Test]
    public async Task IdenticalSchemas_AreDeduped()
    {
        var schema = """{"type":"object","properties":{"id":{"type":"string","format":"uuid"}}}""";
        var a = SampleDocuments.OpenApi("orders", "/a", schemaName: "Item", schemaBody: schema);
        var b = SampleDocuments.OpenApi("billing", "/b", schemaName: "Item", schemaBody: schema);
        var result = new MergeEngine(SampleDocuments.Options()).Merge([a, b]);
        await Assert.That(result.Succeeded).IsTrue();
        var schemas = SampleDocuments.RequireOpenApi(result)["components"]!["schemas"]!.AsObject();
        await Assert.That(schemas.Count).IsEqualTo(1);
        await Assert.That(schemas.ContainsKey("Item")).IsTrue();
    }

    [Test]
    public async Task DifferentSchemas_SameName_IsError()
    {
        var a = SampleDocuments.OpenApi(
            "orders",
            "/a",
            schemaName: "Item",
            schemaBody: """{"type":"object","properties":{"id":{"type":"string"}}}"""
        );
        var b = SampleDocuments.OpenApi(
            "billing",
            "/b",
            schemaName: "Item",
            schemaBody: """{"type":"object","properties":{"id":{"type":"integer"}}}"""
        );
        var result = new MergeEngine(SampleDocuments.Options()).Merge([a, b]);
        await Assert.That(result.Succeeded).IsFalse();
        var diagnostic = result.Report.Diagnostics.Single(static d =>
            d.Code == OemCodes.ComponentConflict
        );
        await Assert
            .That(diagnostic.SourceA is not null || diagnostic.SourceB is not null)
            .IsTrue();
        await Assert.That(diagnostic.Diff).IsNotNull();
        await Assert.That(diagnostic.Location).Contains("/components/schemas/Item");
    }

    [Test]
    public async Task SchemaConflict_PrefixPolicy_RewritesRefs()
    {
        var a = SampleDocuments.OpenApi(
            "orders",
            "/a",
            schemaName: "Item",
            schemaBody: """{"type":"object","properties":{"id":{"type":"string"}}}""",
            order: 0
        );
        var b = SampleDocuments.OpenApi(
            "billing",
            "/b",
            schemaName: "Item",
            schemaBody: """{"type":"object","properties":{"id":{"type":"integer"}}}""",
            order: 1
        );
        var result = new MergeEngine(
            new MergeOptions
            {
                Title = "Platform API",
                Version = "1.0.0",
                OnSchemaConflict = SchemaConflictPolicy.Prefix,
            }
        ).Merge([a, b]);
        await Assert.That(result.Succeeded).IsTrue();
        var json = System.Text.Encoding.UTF8.GetString(result.WriteOpenApiUtf8());
        await Assert.That(json).Contains("BillingItem");
        await Assert.That(json).Contains("#/components/schemas/BillingItem");
    }

    [Test]
    public async Task SecuritySchemeConflict_IsError()
    {
        var a = SampleDocuments.FromJson(
            "orders",
            DocumentKindNames.OpenApi,
            """
            {"openapi":"3.2.0","info":{"title":"a","version":"1"},"paths":{"/a":{"get":{"responses":{"200":{"description":"ok"}}}}},"components":{"securitySchemes":{"bearer":{"type":"http","scheme":"bearer"}}}}
            """
        );
        var b = SampleDocuments.FromJson(
            "billing",
            DocumentKindNames.OpenApi,
            """
            {"openapi":"3.2.0","info":{"title":"b","version":"1"},"paths":{"/b":{"get":{"responses":{"200":{"description":"ok"}}}}},"components":{"securitySchemes":{"bearer":{"type":"apiKey","in":"header","name":"X-Key"}}}}
            """
        );
        var result = new MergeEngine(SampleDocuments.Options()).Merge([a, b]);
        await Assert.That(result.Succeeded).IsFalse();
        await Assert
            .That(
                result.Report.Diagnostics.Any(static d => d.Code == OemCodes.SecuritySchemeConflict)
            )
            .IsTrue();
    }

    [Test]
    public async Task OperationIdConflict_IsError_AndPrefixPolicyQualifies()
    {
        var a = SampleDocuments.OpenApi("orders", "/a", operationId: "Get");
        var b = SampleDocuments.OpenApi("billing", "/b", operationId: "Get");
        var error = new MergeEngine(SampleDocuments.Options()).Merge([a, b]);
        await Assert.That(error.Succeeded).IsFalse();
        await Assert
            .That(error.Report.Diagnostics.Any(static d => d.Code == OemCodes.OperationIdConflict))
            .IsTrue();

        var prefixed = new MergeEngine(
            new MergeOptions
            {
                Title = "Platform API",
                Version = "1.0.0",
                OnOperationIdConflict = OperationIdConflictPolicy.Prefix,
            }
        ).Merge([a, b]);
        await Assert.That(prefixed.Succeeded).IsTrue();
        var json = System.Text.Encoding.UTF8.GetString(prefixed.WriteOpenApiUtf8());
        await Assert.That(json).Contains("orders_Get");
        await Assert.That(json).Contains("billing_Get");
    }

    [Test]
    public async Task ExternalRef_IsRefused()
    {
        var input = SampleDocuments.FromJson(
            "orders",
            DocumentKindNames.OpenApi,
            """
            {"openapi":"3.2.0","info":{"title":"a","version":"1"},"paths":{"/a":{"get":{"responses":{"200":{"description":"ok","content":{"application/json":{"schema":{"$ref":"https://example.test/schema.json"}}}}}}}}}
            """
        );
        var result = new MergeEngine(SampleDocuments.Options()).Merge([input]);
        await Assert.That(result.Succeeded).IsFalse();
        await Assert
            .That(result.Report.Diagnostics.Any(static d => d.Code == OemCodes.ExternalRef))
            .IsTrue();
    }

    [Test]
    public async Task NonComponentInternalRef_IsOem1007()
    {
        var input = SampleDocuments.FromJson(
            "orders",
            DocumentKindNames.OpenApi,
            """
            {"openapi":"3.2.0","info":{"title":"a","version":"1"},"paths":{"/a":{"get":{"responses":{"200":{"description":"ok","content":{"application/json":{"schema":{"$ref":"#/paths/~1a"}}}}}}}}}}
            """
        );
        var result = new MergeEngine(SampleDocuments.Options()).Merge([input]);
        await Assert.That(result.Succeeded).IsFalse();
        await Assert
            .That(result.Report.Diagnostics.Any(static d => d.Code == OemCodes.ExternalRef))
            .IsTrue();
    }

    [Test]
    public async Task ExternalDiscriminatorMapping_IsOem1007()
    {
        var input = SampleDocuments.FromJson(
            "orders",
            DocumentKindNames.OpenApi,
            """
            {"openapi":"3.2.0","info":{"title":"a","version":"1"},"paths":{"/a":{"get":{"responses":{"200":{"description":"ok","content":{"application/json":{"schema":{"$ref":"#/components/schemas/Item"}}}}}}}},"components":{"schemas":{"Item":{"type":"object","discriminator":{"propertyName":"kind","mapping":{"x":"https://evil.test/item"}}}}}}
            """
        );
        var result = new MergeEngine(SampleDocuments.Options()).Merge([input]);
        await Assert.That(result.Succeeded).IsFalse();
        await Assert
            .That(result.Report.Diagnostics.Any(static d => d.Code == OemCodes.ExternalRef))
            .IsTrue();
    }
}
