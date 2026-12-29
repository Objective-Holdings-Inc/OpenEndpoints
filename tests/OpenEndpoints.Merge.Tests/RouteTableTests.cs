// Copyright (c) 2026 Objective Holdings Inc.
// SPDX-License-Identifier: LicenseRef-Objective-Holdings-SAL-1.0
// Source-available, not open source. Use is subject to LICENSE.md in the repository root.
using System.Text;
using OpenEndpoints.Merge;
using OpenEndpoints.Merge.Diagnostics;
using OpenEndpoints.Merge.Documents;
using OpenEndpoints.Merge.Tests.Fixtures;
using TUnit.Assertions;
using TUnit.Core;

namespace OpenEndpoints.Merge.Tests;

public sealed class RouteTableTests
{
    [Test]
    public async Task RouteTableIsReadableWithoutProxyTypes()
    {
        var openApi = SampleDocuments.OpenApi("orders", "/items");
        var catalog = SampleDocuments.Catalog("notes", "Note", mount: "notes/.well-known/ot");
        var result = new MergeEngine(SampleDocuments.Options()).Merge([openApi, catalog]);
        await Assert.That(result.Succeeded).IsTrue();
        var json = Encoding.UTF8.GetString(result.WriteRouteTableUtf8());
        await Assert.That(json).Contains("\"version\": 1");
        await Assert.That(json).Contains("\"shape\": \"rest\"");
        await Assert.That(json).Contains("webtransport");
        await Assert.That(json).Contains("websocket");
        await Assert.That(json.Contains("Yarp", StringComparison.OrdinalIgnoreCase)).IsFalse();
        await Assert
            .That(json.Contains("ReverseProxy", StringComparison.OrdinalIgnoreCase))
            .IsFalse();
        await Assert
            .That(
                typeof(MergeEngine)
                    .Assembly.GetReferencedAssemblies()
                    .Any(static r =>
                        (r.Name ?? "").Contains("Yarp", StringComparison.OrdinalIgnoreCase)
                    )
            )
            .IsFalse();
    }

    [Test]
    public async Task WebsocketMount_UsesGet_And_WebTransportMount_UsesConnect()
    {
        var catalog = SampleDocuments.Catalog("notes", "Note", mount: "notes/.well-known/ot");
        var result = new MergeEngine(SampleDocuments.Options()).Merge([catalog]);
        await Assert.That(result.Succeeded).IsTrue();
        var webtransport = result.RouteTable!.Routes.Single(static r => r.Shape == "webtransport");
        var websocket = result.RouteTable.Routes.Single(static r => r.Shape == "websocket");
        await Assert.That(webtransport.Methods).IsEquivalentTo(["CONNECT"]);
        await Assert.That(websocket.Methods).IsEquivalentTo(["GET"]);
        await Assert.That(webtransport.Path).IsEqualTo("/notes/.well-known/ot");
        await Assert.That(websocket.Path).IsEqualTo("/notes/.well-known/ot-ws");
    }

    [Test]
    public async Task EmptyXRoles_IsDenyAll_InTheRouteTable()
    {
        var input = SampleDocuments.FromJson(
            "orders",
            DocumentKindNames.OpenApi,
            """
            {"openapi":"3.2.0","info":{"title":"a","version":"1"},"paths":{"/a":{"get":{"operationId":"A","x-roles":[],"security":[{"bearer":[]}],"responses":{"200":{"description":"ok"}}}}},"components":{"securitySchemes":{"bearer":{"type":"http","scheme":"bearer"}}}}
            """
        );
        var result = new MergeEngine(SampleDocuments.Options()).Merge([input]);
        await Assert.That(result.Succeeded).IsTrue();
        var route = result.RouteTable!.Routes.Single();
        await Assert.That(route.Roles).IsNotNull();
        await Assert.That(route.Roles!.Count).IsEqualTo(0);
        var json = Encoding.UTF8.GetString(result.WriteRouteTableUtf8());
        await Assert.That(json).Contains("\"roles\": []");
    }

    [Test]
    public async Task OmittedXRoles_OmitsRoles_AsAnonymous()
    {
        var input = SampleDocuments.OpenApi("orders", "/items");
        var result = new MergeEngine(SampleDocuments.Options()).Merge([input]);
        await Assert.That(result.Succeeded).IsTrue();
        var route = result.RouteTable!.Routes.Single();
        await Assert.That(route.Roles).IsNull();
        var json = Encoding.UTF8.GetString(result.WriteRouteTableUtf8());
        await Assert.That(json.Contains("\"roles\"", StringComparison.Ordinal)).IsFalse();
    }

    [Test]
    public async Task NullXRoles_OmitsRoles_AsAnonymous()
    {
        var input = SampleDocuments.FromJson(
            "orders",
            DocumentKindNames.OpenApi,
            """
            {"openapi":"3.2.0","info":{"title":"a","version":"1"},"paths":{"/a":{"get":{"operationId":"A","x-roles":null,"security":[{"bearer":[]}],"responses":{"200":{"description":"ok"}}}}},"components":{"securitySchemes":{"bearer":{"type":"http","scheme":"bearer"}}}}
            """
        );
        var result = new MergeEngine(SampleDocuments.Options()).Merge([input]);
        await Assert.That(result.Succeeded).IsTrue();
        var route = result.RouteTable!.Routes.Single();
        await Assert.That(route.Roles).IsNull();
        var json = Encoding.UTF8.GetString(result.WriteRouteTableUtf8());
        await Assert.That(json.Contains("\"roles\"", StringComparison.Ordinal)).IsFalse();
    }

    [Test]
    public async Task NonEmptyXRoles_AreCopiedToTheRouteTable()
    {
        var input = SampleDocuments.FromJson(
            "orders",
            DocumentKindNames.OpenApi,
            """
            {"openapi":"3.2.0","info":{"title":"a","version":"1"},"paths":{"/a":{"get":{"operationId":"A","x-roles":["User"],"security":[{"bearer":[]}],"responses":{"200":{"description":"ok"}}}}},"components":{"securitySchemes":{"bearer":{"type":"http","scheme":"bearer"}}}}
            """
        );
        var result = new MergeEngine(SampleDocuments.Options()).Merge([input]);
        await Assert.That(result.Succeeded).IsTrue();
        var route = result.RouteTable!.Routes.Single();
        await Assert.That(route.Roles).IsEquivalentTo(["User"]);
    }

    [Test]
    public async Task DenyAllXRoles_WinsOverAnyOf_OnTheSamePathItem()
    {
        var input = SampleDocuments.FromJson(
            "orders",
            DocumentKindNames.OpenApi,
            """
            {"openapi":"3.2.0","info":{"title":"a","version":"1"},"paths":{"/a":{"get":{"operationId":"A","x-roles":[],"responses":{"200":{"description":"ok"}}},"post":{"operationId":"B","x-roles":["User"],"responses":{"200":{"description":"ok"}}}}}}
            """
        );
        var result = new MergeEngine(SampleDocuments.Options()).Merge([input]);
        await Assert.That(result.Succeeded).IsTrue();
        var route = result.RouteTable!.Routes.Single();
        await Assert.That(route.Methods).IsEquivalentTo(["GET", "POST"]);
        await Assert.That(route.Roles).IsNotNull();
        await Assert.That(route.Roles!.Count).IsEqualTo(0);
        var json = Encoding.UTF8.GetString(result.WriteRouteTableUtf8());
        await Assert.That(json).Contains("\"roles\": []");
    }

    [Test]
    [Arguments("\"User\"")]
    [Arguments("{}")]
    [Arguments("[1]")]
    public async Task InvalidXRoles_IsRefused(string xRolesJson)
    {
        var document =
            """{"openapi":"3.2.0","info":{"title":"a","version":"1"},"paths":{"/a":{"get":{"operationId":"A","x-roles":"""
            + xRolesJson
            + ""","security":[{"bearer":[]}],"responses":{"200":{"description":"ok"}}}}},"components":{"securitySchemes":{"bearer":{"type":"http","scheme":"bearer"}}}}""";
        var input = SampleDocuments.FromJson("orders", DocumentKindNames.OpenApi, document);
        var result = new MergeEngine(SampleDocuments.Options()).Merge([input]);
        await Assert.That(result.Succeeded).IsFalse();
        var refusal = result.Report.Diagnostics.Single(static d => d.Code == OemCodes.InvalidJson);
        await Assert.That(refusal.Location).IsEqualTo("/paths/~1orders~1a/get/x-roles");
    }
}
