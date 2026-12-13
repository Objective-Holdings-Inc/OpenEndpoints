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
    public async Task AnonymousMarker_IsPartOfTheServiceSignature()
    {
        var marked = SampleDocuments.FromJson(
            "orders",
            DocumentKindNames.OpenTransport,
            Hub(""","security":{"anonymous":true}""")
        );
        var same = SampleDocuments.FromJson(
            "billing",
            DocumentKindNames.OpenTransport,
            Hub(""","security":{"anonymous":true}""")
        );
        var unmarked = SampleDocuments.FromJson("notes", DocumentKindNames.OpenTransport, Hub(""));
        var engine = new MergeEngine(SampleDocuments.Options());

        var agreeing = engine.Merge([marked, same]);
        await Assert.That(agreeing.Succeeded).IsTrue();
        await Assert
            .That(
                agreeing.Catalog!["services"]![0]!["hubs"]![0]!["operations"]![0]![
                    "security"
                ]!.ToJsonString()
            )
            .IsEqualTo("""{"anonymous":true}""");

        var differing = engine.Merge([marked, unmarked]);
        await Assert.That(differing.Succeeded).IsFalse();
        await Assert
            .That(
                differing.Report.Diagnostics.Any(static d =>
                    d.Code == OemCodes.CatalogServiceConflict
                )
            )
            .IsTrue();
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

    [Test]
    public async Task PrecursorDialectCatalog_IsRefused()
    {
        var input = SampleDocuments.FromJson(
            "precursor",
            DocumentKindNames.OpenTransport,
            PrecursorCatalog.Json
        );
        var result = new MergeEngine(SampleDocuments.Options()).Merge([input]);
        await Assert.That(result.Succeeded).IsFalse();
        await Assert.That(result.Catalog).IsNull();
        var refusal = result.Report.Diagnostics.Single(static d =>
            d.Code == OemCodes.CatalogFormat
        );
        await Assert.That(refusal.Location).IsEqualTo("/format");
    }

    // One catalog with the service "chat": the operation carries `securityMember` after its problems.
    private static string Hub(string securityMember) =>
        """
            {"format":"1.0","info":{"title":"x","version":"1.0"},"types":[{"name":"Ack","entry":"object","members":[]}],"services":[{"id":"chat","pattern":"chat","hubs":[{"id":"room","pattern":"room","operations":[{"name":"Hello","pattern":"hello","shape":"unary","method":"GET","transports":["rest","websocket","webtransport"],"parameters":[],"response":"Ack","problems":[]SECURITY}]}],"operations":[]}]}
            """.Replace("SECURITY", securityMember, StringComparison.Ordinal);
}
