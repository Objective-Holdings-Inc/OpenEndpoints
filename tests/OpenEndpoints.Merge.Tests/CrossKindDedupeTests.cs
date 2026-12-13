// Copyright (c) 2026 Objective Holdings Inc.
// SPDX-License-Identifier: LicenseRef-Objective-Holdings-SAL-1.0
// Source-available, not open source. Use is subject to LICENSE.md in the repository root.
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

    // An OpenAPI 3.1 and 3.2 nullable property is written `"type": ["string","null"]`.
    [Test]
    public async Task A_nullable_type_array_property_is_linked_to_a_nullable_member()
    {
        var openApi = SampleDocuments.OpenApi(
            "orders",
            "/items",
            schemaName: "Item",
            schemaBody: """{"type":"object","properties":{"id":{"type":["string","null"]}}}"""
        );
        var catalog = SampleDocuments.Catalog("orders", "Item", memberType: "nullable<string>");

        var result = new MergeEngine(SampleDocuments.Options()).Merge([openApi, catalog]);

        await Assert.That(result.Succeeded).IsTrue();
        await Assert.That(result.Report.EntityLinks.Count).IsEqualTo(1);
    }

    // A schema with no properties and an array `type` is a nullable alias, compared as one: a
    // conflict with the catalog type, not an exception.
    [Test]
    public async Task A_nullable_alias_schema_is_a_conflict_and_not_an_exception()
    {
        var openApi = SampleDocuments.OpenApi(
            "orders",
            "/items",
            schemaName: "Item",
            schemaBody: """{"type":["string","null"]}"""
        );
        var catalog = SampleDocuments.Catalog("orders", "Item");

        var result = new MergeEngine(SampleDocuments.Options()).Merge([openApi, catalog]);

        await Assert
            .That(result.Report.Diagnostics.Any(static d => d.Code == OemCodes.EntityShapeConflict))
            .IsTrue();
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
