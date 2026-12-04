using OpenEndpoints.Merge;
using OpenEndpoints.Merge.Diagnostics;
using OpenEndpoints.Merge.Tests.Fixtures;
using TUnit.Assertions;
using TUnit.Core;

namespace OpenEndpoints.Merge.Tests;

public sealed class CrossKindDedupeTests
{
    [Test]
    public async Task MatchingDto_IsLinkedOnce()
    {
        var openApi = SampleDocuments.OpenApi(
            "orders",
            "/items",
            schemaName: "Item",
            schemaBody: """{"type":"object","properties":{"id":{"type":"string","format":"uuid"}}}"""
        );
        var catalog = SampleDocuments.Catalog("orders", "Item");
        var result = new MergeEngine(SampleDocuments.Options()).Merge([openApi, catalog]);
        await Assert.That(result.Succeeded).IsTrue();
        await Assert.That(result.Report.EntityLinks.Count).IsEqualTo(1);
        await Assert.That(result.Report.EntityLinks[0].Name).IsEqualTo("Item");
        var json = System.Text.Encoding.UTF8.GetString(result.WriteOpenApiUtf8());
        await Assert.That(json).Contains("x-openendpoints-entities");
        await Assert.That(json).Contains("#/components/schemas/Item");
    }

    [Test]
    public async Task SameNameDifferentShape_IsConflict()
    {
        var openApi = SampleDocuments.OpenApi(
            "orders",
            "/items",
            schemaName: "Item",
            schemaBody: """{"type":"object","properties":{"id":{"type":"integer"}}}"""
        );
        var catalog = SampleDocuments.Catalog("orders", "Item", memberType: "uuid");
        var result = new MergeEngine(SampleDocuments.Options()).Merge([openApi, catalog]);
        await Assert.That(result.Succeeded).IsFalse();
        await Assert
            .That(result.Report.Diagnostics.Any(static d => d.Code == OemCodes.EntityShapeConflict))
            .IsTrue();
    }

    [Test]
    public async Task ListStringAndIntegerArray_IsConflict()
    {
        var openApi = SampleDocuments.OpenApi(
            "orders",
            "/items",
            schemaName: "Item",
            schemaBody: """{"type":"object","properties":{"id":{"type":"array","items":{"type":"integer"}}}}"""
        );
        var catalog = SampleDocuments.Catalog("orders", "Item", memberType: "list<string>");
        var result = new MergeEngine(SampleDocuments.Options()).Merge([openApi, catalog]);
        await Assert.That(result.Succeeded).IsFalse();
        await Assert
            .That(result.Report.Diagnostics.Any(static d => d.Code == OemCodes.EntityShapeConflict))
            .IsTrue();
    }
}
