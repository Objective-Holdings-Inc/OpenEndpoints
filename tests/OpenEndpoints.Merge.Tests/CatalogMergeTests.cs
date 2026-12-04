using OpenEndpoints.Merge;
using OpenEndpoints.Merge.Diagnostics;
using OpenEndpoints.Merge.Documents;
using OpenEndpoints.Merge.Tests.Fixtures;
using TUnit.Assertions;
using TUnit.Core;

namespace OpenEndpoints.Merge.Tests;

public sealed class CatalogMergeTests
{
    [Test]
    public async Task TypesDedupedByName_ServicesUnioned()
    {
        var a = SampleDocuments.Catalog("orders", "Item");
        var b = SampleDocuments.Catalog("notes", "Note");
        var result = new MergeEngine(SampleDocuments.Options()).Merge([a, b]);
        await Assert.That(result.Succeeded).IsTrue();
        await Assert.That(result.Catalog).IsNotNull();
        var types = result.Catalog!["types"]!.AsArray();
        var services = result.Catalog["services"]!.AsArray();
        await Assert.That(types.Count).IsEqualTo(2);
        await Assert.That(services.Count).IsEqualTo(2);
    }

    [Test]
    public async Task TypeShapeConflict_IsError()
    {
        var a = SampleDocuments.Catalog("orders", "Item", memberType: "uuid");
        var b = SampleDocuments.Catalog("billing", "Item", memberType: "int32");
        var result = new MergeEngine(SampleDocuments.Options()).Merge([a, b]);
        await Assert.That(result.Succeeded).IsFalse();
        await Assert
            .That(result.Report.Diagnostics.Any(static d => d.Code == OemCodes.CatalogTypeConflict))
            .IsTrue();
    }

    [Test]
    public async Task BadServiceId_IsIdGrammarError()
    {
        var input = SampleDocuments.FromJson(
            "bad",
            DocumentKindNames.OpenTransport,
            """
            {"format":"1.0","info":{"title":"x","version":"1.0"},"types":[],"services":[{"id":"Bad_Id","hubs":[],"operations":[]}]}
            """
        );
        var result = new MergeEngine(SampleDocuments.Options()).Merge([input]);
        await Assert.That(result.Succeeded).IsFalse();
        await Assert
            .That(result.Report.Diagnostics.Any(static d => d.Code == OemCodes.IdGrammar))
            .IsTrue();
    }

    [Test]
    public async Task CatalogFormatBelow1_IsRefused()
    {
        var input = SampleDocuments.FromJson(
            "legacy",
            DocumentKindNames.OpenTransport,
            """{"format":"0.9","info":{"title":"x","version":"1.0"},"types":[],"services":[]}"""
        );
        var result = new MergeEngine(SampleDocuments.Options()).Merge([input]);
        await Assert.That(result.Succeeded).IsFalse();
        await Assert
            .That(result.Report.Diagnostics.Any(static d => d.Code == OemCodes.CatalogFormat))
            .IsTrue();
    }
}
