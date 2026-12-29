// Copyright (c) 2026 Objective Holdings Inc.
// SPDX-License-Identifier: LicenseRef-Objective-Holdings-SAL-1.0
// Source-available, not open source. Use is subject to LICENSE.md in the repository root.
using System.Text.Json.Nodes;
using OpenEndpoints.Merge;
using OpenEndpoints.Merge.CrossKind;
using OpenEndpoints.Merge.Diagnostics;
using OpenEndpoints.Merge.Documents;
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

    // A schema whose name equals a catalog type is read for its shape before the OpenAPI validator
    // runs: a 'type' or a 'format' that is not a string is a diagnostic, never an exception (#68).
    [Test]
    [Arguments("""{"type":5}""")]
    [Arguments("""{"type":null}""")]
    [Arguments("""{"type":"string","format":5}""")]
    [Arguments("""{"type":["string",1]}""")]
    [Arguments("""{"type":"object","properties":{"id":{"type":5}}}""")]
    [Arguments("""{"type":"object","properties":{"id":{"type":"string","format":5}}}""")]
    [Arguments("""{"type":"object","properties":{"id":{"type":["string",1]}}}""")]
    [Arguments("""{"type":"object","properties":{"id":{"type":"array","items":{"type":5}}}}""")]
    public async Task A_type_or_format_that_is_not_a_string_is_a_diagnostic_and_not_an_exception(
        string schemaBody
    )
    {
        var openApi = SampleDocuments.OpenApi(
            "orders",
            "/items",
            schemaName: "Item",
            schemaBody: schemaBody
        );
        var catalog = SampleDocuments.Catalog("orders", "Item");

        var result = new MergeEngine(SampleDocuments.Options()).Merge([openApi, catalog]);

        await Assert.That(result.Succeeded).IsFalse();
        var refusal = result.Report.Diagnostics.Single(static d => d.Code == OemCodes.InvalidJson);
        await Assert.That(refusal.Location).IsEqualTo("/components/schemas/Item");
    }

    [Test]
    public async Task A_type_that_is_not_a_string_in_a_referenced_schema_is_a_diagnostic()
    {
        var openApi = SampleDocuments.OpenApi(
            "orders",
            "/items",
            schemaName: "Item",
            extraComponents: """
            {
              "openapi": "3.2.0",
              "info": { "title": "orders", "version": "1.0.0" },
              "paths": {},
              "components": {
                "schemas": {
                  "Item": { "$ref": "#/components/schemas/Other" },
                  "Other": { "type": 5 }
                }
              }
            }
            """
        );
        var catalog = SampleDocuments.Catalog("orders", "Item");

        var result = new MergeEngine(SampleDocuments.Options()).Merge([openApi, catalog]);

        await Assert.That(result.Succeeded).IsFalse();
        await Assert
            .That(result.Report.Diagnostics.Any(static d => d.Code == OemCodes.InvalidJson))
            .IsTrue();
    }

    // OT-CAT-022 / #75: through MergeEngine the shared validator refuses a catalog member type
    // expression that nests more than 130 syntactic levels with OEM1120 at /types/0/members/0/type.
    [Test]
    public async Task A_catalog_member_type_over_130_syntactic_levels_is_refused_with_OEM1120()
    {
        var openApi = SampleDocuments.OpenApi(
            "orders",
            "/items",
            schemaName: "Item",
            schemaBody: """{"type":"object","properties":{"id":{"type":"integer"}}}"""
        );
        // 65 list< + 65 nullable< + int32 = 131 syntactic levels (one over the 130 limit).
        var overLimit =
            string.Concat(Enumerable.Repeat("nullable<list<", 65)) + "int32" + new string('>', 130);
        var catalog = SampleDocuments.Catalog("orders", "Item", memberType: overLimit);

        var result = new MergeEngine(SampleDocuments.Options()).Merge([openApi, catalog]);

        await Assert.That(result.Succeeded).IsFalse();
        var refusal = result.Report.Diagnostics.Single(static d =>
            d.Code == OemCodes.InvalidCatalog
        );
        await Assert.That(refusal.Location).IsEqualTo("/types/0/members/0/type");
        await Assert.That(result.Report.EntityLinks.Count).IsEqualTo(0);
    }

    // Direct guard test for EntityLinker.Link's own OEM1120 branch (when called directly without
    // the shared validator running first).
    [Test]
    public async Task EntityLinker_Link_refuses_invalid_catalog_member_type_with_OEM1120()
    {
        var openApi = System
            .Text.Json.Nodes.JsonNode.Parse(
                """
                {"openapi":"3.2.0","info":{"title":"Orders","version":"1.0.0"},"paths":{},"components":{"schemas":{"Item":{"type":"object","properties":{"id":{"type":"integer"}}}}}}
                """
            )!
            .AsObject();
        var overLimit =
            string.Concat(Enumerable.Repeat("nullable<list<", 65)) + "int32" + new string('>', 130);
        var catalog = System
            .Text.Json.Nodes.JsonNode.Parse(
                $$"""
                {"format":"1.0","info":{"title":"Orders","version":"1.0"},"types":[{"name":"Item","entry":"object","members":[{"name":"id","type":"{{overLimit}}","position":0}]}],"services":[]}
                """
            )!
            .AsObject();
        var diagnostics = new List<MergeDiagnostic>();

        var links = OpenEndpoints.Merge.CrossKind.EntityLinker.Link(openApi, catalog, diagnostics);

        await Assert.That(links.Count).IsEqualTo(0);
        var refusal = diagnostics.Single(static d => d.Code == OemCodes.InvalidCatalog);
        await Assert.That(refusal.Location).IsEqualTo("/types/0");
    }

    // Boundary of OT-CAT-022 on unclosed prefixes: 130 unclosed list< is refused by the guard.
    [Test]
    public async Task An_unclosed_130_level_catalog_member_type_is_refused_with_OEM1120()
    {
        var openApi = SampleDocuments.OpenApi(
            "orders",
            "/items",
            schemaName: "Item",
            schemaBody: """{"type":"object","properties":{"id":{"type":"integer"}}}"""
        );
        var unclosed130 = string.Concat(Enumerable.Repeat("list<", 130));
        var catalog = SampleDocuments.Catalog("orders", "Item", memberType: unclosed130);

        var result = new MergeEngine(SampleDocuments.Options()).Merge([openApi, catalog]);

        await Assert.That(result.Succeeded).IsFalse();
        var refusal = result.Report.Diagnostics.Single(static d =>
            d.Code == OemCodes.InvalidCatalog
        );
        await Assert.That(refusal.Location).IsEqualTo("/types/0/members/0/type");
        await Assert.That(result.Report.EntityLinks.Count).IsEqualTo(0);
    }

    // 130 syntactic levels (64 list< + 65 nullable< + int32) is the maximum valid expression and
    // is NOT refused by the depth guard.
    [Test]
    public async Task A_catalog_member_type_at_130_syntactic_levels_is_not_refused_as_too_deep()
    {
        var openApi = SampleDocuments.OpenApi(
            "orders",
            "/items",
            schemaName: "Item",
            schemaBody: """{"type":"object","properties":{"id":{"type":"integer"}}}"""
        );
        var atLimit =
            string.Concat(Enumerable.Repeat("nullable<list<", 64))
            + "nullable<int32>"
            + new string('>', 128);
        var catalog = SampleDocuments.Catalog("orders", "Item", memberType: atLimit);

        var result = new MergeEngine(SampleDocuments.Options()).Merge([openApi, catalog]);

        await Assert
            .That(result.Report.Diagnostics.Any(static d => d.Code == OemCodes.InvalidCatalog))
            .IsFalse();
        await Assert
            .That(result.Report.Diagnostics.Any(static d => d.Code == OemCodes.EntityShapeConflict))
            .IsTrue();
    }

    // Direct boundary checks on CatalogShape.MapCatalogType (OT-CAT-022 / #75):
    // 130 syntactic levels stay within the guard; 131 syntactic levels (list/nullable/map/generic/whitespace),
    // malformed unclosed brackets (including 129 or 130 unclosed), >4096 chars, control chars, and
    // 20,000 nested prefixes are refused without stack overflow.
    [Test]
    public async Task MapCatalogType_enforces_130_syntactic_level_guard_and_grammar_without_stack_overflow()
    {
        var atLimit =
            string.Concat(Enumerable.Repeat("nullable<list<", 64))
            + "nullable<int32>"
            + new string('>', 128);
        var mappedAtLimit = CatalogShape.MapCatalogType(atLimit, out var atLimitInvalid);
        await Assert.That(atLimitInvalid).IsFalse();
        await Assert
            .That(mappedAtLimit)
            .IsEqualTo(string.Concat(Enumerable.Repeat("null|array|", 64)) + "null|int32");

        var overLimit131 =
            string.Concat(Enumerable.Repeat("nullable<list<", 65)) + "int32" + new string('>', 130);
        _ = CatalogShape.MapCatalogType(overLimit131, out var overLimit131Invalid);
        await Assert.That(overLimit131Invalid).IsTrue();

        var nestedMap131 =
            string.Concat(Enumerable.Repeat("map<", 130)) + "int32" + new string('>', 130);
        _ = CatalogShape.MapCatalogType(nestedMap131, out var nestedMap131Invalid);
        await Assert.That(nestedMap131Invalid).IsTrue();

        var nestedGeneric131 =
            string.Concat(Enumerable.Repeat("G<int32,", 130)) + "int32" + new string('>', 130);
        _ = CatalogShape.MapCatalogType(nestedGeneric131, out var nestedGeneric131Invalid);
        await Assert.That(nestedGeneric131Invalid).IsTrue();

        var spaced131 =
            string.Concat(Enumerable.Repeat("list< ", 130)) + "int32" + new string('>', 130);
        _ = CatalogShape.MapCatalogType(spaced131, out var spaced131Invalid);
        await Assert.That(spaced131Invalid).IsTrue();

        _ = CatalogShape.MapCatalogType("list<int32", out var unclosedShortInvalid);
        await Assert.That(unclosedShortInvalid).IsTrue();

        var unclosed129 = string.Concat(Enumerable.Repeat("list<", 129));
        _ = CatalogShape.MapCatalogType(unclosed129, out var unclosed129Invalid);
        await Assert.That(unclosed129Invalid).IsTrue();

        var unclosed130 = string.Concat(Enumerable.Repeat("list<", 130));
        _ = CatalogShape.MapCatalogType(unclosed130, out var unclosed130Invalid);
        await Assert.That(unclosed130Invalid).IsTrue();

        var tooLong = "list<" + new string('a', 4096) + ">";
        _ = CatalogShape.MapCatalogType(tooLong, out var tooLongInvalid);
        await Assert.That(tooLongInvalid).IsTrue();

        _ = CatalogShape.MapCatalogType("list<int32\n>", out var controlInvalid);
        await Assert.That(controlInvalid).IsTrue();

        // R2 Should 4: list/nullable are unary; non-ASCII whitespace and tabs are rejected;
        // multi-arg map and generics remain allowed.
        _ = CatalogShape.MapCatalogType("list<int32,string>", out var multiListInvalid);
        await Assert.That(multiListInvalid).IsTrue();

        _ = CatalogShape.MapCatalogType("nullable<int32,string>", out var multiNullableInvalid);
        await Assert.That(multiNullableInvalid).IsTrue();

        _ = CatalogShape.MapCatalogType("list<\u00A0int32>", out var nbspInvalid);
        await Assert.That(nbspInvalid).IsTrue();

        _ = CatalogShape.MapCatalogType("list<\tint32>", out var tabInvalid);
        await Assert.That(tabInvalid).IsTrue();

        _ = CatalogShape.MapCatalogType("map<uuid,int32>", out var mapValidInvalid);
        await Assert.That(mapValidInvalid).IsFalse();

        _ = CatalogShape.MapCatalogType("G<int32,string>", out var genericValidInvalid);
        await Assert.That(genericValidInvalid).IsFalse();

        // R3 Should 2: strict OT-CAT-050 grammar (^[A-Za-z0-9<>,]+$, no spaces, no delimiters/Cf/surrogates).
        string[] strictInvalidCases =
        [
            "array|string",
            "null|int32",
            "list <int32>",
            "nullable <int32>",
            "foo bar",
            "list<int 32>",
            "list< int32>",
            "l i s t<int32,string>",
            "list<int32\u200B>",
            "list<\uFEFFint32>",
            "list<\u202Eint32>",
            "list<\uD800>",
        ];
        foreach (var bad in strictInvalidCases)
        {
            _ = CatalogShape.MapCatalogType(bad, out var badInvalid);
            await Assert.That(badInvalid).IsTrue().Because(bad);
        }

        var hostile =
            string.Concat(Enumerable.Repeat("list<", 20_000)) + "int32" + new string('>', 20_000);
        _ = CatalogShape.MapCatalogType(hostile, out var hostileInvalid);
        await Assert.That(hostileInvalid).IsTrue();
    }

    // Finding 9: nullable<list<int32>> vs list<nullable<int32>> must be distinct and match OpenAPI.
    [Test]
    public async Task Nullable_list_and_list_of_nullable_are_distinct_and_match_OpenAPI()
    {
        var openApiNullableList = SampleDocuments.OpenApi(
            "orders",
            "/items",
            schemaName: "Item",
            schemaBody: """{"type":"object","properties":{"id":{"type":["array","null"],"items":{"type":"integer"}}}}"""
        );
        var openApiListOfNullable = SampleDocuments.OpenApi(
            "orders",
            "/items",
            schemaName: "Item",
            schemaBody: """{"type":"object","properties":{"id":{"type":"array","items":{"type":["integer","null"]}}}}"""
        );
        var catalogNullableList = SampleDocuments.Catalog(
            "orders",
            "Item",
            memberType: "nullable<list<int32>>"
        );
        var catalogListOfNullable = SampleDocuments.Catalog(
            "orders",
            "Item",
            memberType: "list<nullable<int32>>"
        );

        var engine = new MergeEngine(SampleDocuments.Options());
        var nullableListMerged = engine.Merge([openApiNullableList, catalogNullableList]);
        await Assert.That(nullableListMerged.Succeeded).IsTrue();
        await Assert
            .That(SchemaFiles.OpenApi32().IsValid(nullableListMerged.WriteOpenApiUtf8()))
            .IsTrue();
        var listOfNullableMerged = engine.Merge([openApiListOfNullable, catalogListOfNullable]);
        await Assert.That(listOfNullableMerged.Succeeded).IsTrue();
        await Assert
            .That(SchemaFiles.OpenApi32().IsValid(listOfNullableMerged.WriteOpenApiUtf8()))
            .IsTrue();

        var mismatch = engine.Merge([openApiNullableList, catalogListOfNullable]);
        await Assert.That(mismatch.Succeeded).IsFalse();
        await Assert
            .That(
                mismatch.Report.Diagnostics.Any(static d => d.Code == OemCodes.EntityShapeConflict)
            )
            .IsTrue();

        // Single-entry type array without "null" must NOT match nullable<string>.
        var nonNullArrayType = SampleDocuments.OpenApi(
            "orders",
            "/items",
            schemaName: "Item",
            schemaBody: """{"type":"object","properties":{"id":{"type":["string"]}}}"""
        );
        var catalogNullableString = SampleDocuments.Catalog(
            "orders",
            "Item",
            memberType: "nullable<string>"
        );
        var nonNullMismatch = engine.Merge([nonNullArrayType, catalogNullableString]);
        await Assert.That(nonNullMismatch.Succeeded).IsFalse();
        await Assert
            .That(
                nonNullMismatch.Report.Diagnostics.Any(static d =>
                    d.Code == OemCodes.EntityShapeConflict
                )
            )
            .IsTrue();
    }

    // Finding 9 & R2 Nit 3: Non-string top-level type alongside properties and malformed top-level
    // array items must emit OEM1004.
    [Test]
    [Arguments("""{"type":5,"properties":{"id":{"type":"string"}}}""")]
    [Arguments("""{"type":"array","items":{"type":5}}""")]
    public async Task Top_level_non_string_type_with_properties_is_OEM1004(string schemaBody)
    {
        var openApi = SampleDocuments.OpenApi(
            "orders",
            "/items",
            schemaName: "Item",
            schemaBody: schemaBody
        );
        var catalog = SampleDocuments.Catalog("orders", "Item", memberType: "string");

        var result = new MergeEngine(SampleDocuments.Options()).Merge([openApi, catalog]);

        await Assert.That(result.Succeeded).IsFalse();
        await Assert
            .That(result.Report.Diagnostics.Any(static d => d.Code == OemCodes.InvalidJson))
            .IsTrue();
    }

    // Finding 6 & R2 Nit 4: EntityLinker escapes and bounds untrusted schema names in diagnostics;
    // control/bidi characters within the first 64 chars appear as \uXXXX escapes.
    [Test]
    public async Task EntityLinker_escapes_and_bounds_untrusted_schema_name()
    {
        var evilName = "Bad\n\u202e" + new string('X', 300);
        var openApiDoc = new JsonObject
        {
            ["openapi"] = "3.2.0",
            ["info"] = new JsonObject { ["title"] = "orders", ["version"] = "1.0.0" },
            ["paths"] = new JsonObject(),
            ["components"] = new JsonObject
            {
                ["schemas"] = new JsonObject { [evilName] = new JsonObject { ["type"] = 5 } },
            },
        };
        var catalogDoc = new JsonObject
        {
            ["format"] = "1.0",
            ["info"] = new JsonObject { ["title"] = "orders", ["version"] = "1.0" },
            ["types"] = new JsonArray(
                new JsonObject
                {
                    ["name"] = evilName,
                    ["entry"] = "object",
                    ["members"] = new JsonArray(),
                }
            ),
            ["services"] = new JsonArray(),
        };
        var diagnostics = new List<MergeDiagnostic>();
        _ = EntityLinker.Link(openApiDoc, catalogDoc, diagnostics);

        var refusal = diagnostics.Single(static d => d.Code == OemCodes.InvalidJson);
        await Assert.That(refusal.Message.Length).IsLessThan(350);
        await Assert.That(refusal.Message.Contains('\n', StringComparison.Ordinal)).IsFalse();
        await Assert.That(refusal.Message.Contains('\u202e', StringComparison.Ordinal)).IsFalse();
        await Assert.That(refusal.Message).Contains("\\u000a", StringComparison.Ordinal);
        await Assert.That(refusal.Message).Contains("\\u202e", StringComparison.Ordinal);
        await Assert.That(refusal.Location.Length).IsLessThan(120);
        await Assert.That(refusal.Location).Contains("\\u000a", StringComparison.Ordinal);
        await Assert.That(refusal.Location).Contains("\\u202e", StringComparison.Ordinal);
    }

    // R7 Nit #4: Multi-MB JsonNode.Parse-backed member.type, schema.format, and schema.type
    // alongside properties/enum/oneOf are handled in O(1) without materializing huge strings.
    [Test]
    public async Task EntityLinker_handles_multi_MB_JsonElement_member_type_and_schema_format_or_type()
    {
        var hugeCatalogJson =
            "{\"format\":\"1.0\",\"info\":{\"title\":\"orders\",\"version\":\"1.0\"},\"types\":[{\"name\":\"Item\",\"entry\":\"object\",\"members\":[{\"name\":\"x\",\"type\":\""
            + new string('a', 100_000)
            + "\"}]}],\"services\":[]}";
        var hugeCatalogInput = new MergeInput
        {
            ServiceId = "orders",
            Kind = DocumentKindNames.OpenTransport,
            Document = (JsonObject)JsonNode.Parse(hugeCatalogJson)!,
        };
        var matchingOpenApi = SampleDocuments.OpenApi(
            "orders",
            "/items",
            schemaName: "Item",
            schemaBody: """{ "type": "object", "properties": { "x": { "type": "string" } } }"""
        );
        var hugeTypeResult = new MergeEngine(SampleDocuments.Options()).Merge([
            matchingOpenApi,
            hugeCatalogInput,
        ]);
        await Assert.That(hugeTypeResult.Succeeded).IsFalse();
        await Assert
            .That(
                hugeTypeResult.Report.Diagnostics.Any(static d => d.Code == OemCodes.InvalidCatalog)
            )
            .IsTrue();

        var hugeFormat = new string('f', 100_000);
        var hugeType = new string('t', 100_000);
        var openApiWithHugeFormatAndTypeJson =
            "{\"openapi\":\"3.2.0\",\"info\":{\"title\":\"orders\",\"version\":\"1.0.0\"},\"paths\":{},\"components\":{\"schemas\":{"
            + "\"Item\":{\"type\":\""
            + hugeType
            + "\",\"format\":\""
            + hugeFormat
            + "\",\"properties\":{\"id\":{\"type\":\"string\",\"format\":\""
            + hugeFormat
            + "\"}}},"
            + "\"Status\":{\"type\":\""
            + hugeType
            + "\",\"format\":\""
            + hugeFormat
            + "\",\"enum\":[\"Open\"]},"
            + "\"Choice\":{\"type\":\""
            + hugeType
            + "\",\"format\":\""
            + hugeFormat
            + "\",\"oneOf\":[{\"type\":\"string\"}]}"
            + "}}}";
        var catalogForFormats = (JsonObject)
            JsonNode.Parse(
                """
                {
                  "format": "1.0",
                  "info": { "title": "orders", "version": "1.0" },
                  "types": [
                    { "name": "Item", "entry": "object", "parent": "Choice", "members": [{ "name": "id", "type": "string", "position": 0 }] },
                    { "name": "Status", "entry": "enum", "underlying": "int32", "members": [{ "name": "open", "value": 0 }] },
                    { "name": "Choice", "entry": "union", "cases": [{ "id": "item", "type": "Item", "tag": 0 }] }
                  ],
                  "services": []
                }
                """u8
            )!;
        var openApiHugeInput = new MergeInput
        {
            ServiceId = "orders",
            Kind = DocumentKindNames.OpenApi,
            Document = (JsonObject)JsonNode.Parse(openApiWithHugeFormatAndTypeJson)!,
        };
        var catalogFormatInput = new MergeInput
        {
            ServiceId = "orders",
            Kind = DocumentKindNames.OpenTransport,
            Document = catalogForFormats,
        };
        var hugeFormatResult = new MergeEngine(SampleDocuments.Options()).Merge([
            openApiHugeInput,
            catalogFormatInput,
        ]);
        await Assert
            .That(
                hugeFormatResult.Report.Diagnostics.Any(static d => d.Code == OemCodes.InvalidJson)
            )
            .IsFalse();
        await Assert
            .That(hugeFormatResult.Report.EntityLinks.Any(static l => l.Name == "Item"))
            .IsTrue();
    }

    // R8 Should #2 & Nit #1: Shared OpenApiShape cache handles 1,000 alias schemas referencing a
    // large schema with bounded work and bounded conflict diff; overlong JsonElement "type" strings
    // return "<overlong>" without materializing multi-MB strings.
    [Test]
    public async Task EntityLinker_bounds_alias_fanout_and_overlong_type_strings()
    {
        var bigType = new string('t', 100_000);
        var schemasJson =
            "{\"TopScalar\":{\"type\":\""
            + bigType
            + "\"},\"TopNullable\":{\"type\":[\""
            + bigType
            + "\",\"null\"]},\"WithProp\":{\"type\":\"object\",\"properties\":{\"x\":{\"type\":\""
            + bigType
            + "\"}}}}";
        var parsedSchemas = (JsonObject)JsonNode.Parse(schemasJson)!;

        var topScalarShape = OpenApiShape.Of(
            parsedSchemas["TopScalar"]!,
            parsedSchemas,
            out var topScalarMalformed
        );
        await Assert.That(topScalarMalformed).IsFalse();
        await Assert.That(topScalarShape).IsEqualTo("<overlong>");

        var topNullableShape = OpenApiShape.Of(
            parsedSchemas["TopNullable"]!,
            parsedSchemas,
            out var topNullableMalformed
        );
        await Assert.That(topNullableMalformed).IsFalse();
        await Assert.That(topNullableShape).IsEqualTo("null|<overlong>");

        var withPropShape = OpenApiShape.Of(
            parsedSchemas["WithProp"]!,
            parsedSchemas,
            out var withPropMalformed
        );
        await Assert.That(withPropMalformed).IsFalse();
        await Assert.That(withPropShape).IsEqualTo("object|x:<overlong>");

        // Build 1,000 alias schemas T0..T999 all referencing one 60-property schema Big, plus
        // one conflicting alias TConflict whose catalog type differs.
        var bigProps = new JsonObject();
        var bigMembers = new JsonArray();
        for (var p = 0; p < 60; p++)
        {
            var propName = "field" + p.ToString(System.Globalization.CultureInfo.InvariantCulture);
            bigProps[propName] = new JsonObject { ["type"] = "string" };
            bigMembers.Add(new JsonObject { ["name"] = propName, ["type"] = "string" });
        }

        var schemas = new JsonObject
        {
            ["Big"] = new JsonObject { ["type"] = "object", ["properties"] = bigProps },
            ["TConflict"] = new JsonObject { ["$ref"] = "#/components/schemas/Big" },
        };
        var catalogTypes = new JsonArray(
            new JsonObject
            {
                ["name"] = "TConflict",
                ["entry"] = "object",
                ["members"] = new JsonArray(
                    new JsonObject { ["name"] = "only", ["type"] = "int32" }
                ),
            }
        );
        for (var i = 0; i < 1000; i++)
        {
            var alias = "T" + i.ToString(System.Globalization.CultureInfo.InvariantCulture);
            schemas[alias] = new JsonObject { ["$ref"] = "#/components/schemas/Big" };
            catalogTypes.Add(
                new JsonObject
                {
                    ["name"] = alias,
                    ["entry"] = "object",
                    ["members"] = bigMembers.DeepClone(),
                }
            );
        }

        var openApiDoc = new JsonObject
        {
            ["openapi"] = "3.2.0",
            ["info"] = new JsonObject { ["title"] = "orders", ["version"] = "1.0.0" },
            ["paths"] = new JsonObject(),
            ["components"] = new JsonObject { ["schemas"] = schemas },
        };
        var catalogDoc = new JsonObject
        {
            ["format"] = "1.0",
            ["info"] = new JsonObject { ["title"] = "orders", ["version"] = "1.0" },
            ["types"] = catalogTypes,
            ["services"] = new JsonArray(),
        };
        var linkDiagnostics = new List<MergeDiagnostic>();
        var links = EntityLinker.Link(openApiDoc, catalogDoc, linkDiagnostics);
        await Assert.That(links.Count).IsEqualTo(1000);
        var conflict = linkDiagnostics.Single(static d => d.Code == OemCodes.EntityShapeConflict);
        await Assert.That(conflict.Diff).IsNotNull();
        await Assert.That(conflict.Diff!.Length).IsLessThanOrEqualTo(259);

        var cache = new Dictionary<string, (string Shape, bool Malformed, int SubtreeDepth)>(
            StringComparer.Ordinal
        );
        var shape0 = OpenApiShape.Of(schemas["T0"]!, schemas, cache, out var m0);
        var shape1 = OpenApiShape.Of(schemas["T1"]!, schemas, cache, out var m1);
        await Assert.That(m0).IsFalse();
        await Assert.That(m1).IsFalse();
        await Assert.That(shape1).IsEqualTo(shape0);
        await Assert.That(cache.ContainsKey("Big")).IsTrue();
        await Assert.That(cache["Big"].SubtreeDepth).IsEqualTo(1);
    }

    // R9 Should #1: Cached schema whose SubtreeDepth exceeds MAX_SCHEMA_DEPTH from current
    // visiting.Count returns "too-deep" directly instead of falling through and re-walking;
    // 257-hop chains cached in TooDeepAtRoot also avoid repeated full walks across aliases.
    [Test]
    public async Task OpenApiShape_short_circuits_too_deep_cached_and_root_chains()
    {
        // Sentinel test: S0 is already cached with SubtreeDepth = 256, while schemas["S0"] holds
        // a decoy scalar. Evaluating U0 -> U1 -> S0 (visiting.Count == 1 at S0, 1 + 256 > 256)
        // must return "too-deep" immediately from the cache hit rather than falling through.
        var decoySchemas = new JsonObject
        {
            ["U0"] = new JsonObject { ["$ref"] = "#/components/schemas/U1" },
            ["U1"] = new JsonObject { ["$ref"] = "#/components/schemas/S0" },
            ["S0"] = new JsonObject { ["type"] = "integer" },
        };
        var seededCache = new Dictionary<string, (string Shape, bool Malformed, int SubtreeDepth)>(
            StringComparer.Ordinal
        )
        {
            ["S0"] = ("string", false, 256),
        };
        var shortCircuit = OpenApiShape.Of(
            decoySchemas["U0"]!,
            decoySchemas,
            seededCache,
            out var shortCircuitMalformed
        );
        await Assert.That(shortCircuitMalformed).IsFalse();
        await Assert.That(shortCircuit).IsEqualTo("too-deep");

        // End-to-end 257-hop acyclic chain (S0 -> ... -> S256 -> Leaf) referenced by 200 aliases.
        var schemas257 = new JsonObject { ["Leaf"] = new JsonObject { ["type"] = "string" } };
        for (var i = 0; i < 257; i++)
        {
            var next =
                i == 256
                    ? "Leaf"
                    : "S" + (i + 1).ToString(System.Globalization.CultureInfo.InvariantCulture);
            schemas257["S" + i.ToString(System.Globalization.CultureInfo.InvariantCulture)] =
                new JsonObject { ["$ref"] = "#/components/schemas/" + next };
        }

        var catalogTypes = new JsonArray();
        for (var a = 0; a < 200; a++)
        {
            var alias = "A" + a.ToString(System.Globalization.CultureInfo.InvariantCulture);
            schemas257[alias] = new JsonObject { ["$ref"] = "#/components/schemas/S0" };
            catalogTypes.Add(
                new JsonObject
                {
                    ["name"] = alias,
                    ["entry"] = "object",
                    ["members"] = new JsonArray(),
                }
            );
        }

        var linkDiags = new List<MergeDiagnostic>();
        var links = EntityLinker.Link(
            new JsonObject
            {
                ["openapi"] = "3.2.0",
                ["info"] = new JsonObject { ["title"] = "orders", ["version"] = "1.0.0" },
                ["paths"] = new JsonObject(),
                ["components"] = new JsonObject { ["schemas"] = schemas257 },
            },
            new JsonObject
            {
                ["format"] = "1.0",
                ["info"] = new JsonObject { ["title"] = "orders", ["version"] = "1.0" },
                ["types"] = catalogTypes,
                ["services"] = new JsonArray(),
            },
            linkDiags
        );
        await Assert.That(links.Count).IsEqualTo(0);
        await Assert.That(linkDiags.Count).IsEqualTo(101);
        await Assert
            .That(
                linkDiags
                    .Take(100)
                    .All(static d =>
                        d.Code == OemCodes.EntityShapeConflict
                        && d.Diff is not null
                        && d.Diff.Contains("openapi=too-deep", StringComparison.Ordinal)
                    )
            )
            .IsTrue();
        await Assert
            .That(linkDiags[^1].Message)
            .Contains("100 further entity shape conflicts", StringComparison.Ordinal);
    }

    // R9 Nit #1 & Nit #2: Cycle-before-cache, exact 256 vs 257 depth preservation, Malformed
    // propagation on cache hit, non-pollution on cycle/too-deep, ReadTypeString at 4097 chars,
    // type: ["<overlong>", 5], and enum entries with custom-converter CLR scalar.
    [Test]
    public async Task OpenApiShape_preserves_cycle_depth_malformed_overlong_and_enum_invariants()
    {
        // 1. Cycle-before-cache and non-pollution on cycle.
        var cycleSchemas = new JsonObject
        {
            ["A"] = new JsonObject { ["$ref"] = "#/components/schemas/B" },
            ["B"] = new JsonObject { ["$ref"] = "#/components/schemas/A" },
        };
        var cycleCache = new Dictionary<string, (string Shape, bool Malformed, int SubtreeDepth)>(
            StringComparer.Ordinal
        );
        var cycleShape1 = OpenApiShape.Of(
            cycleSchemas["A"]!,
            cycleSchemas,
            cycleCache,
            out var cycleMalformed1
        );
        var cycleShape2 = OpenApiShape.Of(
            cycleSchemas["A"]!,
            cycleSchemas,
            cycleCache,
            out var cycleMalformed2
        );
        await Assert.That(cycleMalformed1).IsFalse();
        await Assert.That(cycleMalformed2).IsFalse();
        await Assert.That(cycleShape1).IsEqualTo("cycle");
        await Assert.That(cycleShape2).IsEqualTo("cycle");
        await Assert.That(cycleCache.Count).IsEqualTo(0);

        // 2. Exact 256 hops vs 257 hops, plus non-pollution on too-deep.
        var depthSchemas = new JsonObject { ["Leaf"] = new JsonObject { ["type"] = "string" } };
        for (var i = 0; i < 256; i++)
        {
            var next =
                i == 255
                    ? "Leaf"
                    : "D" + (i + 1).ToString(System.Globalization.CultureInfo.InvariantCulture);
            depthSchemas["D" + i.ToString(System.Globalization.CultureInfo.InvariantCulture)] =
                new JsonObject { ["$ref"] = "#/components/schemas/" + next };
        }

        depthSchemas["Over"] = new JsonObject { ["$ref"] = "#/components/schemas/D0" };
        var depthCache = new Dictionary<string, (string Shape, bool Malformed, int SubtreeDepth)>(
            StringComparer.Ordinal
        );
        var at256 = OpenApiShape.Of(
            depthSchemas["D0"]!,
            depthSchemas,
            depthCache,
            out var at256Malformed
        );
        await Assert.That(at256Malformed).IsFalse();
        await Assert.That(at256).IsEqualTo("string");
        await Assert.That(depthCache.ContainsKey("D1")).IsTrue();
        await Assert.That(depthCache["D1"].SubtreeDepth).IsEqualTo(256);

        var at257 = OpenApiShape.Of(
            depthSchemas["Over"]!,
            depthSchemas,
            depthCache,
            out var at257Malformed
        );
        await Assert.That(at257Malformed).IsFalse();
        await Assert.That(at257).IsEqualTo("too-deep");
        await Assert.That(depthCache.ContainsKey("Over")).IsFalse();

        // 3. Malformed propagation on cache hit.
        var malformedSchemas = new JsonObject
        {
            ["Bad"] = new JsonObject { ["type"] = 5 },
            ["First"] = new JsonObject { ["$ref"] = "#/components/schemas/Bad" },
            ["Second"] = new JsonObject { ["$ref"] = "#/components/schemas/Bad" },
        };
        var malformedCache = new Dictionary<
            string,
            (string Shape, bool Malformed, int SubtreeDepth)
        >(StringComparer.Ordinal);
        _ = OpenApiShape.Of(
            malformedSchemas["First"]!,
            malformedSchemas,
            malformedCache,
            out var firstMalformed
        );
        _ = OpenApiShape.Of(
            malformedSchemas["Second"]!,
            malformedSchemas,
            malformedCache,
            out var secondMalformed
        );
        await Assert.That(firstMalformed).IsTrue();
        await Assert.That(secondMalformed).IsTrue();
        await Assert.That(malformedCache.ContainsKey("Bad")).IsTrue();
        await Assert.That(malformedCache["Bad"].Malformed).IsTrue();

        // 4. ReadTypeString at text.Length == 4097 (within 24,578-byte raw cap) and
        //    type: ["<overlong>", 5] (malformed must be set).
        var overlong4097 = new string('t', CatalogShape.MAX_TYPE_EXPRESSION_LENGTH + 1);
        var boundaryJson =
            "{\"JustOver\":{\"type\":\""
            + overlong4097
            + "\"},\"OverlongAndInt\":{\"type\":[\""
            + overlong4097
            + "\",5]}}";
        var boundarySchemas = (JsonObject)JsonNode.Parse(boundaryJson)!;
        var justOverShape = OpenApiShape.Of(
            boundarySchemas["JustOver"]!,
            boundarySchemas,
            out var justOverMalformed
        );
        await Assert.That(justOverMalformed).IsFalse();
        await Assert.That(justOverShape).IsEqualTo("<overlong>");

        _ = OpenApiShape.Of(
            boundarySchemas["OverlongAndInt"]!,
            boundarySchemas,
            out var overlongAndIntMalformed
        );
        await Assert.That(overlongAndIntMalformed).IsTrue();

        // 5. Enum entry with custom-converter CLR scalar uses DeterministicJson.CanonicalText.
        var customOptions = new System.Text.Json.JsonSerializerOptions
        {
            TypeInfoResolver =
                new System.Text.Json.Serialization.Metadata.DefaultJsonTypeInfoResolver(),
            Converters = { new ThrowingEnumIntConverter() },
        };
        var enumSchemas = new JsonObject
        {
            ["Code"] = new JsonObject
            {
                ["enum"] = new JsonArray(JsonValue.Create(7, customOptions.GetTypeInfo<int>())),
            },
        };
        var enumShape = OpenApiShape.Of(enumSchemas["Code"]!, enumSchemas, out var enumMalformed);
        await Assert.That(enumMalformed).IsFalse();
        await Assert.That(enumShape).IsEqualTo("enum|7");
    }

    // R10 Should #3 & Nit #2: TooDeepAtRoot applies at any visiting depth (non-root A1 -> B1 -> S0)
    // and EntityLinker caps repetitive EntityShapeConflict diagnostics at 100 + 1 overflow.
    [Test]
    public async Task OpenApiShape_generalizes_too_deep_caching_and_EntityLinker_caps_diagnostics()
    {
        // 1. Non-root TooDeepAtRoot hit: S0 is in tooDeepAtRoot; A1 -> B1 -> S0 (visiting.Count == 1
        //    at S0) must return "too-deep" directly without falling through to decoy schemas["S0"].
        var decoySchemas = new JsonObject
        {
            ["A1"] = new JsonObject { ["$ref"] = "#/components/schemas/B1" },
            ["B1"] = new JsonObject { ["$ref"] = "#/components/schemas/S0" },
            ["S0"] = new JsonObject { ["type"] = "integer" },
        };
        var tooDeepAtRoot = new HashSet<string>(StringComparer.Ordinal) { "S0" };
        var nonRootHit = OpenApiShape.Of(
            decoySchemas["A1"]!,
            decoySchemas,
            cache: null,
            out var nonRootMalformed,
            tooDeepAtRoot
        );
        await Assert.That(nonRootMalformed).IsFalse();
        await Assert.That(nonRootHit).IsEqualTo("too-deep");

        // 1b. Acyclic minTooDeepDepth: 256-hop chain S0 -> ... -> S255 -> Leaf; A0 -> B0 -> S0 hits
        //     too-deep at entryVisitingCount == 1; then A1 -> B1 -> S0 hits minTooDeepDepth even
        //     after replacing schemas["S0"] with a decoy.
        var schemas256 = new JsonObject { ["Leaf"] = new JsonObject { ["type"] = "string" } };
        for (var i = 0; i < 256; i++)
        {
            var next =
                i == 255
                    ? "Leaf"
                    : "S" + (i + 1).ToString(System.Globalization.CultureInfo.InvariantCulture);
            schemas256["S" + i.ToString(System.Globalization.CultureInfo.InvariantCulture)] =
                new JsonObject { ["$ref"] = "#/components/schemas/" + next };
        }

        schemas256["A0"] = new JsonObject { ["$ref"] = "#/components/schemas/B0" };
        schemas256["B0"] = new JsonObject { ["$ref"] = "#/components/schemas/S0" };
        schemas256["A1"] = new JsonObject { ["$ref"] = "#/components/schemas/B1" };
        schemas256["B1"] = new JsonObject { ["$ref"] = "#/components/schemas/S0" };

        var cache256 = new Dictionary<string, (string Shape, bool Malformed, int SubtreeDepth)>(
            StringComparer.Ordinal
        );
        var minTooDeep = new Dictionary<string, int>(StringComparer.Ordinal);
        var firstTooDeep = OpenApiShape.Of(
            schemas256["A0"]!,
            schemas256,
            cache256,
            out var firstMalformed,
            tooDeepAtRoot: null,
            minTooDeepDepth: minTooDeep
        );
        await Assert.That(firstMalformed).IsFalse();
        await Assert.That(firstTooDeep).IsEqualTo("too-deep");
        await Assert.That(minTooDeep.ContainsKey("S0")).IsTrue();

        schemas256["S0"] = new JsonObject { ["type"] = "integer" };
        var secondTooDeep = OpenApiShape.Of(
            schemas256["A1"]!,
            schemas256,
            cache256,
            out var secondMalformed,
            tooDeepAtRoot: null,
            minTooDeepDepth: minTooDeep
        );
        await Assert.That(secondMalformed).IsFalse();
        await Assert.That(secondTooDeep).IsEqualTo("too-deep");

        // 1c. Cycle safety when assumeAcyclic is false (minTooDeepDepth: null): a cyclic graph
        //     reached from a deeper caller does NOT misclassify a subsequent shallower cycle as
        //     "too-deep".
        var cyclicSchemas = new JsonObject();
        for (var i = 0; i < 255; i++)
        {
            var next =
                i == 254
                    ? "CycleRoot"
                    : "C" + (i + 1).ToString(System.Globalization.CultureInfo.InvariantCulture);
            cyclicSchemas["C" + i.ToString(System.Globalization.CultureInfo.InvariantCulture)] =
                new JsonObject { ["$ref"] = "#/components/schemas/" + next };
        }

        cyclicSchemas["CycleRoot"] = new JsonObject { ["$ref"] = "#/components/schemas/C0" };
        cyclicSchemas["DeepEntry"] = new JsonObject { ["$ref"] = "#/components/schemas/DeepMid" };
        cyclicSchemas["DeepMid"] = new JsonObject { ["$ref"] = "#/components/schemas/C0" };

        var cyclicTooDeep = new HashSet<string>(StringComparer.Ordinal);
        var deepOut = OpenApiShape.Of(
            cyclicSchemas["DeepEntry"]!,
            cyclicSchemas,
            cache: null,
            out _,
            tooDeepAtRoot: cyclicTooDeep,
            minTooDeepDepth: null
        );
        await Assert.That(deepOut).IsEqualTo("too-deep");
        await Assert.That(cyclicTooDeep.Contains("C0")).IsFalse();

        var cycleOut = OpenApiShape.Of(
            cyclicSchemas["CycleRoot"]!,
            cyclicSchemas,
            cache: null,
            out _,
            tooDeepAtRoot: cyclicTooDeep,
            minTooDeepDepth: null
        );
        await Assert.That(cycleOut).IsEqualTo("cycle");

        // 2. EntityLinker caps repetitive EntityShapeConflict diagnostics at 101.
        var linkSchemas = new JsonObject();
        var linkTypes = new JsonArray();
        for (var i = 0; i < 150; i++)
        {
            var name = "E" + i.ToString(System.Globalization.CultureInfo.InvariantCulture);
            linkSchemas[name] = new JsonObject { ["type"] = "string" };
            linkTypes.Add(
                new JsonObject
                {
                    ["name"] = name,
                    ["entry"] = "object",
                    ["members"] = new JsonArray(
                        new JsonObject { ["name"] = "id", ["type"] = "int32" }
                    ),
                }
            );
        }

        var linkDiags = new List<MergeDiagnostic>();
        _ = EntityLinker.Link(
            new JsonObject
            {
                ["openapi"] = "3.2.0",
                ["info"] = new JsonObject { ["title"] = "o", ["version"] = "1.0.0" },
                ["paths"] = new JsonObject(),
                ["components"] = new JsonObject { ["schemas"] = linkSchemas },
            },
            new JsonObject
            {
                ["format"] = "1.0",
                ["info"] = new JsonObject { ["title"] = "o", ["version"] = "1.0" },
                ["types"] = linkTypes,
                ["services"] = new JsonArray(),
            },
            linkDiags
        );
        await Assert
            .That(linkDiags.Count(static d => d.Code == OemCodes.EntityShapeConflict))
            .IsEqualTo(101);
    }

    // R11 Blocker #2 & Nit #3: EntityLinker decodes RFC 6901 schema $ref tokens strictly (rejecting
    // ~2 and '/'), escapes emitted OpenApiPointer, and keeps both catalog= and ; openapi= visible
    // in conflict diffs.
    [Test]
    public async Task EntityLinker_unescapes_refs_escapes_link_pointer_and_preserves_both_diff_sides()
    {
        var openApi = new JsonObject
        {
            ["openapi"] = "3.2.0",
            ["info"] = new JsonObject { ["title"] = "o", ["version"] = "1.0.0" },
            ["paths"] = new JsonObject(),
            ["components"] = new JsonObject
            {
                ["schemas"] = new JsonObject
                {
                    ["A~/B"] = new JsonObject
                    {
                        ["type"] = "object",
                        ["properties"] = new JsonObject
                        {
                            ["id"] = new JsonObject { ["type"] = "string" },
                        },
                    },
                    ["Alias"] = new JsonObject { ["$ref"] = "#/components/schemas/A~0~1B" },
                    ["Bad~2"] = new JsonObject { ["type"] = "string" },
                    ["BadRef"] = new JsonObject { ["$ref"] = "#/components/schemas/Bad~2" },
                    ["Slash/Key"] = new JsonObject { ["type"] = "string" },
                    ["SlashRef"] = new JsonObject { ["$ref"] = "#/components/schemas/Slash/Key" },
                    ["LongConflict"] = new JsonObject { ["type"] = "integer" },
                },
            },
        };
        var longMembers = new JsonArray();
        for (var i = 0; i < 20; i++)
        {
            longMembers.Add(
                new JsonObject
                {
                    ["name"] =
                        "member_name_"
                        + i.ToString(System.Globalization.CultureInfo.InvariantCulture),
                    ["type"] = "string",
                }
            );
        }

        var catalog = new JsonObject
        {
            ["format"] = "1.0",
            ["info"] = new JsonObject { ["title"] = "o", ["version"] = "1.0" },
            ["types"] = new JsonArray(
                new JsonObject
                {
                    ["name"] = "A~/B",
                    ["entry"] = "object",
                    ["members"] = new JsonArray(
                        new JsonObject { ["name"] = "id", ["type"] = "string" }
                    ),
                },
                new JsonObject
                {
                    ["name"] = "Alias",
                    ["entry"] = "object",
                    ["members"] = new JsonArray(
                        new JsonObject { ["name"] = "id", ["type"] = "string" }
                    ),
                },
                new JsonObject
                {
                    ["name"] = "LongConflict",
                    ["entry"] = "object",
                    ["members"] = longMembers,
                }
            ),
            ["services"] = new JsonArray(),
        };

        var diags = new List<MergeDiagnostic>();
        var links = EntityLinker.Link(openApi, catalog, diags);

        var escapedLink = links.Single(static l => l.Name == "A~/B");
        await Assert.That(escapedLink.OpenApiPointer).IsEqualTo("#/components/schemas/A~0~1B");
        await Assert.That(links.Any(static l => l.Name == "Alias")).IsTrue();

        var schemas = openApi["components"]!["schemas"]!.AsObject();
        var badRefShape = OpenApiShape.Of(schemas["BadRef"]!, schemas, out _);
        await Assert.That(badRefShape).IsNotEqualTo("string");
        var slashRefShape = OpenApiShape.Of(schemas["SlashRef"]!, schemas, out _);
        await Assert.That(slashRefShape).IsNotEqualTo("string");

        var conflict = diags.Single(static d => d.Code == OemCodes.EntityShapeConflict);
        await Assert.That(conflict.Diff).IsNotNull();
        await Assert.That(conflict.Diff!).Contains("catalog=", StringComparison.Ordinal);
        await Assert.That(conflict.Diff!).Contains("; openapi=int32", StringComparison.Ordinal);
    }

    private sealed class ThrowingEnumIntConverter
        : System.Text.Json.Serialization.JsonConverter<int>
    {
        public override int Read(
            ref System.Text.Json.Utf8JsonReader reader,
            Type typeToConvert,
            System.Text.Json.JsonSerializerOptions options
        ) => throw new NotSupportedException();

        public override void Write(
            System.Text.Json.Utf8JsonWriter writer,
            int value,
            System.Text.Json.JsonSerializerOptions options
        ) => throw new InvalidOperationException("Custom converter Write must not be called.");
    }
}
