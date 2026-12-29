// Copyright (c) 2026 Objective Holdings Inc.
// SPDX-License-Identifier: LicenseRef-Objective-Holdings-SAL-1.0
// Source-available, not open source. Use is subject to LICENSE.md in the repository root.
using OpenEndpoints.Merge;
using OpenEndpoints.Merge.Documents;
using OpenEndpoints.Merge.Tests.Fixtures;
using TUnit.Assertions;
using TUnit.Core;

namespace OpenEndpoints.Merge.Tests;

public sealed class SecurityAndTagsTests
{
    [Test]
    public async Task RootSecurity_IsPushedOntoOperations()
    {
        var input = SampleDocuments.FromJson(
            "orders",
            DocumentKindNames.OpenApi,
            """
            {"openapi":"3.2.0","info":{"title":"a","version":"1"},"security":[{"bearer":[]}],"paths":{"/a":{"get":{"operationId":"A","responses":{"200":{"description":"ok"}}}}},"components":{"securitySchemes":{"bearer":{"type":"http","scheme":"bearer"}}}}
            """
        );
        var result = new MergeEngine(SampleDocuments.Options()).Merge([input]);
        await Assert.That(result.Succeeded).IsTrue();
        var json = System.Text.Encoding.UTF8.GetString(result.WriteOpenApiUtf8());
        await Assert.That(json).Contains("\"bearer\"");
        await Assert.That(json.Contains("\n  \"security\":", StringComparison.Ordinal)).IsFalse();
        await Assert.That(json).Contains("/orders/a");
    }

    [Test]
    public async Task RootSecurity_KeepsTheEmptyRequirementOfAnAnonymousOperation()
    {
        var input = SampleDocuments.FromJson(
            "orders",
            DocumentKindNames.OpenApi,
            """
            {"openapi":"3.2.0","info":{"title":"a","version":"1"},"security":[{"bearer":[]}],"paths":{"/a":{"get":{"operationId":"A","security":[],"responses":{"200":{"description":"ok"}}}},"/b":{"get":{"operationId":"B","responses":{"200":{"description":"ok"}}}}},"components":{"securitySchemes":{"bearer":{"type":"http","scheme":"bearer"}}}}
            """
        );
        var result = new MergeEngine(SampleDocuments.Options()).Merge([input]);
        await Assert.That(result.Succeeded).IsTrue();
        var paths = SampleDocuments.RequireOpenApi(result)["paths"]!.AsObject();
        await Assert.That(paths["/orders/a"]!["get"]!["security"]!.ToJsonString()).IsEqualTo("[]");
        await Assert
            .That(paths["/orders/b"]!["get"]!["security"]!.ToJsonString())
            .IsEqualTo("""[{"bearer":[]}]""");
    }

    [Test]
    public async Task GroupByService_AddsParentTags()
    {
        var result = new MergeEngine(SampleDocuments.Options()).Merge([
            SampleDocuments.OpenApi("orders", "/items"),
            SampleDocuments.OpenApi("billing", "/invoices"),
        ]);
        await Assert.That(result.Succeeded).IsTrue();
        var tags = SampleDocuments.RequireOpenApi(result)["tags"]!.AsArray();
        var names = tags.Select(static t => t!["name"]!.GetValue<string>()).ToArray();
        await Assert.That(names.Contains("orders")).IsTrue();
        await Assert.That(names.Contains("billing")).IsTrue();
    }

    [Test]
    public async Task XOpenTransport_Passthrough_WhenIdentical()
    {
        var json = """
            {"openapi":"3.2.0","info":{"title":"a","version":"1"},"x-opentransport":{"format":"1.0"},"paths":{"/a":{"get":{"operationId":"A","responses":{"200":{"description":"ok"}}}}}}
            """;
        var a = SampleDocuments.FromJson("orders", DocumentKindNames.OpenApi, json);
        var b = SampleDocuments.FromJson(
            "billing",
            DocumentKindNames.OpenApi,
            json.Replace("/a", "/b", StringComparison.Ordinal)
                .Replace("\"A\"", "\"B\"", StringComparison.Ordinal)
        );
        var result = new MergeEngine(SampleDocuments.Options()).Merge([a, b]);
        await Assert.That(result.Succeeded).IsTrue();
        await Assert
            .That(SampleDocuments.RequireOpenApi(result).ContainsKey("x-opentransport"))
            .IsTrue();
    }
}
