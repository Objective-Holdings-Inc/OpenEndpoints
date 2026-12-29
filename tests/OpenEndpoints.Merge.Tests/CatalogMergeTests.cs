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
    public async Task UnifiedRoles_ArePartOfTheServiceSignature()
    {
        var anonymous = SampleDocuments.FromJson(
            "orders",
            DocumentKindNames.OpenTransport,
            Hub(""" ,"security":{"roles":null}""")
        );
        var same = SampleDocuments.FromJson(
            "billing",
            DocumentKindNames.OpenTransport,
            Hub(""" ,"security":{"roles":null}""")
        );
        var denyAll = SampleDocuments.FromJson(
            "notes",
            DocumentKindNames.OpenTransport,
            Hub(""" ,"security":{"roles":[]}""")
        );
        var gated = SampleDocuments.FromJson(
            "mail",
            DocumentKindNames.OpenTransport,
            Hub(""" ,"security":{"roles":["User"]}""")
        );
        var engine = new MergeEngine(SampleDocuments.Options());

        var agreeing = engine.Merge([anonymous, same]);
        await Assert.That(agreeing.Succeeded).IsTrue();
        await Assert
            .That(
                agreeing.Catalog!["services"]![0]!["hubs"]![0]!["operations"]![0]![
                    "security"
                ]!.ToJsonString()
            )
            .IsEqualTo("""{"roles":null}""");

        var empty = engine.Merge([denyAll]);
        await Assert.That(empty.Succeeded).IsTrue();
        await Assert
            .That(
                empty.Catalog!["services"]![0]!["hubs"]![0]!["operations"]![0]![
                    "security"
                ]!.ToJsonString()
            )
            .IsEqualTo("""{"roles":[]}""");

        var anyOf = engine.Merge([gated]);
        await Assert.That(anyOf.Succeeded).IsTrue();
        await Assert
            .That(
                anyOf.Catalog!["services"]![0]!["hubs"]![0]!["operations"]![0]![
                    "security"
                ]!.ToJsonString()
            )
            .IsEqualTo("""{"roles":["User"]}""");

        var nullVsEmpty = engine.Merge([anonymous, denyAll]);
        await Assert.That(nullVsEmpty.Succeeded).IsFalse();
        await Assert
            .That(
                nullVsEmpty.Report.Diagnostics.Any(static d =>
                    d.Code == OemCodes.CatalogServiceConflict
                )
            )
            .IsTrue();

        var nullVsGated = engine.Merge([anonymous, gated]);
        await Assert.That(nullVsGated.Succeeded).IsFalse();
        await Assert
            .That(
                nullVsGated.Report.Diagnostics.Any(static d =>
                    d.Code == OemCodes.CatalogServiceConflict
                )
            )
            .IsTrue();

        var emptyVsGated = engine.Merge([denyAll, gated]);
        await Assert.That(emptyVsGated.Succeeded).IsFalse();
        await Assert
            .That(
                emptyVsGated.Report.Diagnostics.Any(static d =>
                    d.Code == OemCodes.CatalogServiceConflict
                )
            )
            .IsTrue();
    }

    [Test]
    public async Task ServiceHubAndOperationRoles_AreKept()
    {
        var input = SampleDocuments.FromJson(
            "chat",
            DocumentKindNames.OpenTransport,
            """
            {"format":"1.0","info":{"title":"x","version":"1.0"},"types":[{"name":"Ack","entry":"object","members":[]}],"services":[{"id":"chat","pattern":"chat","mount":"chat/session","security":{"roles":["User"]},"hubs":[{"id":"room","pattern":"room","security":{"roles":[]},"operations":[{"name":"Hello","pattern":"hello","shape":"unary","method":"GET","transports":["rest","websocket","webtransport"],"parameters":[],"response":"Ack","problems":[],"security":{"roles":null}}]}],"operations":[]}]}
            """
        );
        var result = new MergeEngine(SampleDocuments.Options()).Merge([input]);
        await Assert.That(result.Succeeded).IsTrue();
        var service = result.Catalog!["services"]![0]!;
        await Assert.That(service["security"]!.ToJsonString()).IsEqualTo("""{"roles":["User"]}""");
        await Assert
            .That(service["hubs"]![0]!["security"]!.ToJsonString())
            .IsEqualTo("""{"roles":[]}""");
        await Assert
            .That(service["hubs"]![0]!["operations"]![0]!["security"]!.ToJsonString())
            .IsEqualTo("""{"roles":null}""");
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

    [Test]
    public async Task Format11_MergesSameNameInDifferentNamespaces_AndDedupsIdenticalQualifiedTypes()
    {
        var orders = SampleDocuments.FromJson(
            "orders",
            DocumentKindNames.OpenTransport,
            """
            {"format":"1.1","info":{"title":"o","version":"1.0"},"types":[{"namespace":"Contracts.Orders","name":"Item","entry":"object","members":[{"name":"id","type":"uuid","position":0}]},{"namespace":"Contracts.Shared","name":"Money","entry":"object","members":[{"name":"amount","type":"int64","position":0}]}],"services":[{"id":"orders","pattern":"orders","hubs":[],"operations":[]}]}
            """
        );
        var billing = SampleDocuments.FromJson(
            "billing",
            DocumentKindNames.OpenTransport,
            """
            {"format":"1.1","info":{"title":"b","version":"1.0"},"types":[{"namespace":"Contracts.Billing","name":"Item","entry":"object","members":[{"name":"code","type":"string","position":0}]},{"namespace":"Contracts.Shared","name":"Money","entry":"object","members":[{"name":"amount","type":"int64","position":0}]}],"services":[{"id":"billing","pattern":"billing","hubs":[],"operations":[]}]}
            """
        );

        var result = new MergeEngine(SampleDocuments.Options()).Merge([orders, billing]);

        await Assert.That(result.Succeeded).IsTrue();
        await Assert.That(result.Catalog!["format"]!.GetValue<string>()).IsEqualTo("1.1");
        var types = result.Catalog["types"]!.AsArray();
        await Assert.That(types.Count).IsEqualTo(3);
        var names = types
            .Select(static t =>
                t!["namespace"]!.GetValue<string>() + "." + t["name"]!.GetValue<string>()
            )
            .ToArray();
        await Assert
            .That(names)
            .IsEquivalentTo([
                "Contracts.Billing.Item",
                "Contracts.Orders.Item",
                "Contracts.Shared.Money",
            ]);
    }

    [Test]
    public async Task Format11_TypesOrderByNamespaceThenName_BeforeDottedChildNamespace()
    {
        var input = SampleDocuments.FromJson(
            "svc",
            DocumentKindNames.OpenTransport,
            """
            {"format":"1.1","info":{"title":"s","version":"1.0"},"types":[{"namespace":"A.B","name":"C","entry":"object","members":[]},{"namespace":"A","name":"Z","entry":"object","members":[]}],"services":[{"id":"svc","pattern":"svc","hubs":[],"operations":[]}]}
            """
        );

        var result = new MergeEngine(SampleDocuments.Options()).Merge([input]);

        await Assert.That(result.Succeeded).IsTrue();
        var types = result.Catalog!["types"]!.AsArray();
        await Assert.That(types[0]!["namespace"]!.GetValue<string>()).IsEqualTo("A");
        await Assert.That(types[0]!["name"]!.GetValue<string>()).IsEqualTo("Z");
        await Assert.That(types[1]!["namespace"]!.GetValue<string>()).IsEqualTo("A.B");
        await Assert.That(types[1]!["name"]!.GetValue<string>()).IsEqualTo("C");
    }

    [Test]
    public async Task Format11_SameQualifiedTypeWithDifferentShape_IsConflict()
    {
        var a = SampleDocuments.FromJson(
            "orders",
            DocumentKindNames.OpenTransport,
            """
            {"format":"1.1","info":{"title":"o","version":"1.0"},"types":[{"namespace":"Contracts.Shared","name":"Item","entry":"object","members":[{"name":"id","type":"uuid","position":0}]}],"services":[{"id":"orders","pattern":"orders","hubs":[],"operations":[]}]}
            """
        );
        var b = SampleDocuments.FromJson(
            "billing",
            DocumentKindNames.OpenTransport,
            """
            {"format":"1.1","info":{"title":"b","version":"1.0"},"types":[{"namespace":"Contracts.Shared","name":"Item","entry":"object","members":[{"name":"id","type":"int32","position":0}]}],"services":[{"id":"billing","pattern":"billing","hubs":[],"operations":[]}]}
            """
        );

        var result = new MergeEngine(SampleDocuments.Options()).Merge([a, b]);

        await Assert.That(result.Succeeded).IsFalse();
        await Assert
            .That(
                result.Report.Diagnostics.Any(static d =>
                    d.Code == OemCodes.CatalogTypeConflict && d.Location == "/1/types/0"
                )
            )
            .IsTrue();
    }

    [Test]
    public async Task Format11_NamespaceCaseCollisionAcrossFragments_IsError()
    {
        var a = SampleDocuments.FromJson(
            "orders",
            DocumentKindNames.OpenTransport,
            """
            {"format":"1.1","info":{"title":"o","version":"1.0"},"types":[{"namespace":"Contracts.Items","name":"One","entry":"object","members":[]}],"services":[{"id":"orders","pattern":"orders","hubs":[],"operations":[]}]}
            """
        );
        var b = SampleDocuments.FromJson(
            "billing",
            DocumentKindNames.OpenTransport,
            """
            {"format":"1.1","info":{"title":"b","version":"1.0"},"types":[{"namespace":"CONTRACTS.ITEMS","name":"Two","entry":"object","members":[]},{"namespace":"CONTRACTS.ITEMS","name":"Three","entry":"object","members":[]}],"services":[{"id":"billing","pattern":"billing","hubs":[],"operations":[]}]}
            """
        );

        var result = new MergeEngine(SampleDocuments.Options()).Merge([a, b]);

        await Assert.That(result.Succeeded).IsFalse();
        await Assert
            .That(
                result.Report.Diagnostics.Count(static d =>
                    d.Code == OemCodes.IdGrammar && d.Location == "/1/types/0/namespace"
                )
            )
            .IsEqualTo(1);
        await Assert
            .That(
                result.Report.Diagnostics.Any(static d =>
                    d.Code == OemCodes.IdGrammar && d.Location == "/1/types/1/namespace"
                )
            )
            .IsFalse();
        await Assert
            .That(
                result.Report.Diagnostics.Any(static d =>
                    d.Code == OemCodes.IdGrammar
                    && d.Location.EndsWith("/name", StringComparison.Ordinal)
                )
            )
            .IsFalse();
    }

    [Test]
    public async Task Format11_TypeNameCollidingWithNamespace_IsError()
    {
        var a = SampleDocuments.FromJson(
            "orders",
            DocumentKindNames.OpenTransport,
            """
            {"format":"1.1","info":{"title":"o","version":"1.0"},"types":[{"namespace":"Contracts","name":"Items","entry":"object","members":[]}],"services":[{"id":"orders","pattern":"orders","hubs":[],"operations":[]}]}
            """
        );
        var b = SampleDocuments.FromJson(
            "billing",
            DocumentKindNames.OpenTransport,
            """
            {"format":"1.1","info":{"title":"b","version":"1.0"},"types":[{"namespace":"Contracts.Items","name":"Row","entry":"object","members":[]}],"services":[{"id":"billing","pattern":"billing","hubs":[],"operations":[]}]}
            """
        );

        var result = new MergeEngine(SampleDocuments.Options()).Merge([a, b]);

        await Assert.That(result.Succeeded).IsFalse();
        await Assert
            .That(
                result.Report.Diagnostics.Any(static d =>
                    d.Code == OemCodes.IdGrammar && d.Location == "/0/types/0/name"
                )
            )
            .IsTrue();
    }

    [Test]
    public async Task Format11_MixedWithFormat10_IsFormatMismatchError()
    {
        var v10 = SampleDocuments.FromJson(
            "orders",
            DocumentKindNames.OpenTransport,
            """
            {"format":"1.0","info":{"title":"o","version":"1.0"},"types":[],"services":[{"id":"orders","pattern":"orders","hubs":[],"operations":[]}]}
            """
        );
        var v11 = SampleDocuments.FromJson(
            "billing",
            DocumentKindNames.OpenTransport,
            """
            {"format":"1.1","info":{"title":"b","version":"1.0"},"types":[],"services":[{"id":"billing","pattern":"billing","hubs":[],"operations":[]}]}
            """
        );

        var result = new MergeEngine(SampleDocuments.Options()).Merge([v10, v11]);

        await Assert.That(result.Succeeded).IsFalse();
        await Assert
            .That(
                result.Report.Diagnostics.Any(static d =>
                    d.Code == OemCodes.CatalogFormat && d.Location == "/1/format"
                )
            )
            .IsTrue();
    }

    [Test]
    public async Task Format11_EntityLinkerUsesQualifiedComponentSchemaName()
    {
        var openApi = SampleDocuments.FromJson(
            "orders-api",
            DocumentKindNames.OpenApi,
            """
            {
              "openapi": "3.2.0",
              "info": { "title": "Orders", "version": "1.0.0" },
              "paths": {},
              "components": {
                "schemas": {
                  "Contracts.Orders.Item": {
                    "type": "object",
                    "properties": {
                      "parent": { "$ref": "#/components/schemas/Contracts.Shared.Ref" }
                    }
                  },
                  "Contracts.Shared.Ref": {
                    "type": "object",
                    "properties": {
                      "id": { "type": "string", "format": "uuid" }
                    }
                  }
                }
              }
            }
            """
        );
        var catalog = SampleDocuments.FromJson(
            "orders",
            DocumentKindNames.OpenTransport,
            """
            {
              "format": "1.1",
              "info": { "title": "Orders", "version": "1.0" },
              "types": [
                {
                  "namespace": "Contracts.Orders",
                  "name": "Item",
                  "entry": "object",
                  "members": [{ "name": "parent", "type": "Contracts.Shared.Ref", "position": 0 }]
                },
                {
                  "namespace": "Contracts.Shared",
                  "name": "Ref",
                  "entry": "object",
                  "members": [{ "name": "id", "type": "uuid", "position": 0 }]
                }
              ],
              "services": [{ "id": "orders", "pattern": "orders", "hubs": [], "operations": [] }]
            }
            """
        );

        var result = new MergeEngine(SampleDocuments.Options()).Merge([openApi, catalog]);

        await Assert.That(result.Succeeded).IsTrue();
        await Assert
            .That(result.Report.EntityLinks.Select(static l => l.Name).ToArray())
            .IsEquivalentTo(["Contracts.Orders.Item", "Contracts.Shared.Ref"]);
        await Assert
            .That(result.Report.EntityLinks.Select(static l => l.OpenApiPointer).ToArray())
            .IsEquivalentTo([
                "#/components/schemas/Contracts.Orders.Item",
                "#/components/schemas/Contracts.Shared.Ref",
            ]);
    }

    [Test]
    public async Task Format11_TypeParameterShadowingTypeFromAnotherFragment_IsError()
    {
        var a = SampleDocuments.FromJson(
            "orders",
            DocumentKindNames.OpenTransport,
            """
            {"format":"1.1","info":{"title":"o","version":"1.0"},"types":[{"namespace":"Contracts.Orders","name":"Item","entry":"object","members":[]}],"services":[{"id":"orders","pattern":"orders","hubs":[],"operations":[]}]}
            """
        );
        var b = SampleDocuments.FromJson(
            "billing",
            DocumentKindNames.OpenTransport,
            """
            {"format":"1.1","info":{"title":"b","version":"1.0"},"types":[{"namespace":"Contracts.Billing","name":"Box","entry":"object","parameters":["Item"],"members":[{"name":"value","type":"Item","position":0}]}],"services":[{"id":"billing","pattern":"billing","hubs":[],"operations":[]}]}
            """
        );

        var result = new MergeEngine(SampleDocuments.Options()).Merge([a, b]);

        await Assert.That(result.Succeeded).IsFalse();
        await Assert
            .That(
                result.Report.Diagnostics.Any(static d =>
                    d.Code == OemCodes.IdGrammar && d.Location == "/1/types/0/parameters"
                )
            )
            .IsTrue();
    }

    [Test]
    public async Task Format11_SharedTypeShadowingParameterIsJudgedAtFirstFragmentOnly()
    {
        var box = """
            {"format":"1.1","info":{"title":"b","version":"1.0"},"types":[{"namespace":"Contracts.Shared","name":"Box","entry":"object","parameters":["Item"],"members":[{"name":"value","type":"Item","position":0}]}],"services":[]}
            """;
        var f0 = SampleDocuments.FromJson("svc0", DocumentKindNames.OpenTransport, box);
        var f1 = SampleDocuments.FromJson("svc1", DocumentKindNames.OpenTransport, box);
        var f2 = SampleDocuments.FromJson(
            "svc2",
            DocumentKindNames.OpenTransport,
            """
            {"format":"1.1","info":{"title":"c","version":"1.0"},"types":[{"namespace":"Contracts.Orders","name":"Item","entry":"object","members":[]}],"services":[{"id":"orders","pattern":"orders","hubs":[],"operations":[]}]}
            """
        );

        var result = new MergeEngine(SampleDocuments.Options()).Merge([f0, f1, f2]);

        await Assert.That(result.Succeeded).IsFalse();
        await Assert
            .That(
                result.Report.Diagnostics.Count(static d =>
                    d.Code == OemCodes.IdGrammar && d.Location == "/0/types/0/parameters"
                )
            )
            .IsEqualTo(1);
        await Assert
            .That(
                result.Report.Diagnostics.Any(static d =>
                    d.Code == OemCodes.IdGrammar && d.Location == "/1/types/0/parameters"
                )
            )
            .IsFalse();
    }

    [Test]
    [Arguments("contracts.Items")]
    [Arguments("uuid.Foo")]
    public async Task Format11_QualifiedTypeExpressionWithLowercaseLeadingSegment_IsRefused(
        string typeExpr
    )
    {
        var openApi = SampleDocuments.FromJson(
            "orders-api",
            DocumentKindNames.OpenApi,
            """
            {
              "openapi": "3.2.0",
              "info": { "title": "Orders", "version": "1.0.0" },
              "paths": {},
              "components": {
                "schemas": {
                  "Contracts.Orders.Item": {
                    "type": "object",
                    "properties": { "bad": { "type": "string" } }
                  }
                }
              }
            }
            """
        );
        var catalog = SampleDocuments.FromJson(
            "orders",
            DocumentKindNames.OpenTransport,
            $$"""
            {
              "format": "1.1",
              "info": { "title": "Orders", "version": "1.0" },
              "types": [
                {
                  "namespace": "Contracts.Orders",
                  "name": "Item",
                  "entry": "object",
                  "members": [{ "name": "bad", "type": "{{typeExpr}}", "position": 0 }]
                }
              ],
              "services": [{ "id": "orders", "pattern": "orders", "hubs": [], "operations": [] }]
            }
            """
        );

        var result = new MergeEngine(SampleDocuments.Options()).Merge([openApi, catalog]);

        await Assert.That(result.Succeeded).IsFalse();
        await Assert
            .That(
                result.Report.Diagnostics.Any(static d =>
                    d.Code == OemCodes.InvalidCatalog
                    && d.Location.StartsWith("/types/0", StringComparison.Ordinal)
                )
            )
            .IsTrue();
    }

    // One catalog with the service "chat": the operation carries `securityMember` after its problems.
    private static string Hub(string securityMember) =>
        """
            {"format":"1.0","info":{"title":"x","version":"1.0"},"types":[{"name":"Ack","entry":"object","members":[]}],"services":[{"id":"chat","pattern":"chat","mount":"chat/session","hubs":[{"id":"room","pattern":"room","operations":[{"name":"Hello","pattern":"hello","shape":"unary","method":"GET","transports":["rest","websocket","webtransport"],"parameters":[],"response":"Ack","problems":[]SECURITY}]}],"operations":[]}]}
            """.Replace("SECURITY", securityMember, StringComparison.Ordinal);
}
