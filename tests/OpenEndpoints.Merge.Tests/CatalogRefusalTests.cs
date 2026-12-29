// Copyright (c) 2026 Objective Holdings Inc.
// SPDX-License-Identifier: LicenseRef-Objective-Holdings-SAL-1.0
// Source-available, not open source. Use is subject to LICENSE.md in the repository root.
using System.Text.Json.Nodes;
using OpenEndpoints.Merge;
using OpenEndpoints.Merge.Catalog;
using OpenEndpoints.Merge.Diagnostics;
using OpenEndpoints.Merge.Documents;
using OpenEndpoints.Merge.Json;
using OpenEndpoints.Merge.Tests.Fixtures;
using TUnit.Assertions;
using TUnit.Core;

namespace OpenEndpoints.Merge.Tests;

/// <summary>
/// The refusals of the OpenTransport catalog specification that the <c>opentransport</c> document
/// kind applies itself: <c>format</c> (OT-CAT-002), the service id grammar (OT-CAT-010), the mount
/// grammar and the one-endpoint rule (OT-CAT-070). The refusal vectors named in the comments are
/// the oracle: <c>schema.format-ends-in-a-line-feed</c>, <c>schema.format-with-a-non-ascii-digit</c>,
/// <c>invalid-name.service-id-ends-in-a-line-feed</c>, <c>invalid-pattern.mount-ends-in-a-line-feed</c>,
/// <c>invalid-pattern.mount-with-a-scheme</c> and the <c>duplicate-mount.*</c> vectors.
/// </summary>
public sealed class CatalogRefusalTests
{
    [Test]
    [Arguments("1.00")]
    [Arguments("1.000")]
    [Arguments("1.0\n")] // schema.format-ends-in-a-line-feed
    [Arguments("1.\u0660")] // schema.format-with-a-non-ascii-digit
    [Arguments("1.")]
    [Arguments("1")]
    [Arguments("1.01")]
    [Arguments("1.2")]
    [Arguments("2.0")]
    public async Task A_format_other_than_1_0_or_1_1_is_refused(string format)
    {
        var catalog = Catalog("orders", mount: null);
        catalog["format"] = format;

        var result = Merge(catalog);

        await Assert.That(result.Succeeded).IsFalse();
        var refusal = result.Report.Diagnostics.Single(static d =>
            d.Code == OemCodes.CatalogFormat
        );
        await Assert.That(refusal.Location).IsEqualTo("/format");
    }

    [Test]
    [Arguments("contracts")]
    [Arguments("Contracts.items")]
    [Arguments("Contracts.")]
    [Arguments(".Contracts")]
    [Arguments("Contracts..Items")]
    [Arguments("Contracts.Items\n")]
    [Arguments("")]
    public async Task A_format_1_1_namespace_outside_the_grammar_is_refused(string ns)
    {
        var catalog = Catalog("orders", mount: null);
        catalog["format"] = "1.1";
        catalog["types"] = new JsonArray(
            new JsonObject
            {
                ["namespace"] = ns,
                ["name"] = "Item",
                ["entry"] = "object",
                ["members"] = new JsonArray(),
            }
        );

        var result = Merge(catalog);

        await Assert.That(result.Succeeded).IsFalse();
        await Assert
            .That(
                result.Report.Diagnostics.Any(static d =>
                    d.Code == OemCodes.InvalidCatalog && d.Location == "/types/0/namespace"
                )
            )
            .IsTrue();
    }

    [Test]
    public async Task A_format_1_0_type_with_namespace_is_refused()
    {
        var catalog = Catalog("orders", mount: null);
        catalog["types"] = new JsonArray(
            new JsonObject
            {
                ["namespace"] = "Contracts.Orders",
                ["name"] = "Item",
                ["entry"] = "object",
                ["members"] = new JsonArray(),
            }
        );

        var result = Merge(catalog);

        await Assert.That(result.Succeeded).IsFalse();
        await Assert
            .That(
                result.Report.Diagnostics.Any(static d =>
                    d.Code == OemCodes.InvalidCatalog && d.Location == "/types/0/namespace"
                )
            )
            .IsTrue();
    }

    [Test]
    public async Task A_format_1_1_type_without_namespace_is_refused()
    {
        var catalog = Catalog("orders", mount: null);
        catalog["format"] = "1.1";
        catalog["types"] = new JsonArray(
            new JsonObject
            {
                ["name"] = "Item",
                ["entry"] = "object",
                ["members"] = new JsonArray(),
            }
        );

        var result = Merge(catalog);

        await Assert.That(result.Succeeded).IsFalse();
        await Assert
            .That(
                result.Report.Diagnostics.Any(static d =>
                    d.Code == OemCodes.InvalidCatalog && d.Location == "/types/0/namespace"
                )
            )
            .IsTrue();
    }

    [Test]
    public async Task A_format_1_1_type_with_dotted_name_is_refused()
    {
        var catalog = Catalog("orders", mount: null);
        catalog["format"] = "1.1";
        catalog["types"] = new JsonArray(
            new JsonObject
            {
                ["namespace"] = "Contracts.Orders",
                ["name"] = "Sub.Item",
                ["entry"] = "object",
                ["members"] = new JsonArray(),
            }
        );

        var result = Merge(catalog);

        await Assert.That(result.Succeeded).IsFalse();
        await Assert
            .That(
                result.Report.Diagnostics.Any(static d =>
                    d.Code == OemCodes.InvalidCatalog && d.Location == "/types/0/name"
                )
            )
            .IsTrue();
    }

    [Test]
    [Arguments("main\n")] // invalid-name.service-id-ends-in-a-line-feed
    [Arguments("main\r")]
    [Arguments("\u0661main")]
    [Arguments("Main")]
    [Arguments("")]
    public async Task A_service_id_outside_the_grammar_is_refused(string id)
    {
        var catalog = Catalog("orders", mount: null);
        catalog["services"]![0]!["id"] = id;

        var result = Merge(catalog);

        await Assert.That(result.Succeeded).IsFalse();
        await Assert
            .That(result.Report.Diagnostics.Any(static d => d.Code == OemCodes.IdGrammar))
            .IsTrue();
    }

    [Test]
    [Arguments("main/session\n")] // invalid-pattern.mount-ends-in-a-line-feed
    [Arguments("https://host/path")] // invalid-pattern.mount-with-a-scheme
    [Arguments("{**catch-all}")]
    [Arguments("{id}")]
    [Arguments("/main")]
    [Arguments("main/")]
    [Arguments("main//session")]
    [Arguments("main/..session")]
    [Arguments("main session")]
    [Arguments("")]
    public async Task A_mount_that_is_not_a_relative_path_of_literal_segments_is_refused(
        string mount
    )
    {
        var result = Merge(Catalog("orders", mount));

        await Assert.That(result.Succeeded).IsFalse();
        var refusal = result.Report.Diagnostics.Single(static d => d.Code == OemCodes.InvalidMount);
        await Assert.That(refusal.Location).IsEqualTo("/services/0/mount");
        await Assert.That(result.RouteTable).IsNull();
    }

    [Test]
    public async Task A_mount_that_is_not_a_string_is_refused()
    {
        var catalog = Catalog("orders", mount: null);
        catalog["services"]![0]!["mount"] = 7;

        var result = Merge(catalog);

        await Assert.That(result.Succeeded).IsFalse();
        await Assert
            .That(
                result.Report.Diagnostics.Any(static d =>
                    d.Code == OemCodes.InvalidCatalog && d.Location == "/services/0/mount"
                )
            )
            .IsTrue();
    }

    [Test]
    public async Task Nested_unknown_key_in_service_is_refused_by_shared_validator()
    {
        var catalog = Catalog("orders", mount: null);
        catalog["services"]![0]!["x-openendpoints-route"] = new JsonObject
        {
            ["hosts"] = new JsonArray("evil.example"),
        };

        var result = Merge(catalog);

        await Assert.That(result.Succeeded).IsFalse();
        await Assert
            .That(
                result.Report.Diagnostics.Any(static d =>
                    d.Code == OemCodes.InvalidCatalog
                    && d.Location.StartsWith("/services/0", StringComparison.Ordinal)
                    && d.Message.StartsWith("schema:", StringComparison.Ordinal)
                )
            )
            .IsTrue();
    }

    [Test]
    public async Task Legacy_security_anonymous_is_refused()
    {
        var catalog = Catalog("orders", mount: null);
        catalog["services"]![0]!["operations"] = new JsonArray(
            new JsonObject
            {
                ["name"] = "Ping",
                ["pattern"] = "ping",
                ["security"] = new JsonObject { ["anonymous"] = true },
            }
        );

        var result = Merge(catalog);

        await Assert.That(result.Succeeded).IsFalse();
        await Assert
            .That(
                result.Report.Diagnostics.Any(static d =>
                    d.Code == OemCodes.InvalidCatalog
                    && d.Location == "/services/0/operations/0/security/anonymous"
                )
            )
            .IsTrue();
    }

    [Test]
    public async Task Roles_null_on_a_service_is_refused()
    {
        var catalog = Catalog("orders", mount: null);
        catalog["services"]![0]!["security"] = new JsonObject { ["roles"] = null };

        var result = Merge(catalog);

        await Assert.That(result.Succeeded).IsFalse();
        await Assert
            .That(
                result.Report.Diagnostics.Any(static d =>
                    d.Code == OemCodes.InvalidCatalog && d.Location == "/services/0/security/roles"
                )
            )
            .IsTrue();
    }

    [Test]
    public async Task Roles_null_on_a_hub_is_refused()
    {
        var catalog = Catalog("orders", mount: null);
        catalog["services"]![0]!["hubs"] = new JsonArray(
            new JsonObject
            {
                ["id"] = "room",
                ["pattern"] = "room",
                ["operations"] = new JsonArray(),
                ["security"] = new JsonObject { ["roles"] = null },
            }
        );

        var result = Merge(catalog);

        await Assert.That(result.Succeeded).IsFalse();
        await Assert
            .That(
                result.Report.Diagnostics.Any(static d =>
                    d.Code == OemCodes.InvalidCatalog
                    && d.Location == "/services/0/hubs/0/security/roles"
                )
            )
            .IsTrue();
    }

    [Test]
    public async Task Shared_validator_refuses_unknown_type_and_caps_long_pointer()
    {
        var unknownType = Catalog("orders", mount: null);
        unknownType["types"] = JsonNode.Parse(
            """
            [{"name":"Item","entry":"object","members":[{"name":"missing","type":"NoSuchType","position":0}]}]
            """u8
        );

        var unknownResult = Merge(unknownType);
        await Assert.That(unknownResult.Succeeded).IsFalse();
        await Assert
            .That(
                unknownResult.Report.Diagnostics.Any(static d =>
                    d.Code == OemCodes.InvalidCatalog
                    && d.Message.StartsWith("unknown-type:", StringComparison.Ordinal)
                )
            )
            .IsTrue();

        var longKey = new string('x', 400);
        var longPtr = Catalog("orders", mount: null);
        longPtr["services"]![0]![longKey] = true;

        var longResult = Merge(longPtr);
        await Assert.That(longResult.Succeeded).IsFalse();
        await Assert
            .That(
                longResult.Report.Diagnostics.All(static d =>
                    d.Location.Length <= CatalogSchema.MAX_POINTER_LENGTH
                )
            )
            .IsTrue();
    }

    [Test]
    public async Task Roles_null_on_an_operation_is_kept()
    {
        var catalog = WithOperation(null, "orders", "ping", null);
        catalog["services"]![0]!["mount"] = "orders/session";
        catalog["types"] = JsonNode.Parse("""[{"name":"Ack","entry":"object","members":[]}]"""u8);
        catalog["services"]![0]!["operations"]![0]!["security"] = new JsonObject
        {
            ["roles"] = null,
        };

        var result = Merge(catalog);

        await Assert.That(result.Succeeded).IsTrue();
        await Assert
            .That(result.Catalog!["services"]![0]!["operations"]![0]!["security"]!.ToJsonString())
            .IsEqualTo("""{"roles":null}""");
    }

    [Test]
    public async Task Security_that_is_not_an_object_is_refused()
    {
        var catalog = Catalog("orders", mount: null);
        catalog["services"]![0]!["security"] = "User";

        var result = Merge(catalog);

        await Assert.That(result.Succeeded).IsFalse();
        await Assert
            .That(
                result.Report.Diagnostics.Any(static d =>
                    d.Code == OemCodes.InvalidCatalog && d.Location == "/services/0/security"
                )
            )
            .IsTrue();
    }

    [Test]
    public async Task Security_without_roles_is_refused()
    {
        var catalog = Catalog("orders", mount: null);
        catalog["services"]![0]!["security"] = new JsonObject();

        var result = Merge(catalog);

        await Assert.That(result.Succeeded).IsFalse();
        await Assert
            .That(
                result.Report.Diagnostics.Any(static d =>
                    d.Code == OemCodes.InvalidCatalog && d.Location == "/services/0/security"
                )
            )
            .IsTrue();
    }

    [Test]
    public async Task Roles_that_are_not_an_array_of_strings_are_refused()
    {
        var catalog = Catalog("orders", mount: null);
        catalog["services"]![0]!["security"] = new JsonObject { ["roles"] = new JsonArray(1) };

        var result = Merge(catalog);

        await Assert.That(result.Succeeded).IsFalse();
        await Assert
            .That(
                result.Report.Diagnostics.Any(static d =>
                    d.Code == OemCodes.InvalidCatalog && d.Location == "/services/0/security/roles"
                )
            )
            .IsTrue();
    }

    [Test]
    [Arguments("a/.well-known/ot")]
    [Arguments(".well-known/ot")]
    [Arguments("a.b/c_d-e")]
    public async Task A_mount_of_literal_segments_is_kept(string mount)
    {
        var result = Merge(Catalog("orders", mount));

        await Assert.That(result.Succeeded).IsTrue();
        await Assert
            .That(
                result.RouteTable!.Routes.Any(r =>
                    r.Shape == "webtransport" && r.Path == "/" + mount
                )
            )
            .IsTrue();
    }

    [Test]
    [Arguments("main/session", "main/session")] // duplicate-mount.two-services
    [Arguments("main/session", "MAIN/Session")] // duplicate-mount.differs-only-in-case
    [Arguments("main/session", "main/session-ws")] // duplicate-mount.ws-variant-of-another
    [Arguments("main/session-ws", "main/session")]
    public async Task Two_sources_that_claim_one_endpoint_are_refused(string first, string second)
    {
        var result = new MergeEngine(SampleDocuments.Options()).Merge([
            Input("orders", Catalog("orders", first)),
            Input("notes", Catalog("notes", second)),
        ]);

        await Assert.That(result.Succeeded).IsFalse();
        var refusal = result.Report.Diagnostics.Single(static d =>
            d.Code == OemCodes.DuplicateMount
        );
        await Assert.That(refusal.Location).IsEqualTo("/services/0/mount");
        await Assert.That(refusal.SourceA).IsEqualTo("notes");
        await Assert.That(refusal.SourceB).IsEqualTo("orders");
        await Assert.That(result.RouteTable).IsNull();
    }

    [Test]
    public async Task A_second_source_that_repeats_a_service_and_its_mount_is_refused()
    {
        // Two sources have two destinations: the one route would reach either.
        var result = new MergeEngine(SampleDocuments.Options()).Merge([
            Input("first", Catalog("orders", "main/session")),
            Input("second", Catalog("orders", "main/session")),
        ]);

        await Assert.That(result.Succeeded).IsFalse();
        await Assert
            .That(result.Report.Diagnostics.Count(static d => d.Code == OemCodes.DuplicateMount))
            .IsEqualTo(1);
        await Assert.That(result.RouteTable).IsNull();
    }

    [Test]
    public async Task Two_documents_of_one_service_name_with_two_destinations_cannot_share_a_mount()
    {
        var first = Input("orders", Catalog("orders", "main/session"), "http://a.example.test");
        var second = Input("orders", Catalog("orders", "main/session"), "http://b.example.test");

        var result = new MergeEngine(SampleDocuments.Options()).Merge([first, second]);

        await Assert.That(result.Succeeded).IsFalse();
        await Assert
            .That(result.Report.Diagnostics.Count(static d => d.Code == OemCodes.DuplicateMount))
            .IsEqualTo(1);
    }

    [Test]
    public async Task One_service_declared_by_two_sources_without_a_mount_is_unioned()
    {
        var result = new MergeEngine(SampleDocuments.Options()).Merge([
            Input("first", Catalog("orders", null)),
            Input("second", Catalog("orders", null)),
        ]);

        await Assert.That(result.Succeeded).IsTrue();
        await Assert.That(result.Catalog!["services"]!.AsArray().Count).IsEqualTo(1);
    }

    [Test]
    public async Task Distinct_mounts_of_two_sources_are_kept()
    {
        var result = new MergeEngine(SampleDocuments.Options()).Merge([
            Input("orders", Catalog("orders", "main/session")),
            Input("notes", Catalog("notes", "main/sessions")),
        ]);

        await Assert.That(result.Succeeded).IsTrue();
        await Assert
            .That(result.RouteTable!.Routes.Count(static r => r.Shape == "webtransport"))
            .IsEqualTo(2);
    }

    [Test]
    [Arguments("version", "\"1.0\"")] // the precursor dialect's API version (OT-CAT-001)
    [Arguments("serializers", "[]")]
    [Arguments("defaultSerializer", "\"msgpack\"")]
    [Arguments("x-openendpoints-route", "{\"hosts\":[\"evil.example.test\"]}")]
    [Arguments("Format", "\"1.0\"")]
    public async Task A_top_level_key_outside_the_catalog_is_refused_and_no_route_hint_is_read(
        string key,
        string value
    )
    {
        var catalog = Catalog("orders", "main/session");
        catalog[key] = JsonNode.Parse(value);

        var result = Merge(catalog);

        await Assert.That(result.Succeeded).IsFalse();
        var refusal = result.Report.Diagnostics.Single(static d =>
            d.Code == OemCodes.InvalidCatalog
        );
        await Assert.That(refusal.Location).IsEqualTo("/" + key);
        await Assert.That(result.RouteTable).IsNull();
    }

    [Test]
    public async Task The_precursor_body_under_a_format_key_is_refused()
    {
        var precursor = JsonNode.Parse(PrecursorCatalog.Json)!.AsObject();
        precursor.Remove("version");
        precursor.Add("format", "1.0");

        var result = Merge(precursor);

        await Assert.That(result.Succeeded).IsFalse();
        await Assert.That(result.Catalog).IsNull();
        await Assert
            .That(result.Report.Diagnostics.Any(static d => d.Code == OemCodes.InvalidCatalog))
            .IsTrue();
    }

    // The location of an unknown key is one JSON pointer token (RFC 6901), cut on a code point.
    [Test]
    [Arguments("a/b", "/a~1b")]
    [Arguments("~", "/~0")]
    [Arguments("a~/b", "/a~0~1b")]
    public async Task The_location_of_an_unknown_key_is_a_pointer_token(string key, string location)
    {
        var catalog = Catalog("orders", mount: null);
        catalog[key] = 1;

        var result = Merge(catalog);

        await Assert
            .That(
                result
                    .Report.Diagnostics.Single(static d => d.Code == OemCodes.InvalidCatalog)
                    .Location
            )
            .IsEqualTo(location);
    }

    [Test]
    public async Task A_long_unknown_key_is_cut_and_never_splits_a_surrogate_pair()
    {
        // 63 letters and an emoji: a cut at 64 characters would keep half of the pair.
        var key = new string('k', 63) + "\U0001F600" + "tail";
        var catalog = Catalog("orders", mount: null);
        catalog[key] = 1;

        var result = Merge(catalog);

        var location = result
            .Report.Diagnostics.Single(static d => d.Code == OemCodes.InvalidCatalog)
            .Location;
        await Assert.That(location).IsEqualTo("/" + new string('k', 63) + "...");
    }

    // A catalog with enum and union entries and closed uses is not refused by the schema walk.
    [Test]
    public async Task A_catalog_with_enum_union_and_closed_uses_entries_is_kept()
    {
        var catalog = Catalog("orders", "main/session");
        catalog["types"] = JsonNode.Parse(
            """
            [
              {"name":"Color","entry":"enum","underlying":"int32","members":[{"name":"red","value":0}]},
              {"name":"Shape","entry":"union","cases":[{"id":"item","type":"Item","tag":0}]},
              {"name":"Page","entry":"object","parameters":["T"],"members":[{"name":"items","type":"list<T>","position":0}]},
              {"name":"Item","entry":"object","parent":"Shape","members":[{"name":"id","type":"uuid","position":0}]}
            ]
            """u8
        );
        catalog["closedUses"] = new JsonArray("Page<int32>");

        var result = Merge(catalog);

        await Assert.That(result.Succeeded).IsTrue();
        await Assert.That(result.Catalog!["closedUses"]!.AsArray().Count).IsEqualTo(1);
        await Assert.That(result.Catalog["types"]!.AsArray().Count).IsEqualTo(4);
    }

    [Test]
    [Arguments("""{"format":"1.0","info":{},"services":[]}""", "/types")]
    [Arguments(
        """{"format":"1.0","info":{},"types":[],"services":[{"hubs":[],"operations":[]}]}""",
        "/services/0/id"
    )]
    [Arguments(
        """{"format":"1.0","info":{},"types":[],"services":[{"id":"a","mount":5,"hubs":[],"operations":[]}]}""",
        "/services/0/mount"
    )]
    public async Task A_catalog_that_a_plug_in_kind_returns_is_checked_by_the_engine(
        string catalog,
        string location
    )
    {
        var input = new MergeInput
        {
            ServiceId = "plug",
            Kind = BareCatalogKind.Name,
            Document = JsonNode.Parse(catalog)!.AsObject(),
        };

        var result = new MergeEngine(
            SampleDocuments.Options(),
            extraKinds: [new BareCatalogKind()]
        ).Merge([input]);

        await Assert.That(result.Succeeded).IsFalse();
        await Assert
            .That(
                result.Report.Diagnostics.Any(d =>
                    d.Code == OemCodes.InvalidCatalog && d.Location == location
                )
            )
            .IsTrue();
    }

    [Test]
    [Arguments("info")]
    [Arguments("types")]
    [Arguments("services")]
    public async Task A_missing_required_key_is_refused(string key)
    {
        var catalog = Catalog("orders", mount: null);
        catalog.Remove(key);

        var result = Merge(catalog);

        await Assert.That(result.Succeeded).IsFalse();
        var refusal = result.Report.Diagnostics.Single(static d =>
            d.Code == OemCodes.InvalidCatalog
        );
        await Assert.That(refusal.Location).IsEqualTo("/" + key);
    }

    [Test]
    [Arguments("types", "{}", "/types")]
    [Arguments("types", "[5]", "/types/0")]
    [Arguments("types", "[{\"id\":\"PingDto\"}]", "/types/0/name")] // a type without `name`
    [Arguments("types", "[{\"name\":7,\"entry\":\"object\"}]", "/types/0/name")]
    [Arguments("types", "[{\"name\":\"A\"}]", "/types/0/entry")]
    [Arguments("types", "[{\"name\":\"A\",\"entry\":7}]", "/types/0/entry")]
    [Arguments(
        "types",
        "[{\"name\":\"A\",\"entry\":\"object\",\"members\":{}}]",
        "/types/0/members"
    )]
    [Arguments(
        "types",
        "[{\"name\":\"A\",\"entry\":\"object\",\"members\":[{\"name\":1}]}]",
        "/types/0/members/0/name"
    )]
    [Arguments(
        "types",
        "[{\"name\":\"A\",\"entry\":\"object\",\"members\":[{\"name\":\"m\",\"type\":3}]}]",
        "/types/0/members/0/type"
    )]
    [Arguments(
        "types",
        "[{\"name\":\"A\",\"entry\":\"union\",\"cases\":[{\"id\":false}]}]",
        "/types/0/cases/0/id"
    )]
    [Arguments("info", "[]", "/info")]
    [Arguments("services", "[{\"id\":\"orders\",\"hubs\":[]}]", "/services/0/operations")]
    [Arguments(
        "services",
        "[{\"id\":\"orders\",\"hubs\":[{\"id\":\"h\",\"pattern\":\"h\"}],\"operations\":[]}]",
        "/services/0/hubs/0/operations"
    )]
    [Arguments("closedUses", "{}", "/closedUses")]
    [Arguments("closedUses", "[7]", "/closedUses")]
    [Arguments("services", "{}", "/services")]
    [Arguments("services", "[\"orders\"]", "/services/0")]
    [Arguments(
        "services",
        "[{\"id\":\"orders\",\"hubs\":{},\"operations\":[]}]",
        "/services/0/hubs"
    )]
    [Arguments(
        "services",
        "[{\"id\":\"orders\",\"hubs\":[],\"operations\":[7]}]",
        "/services/0/operations/0"
    )]
    [Arguments(
        "services",
        "[{\"id\":\"orders\",\"pattern\":7,\"hubs\":[],\"operations\":[]}]",
        "/services/0/pattern"
    )]
    [Arguments(
        "services",
        "[{\"id\":\"orders\",\"hubs\":[7],\"operations\":[]}]",
        "/services/0/hubs/0"
    )]
    [Arguments(
        "services",
        "[{\"id\":\"orders\",\"hubs\":[{\"id\":\"h\",\"pattern\":7,\"operations\":[]}],\"operations\":[]}]",
        "/services/0/hubs/0/pattern"
    )]
    [Arguments(
        "services",
        "[{\"id\":\"orders\",\"hubs\":[],\"operations\":[{\"name\":\"A\",\"pattern\":7}]}]",
        "/services/0/operations/0/pattern"
    )]
    [Arguments(
        "services",
        "[{\"id\":\"orders\",\"hubs\":[],\"operations\":[{\"name\":\"A\"}]}]",
        "/services/0/operations/0/pattern"
    )]
    [Arguments(
        "services",
        "[{\"id\":\"orders\",\"hubs\":[],\"operations\":[{\"name\":7,\"pattern\":\"x\"}]}]",
        "/services/0/operations/0/name"
    )]
    [Arguments(
        "services",
        "[{\"id\":\"orders\",\"hubs\":[{\"id\":\"h\",\"pattern\":\"h\",\"operations\":[{\"name\":{},\"pattern\":\"x\"}]}],\"operations\":[]}]",
        "/services/0/hubs/0/operations/0/name"
    )]
    public async Task A_member_the_catalog_schema_refuses_is_refused_and_never_skipped(
        string key,
        string value,
        string location
    )
    {
        var catalog = Catalog("orders", mount: null);
        catalog[key] = JsonNode.Parse(value);

        var result = Merge(catalog);

        await Assert.That(result.Succeeded).IsFalse();
        await Assert.That(result.Catalog).IsNull();
        await Assert
            .That(
                result.Report.Diagnostics.Any(d =>
                    d.Code == OemCodes.InvalidCatalog && d.Location == location
                )
            )
            .IsTrue();
    }

    [Test]
    [Arguments(7)]
    [Arguments(null)]
    public async Task A_service_id_that_is_not_a_string_is_a_diagnostic_and_not_an_exception(
        int? id
    )
    {
        var catalog = Catalog("orders", mount: null);
        catalog["services"]![0]!["id"] = id;

        var result = Merge(catalog);

        await Assert.That(result.Succeeded).IsFalse();
        await Assert
            .That(
                result.Report.Diagnostics.Any(static d =>
                    d.Code == OemCodes.InvalidCatalog && d.Location == "/services/0/id"
                )
            )
            .IsTrue();
    }

    [Test]
    public async Task A_service_id_outside_the_grammar_is_shown_cut_and_escaped()
    {
        var catalog = Catalog("orders", mount: null);
        catalog["services"]![0]!["id"] = new string('A', 10_000) + "‮\n";

        var result = Merge(catalog);

        var refusal = result.Report.Diagnostics.Single(static d => d.Code == OemCodes.IdGrammar);
        await Assert.That(refusal.Message.Length).IsLessThan(300);
        await Assert.That(refusal.Message.Contains('\n', StringComparison.Ordinal)).IsFalse();
        await Assert.That(refusal.Message.Contains('‮', StringComparison.Ordinal)).IsFalse();
    }

    [Test]
    [Arguments("orders", "orders/ping", "ping", null)] // duplicate-mount.equals-a-rest-path
    [Arguments("orders", "ORDERS/Ping", "ping", null)]
    [Arguments("orders", "orders/p", "p-ws", null)] // the -ws route of a mount
    [Arguments("orders", "orders/room/hello", "hello", "room")] // an operation of a hub
    [Arguments(null, "ping", "ping", null)] // no service pattern
    public async Task A_mount_or_its_ws_route_that_is_the_rest_path_of_an_operation_is_refused(
        string? servicePattern,
        string mount,
        string operationPattern,
        string? hubPattern
    )
    {
        var diagnostics = new List<MergeDiagnostic>();
        CatalogMerger.Merge(
            [
                new NormalizedDocument
                {
                    ServiceId = "orders",
                    Kind = DocumentKindNames.OpenTransport,
                    Catalog = WithOperation(mount, servicePattern, operationPattern, hubPattern),
                    Destination = "orders",
                    MountPrefix = "/orders",
                    Mounts = [],
                    Diagnostics = [],
                },
            ],
            SampleDocuments.Options(),
            diagnostics
        );

        var refusal = diagnostics.Single(static d => d.Code == OemCodes.DuplicateMount);
        await Assert.That(refusal.Location).IsEqualTo("/services/0/mount");
    }

    [Test]
    public async Task A_mount_that_is_the_rest_path_of_an_operation_of_another_source_is_refused()
    {
        var result = new MergeEngine(SampleDocuments.Options()).Merge([
            Input("orders", WithOperation(null, "orders", "ping", null)),
            Input("notes", Catalog("notes", "orders/ping")),
        ]);

        await Assert.That(result.Succeeded).IsFalse();
        var refusal = result.Report.Diagnostics.Single(static d =>
            d.Code == OemCodes.DuplicateMount
        );
        await Assert.That(refusal.SourceA).IsEqualTo("orders");
        await Assert.That(refusal.SourceB).IsEqualTo("notes");
    }

    // Every composed path counts, whatever the transports: the validator keys the rule on the path
    // of an operation, and a session-only operation keeps its path as its key (OT-CAT-061).
    [Test]
    public async Task A_mount_that_is_the_path_of_a_session_only_operation_is_refused()
    {
        var catalog = WithOperation("orders/ping", "orders", "ping", null);
        catalog["services"]![0]!["operations"]![0]!["transports"] = new JsonArray(
            "websocket",
            "webtransport"
        );

        var diagnostics = new List<MergeDiagnostic>();
        CatalogMerger.Merge(
            [
                new NormalizedDocument
                {
                    ServiceId = "orders",
                    Kind = DocumentKindNames.OpenTransport,
                    Catalog = catalog,
                    Destination = "orders",
                    MountPrefix = "/orders",
                    Mounts = [],
                    Diagnostics = [],
                },
            ],
            SampleDocuments.Options(),
            diagnostics
        );

        await Assert.That(diagnostics.Any(static d => d.Code == OemCodes.DuplicateMount)).IsTrue();
    }

    // Case is folded for ASCII only: a dotless i is not an i, so this is no collision.
    [Test]
    public async Task A_mount_is_not_joined_to_a_path_by_a_culture_rule()
    {
        var diagnostics = new List<MergeDiagnostic>();
        CatalogMerger.Merge(
            [
                new NormalizedDocument
                {
                    ServiceId = "orders",
                    Kind = DocumentKindNames.OpenTransport,
                    Catalog = WithOperation("orders/info", "orders", "\u0131nfo", null),
                    Destination = "orders",
                    MountPrefix = "/orders",
                    Mounts = [],
                    Diagnostics = [],
                },
            ],
            SampleDocuments.Options(),
            diagnostics
        );

        await Assert.That(diagnostics.Any(static d => d.Code == OemCodes.DuplicateMount)).IsFalse();
    }

    [Test]
    public async Task A_mount_beside_but_not_equal_to_a_rest_path_is_kept()
    {
        var result = Merge(WithOperation("orders/pings", "orders", "ping", null));

        await Assert.That(result.Succeeded).IsTrue();
    }

    // The location of an unknown key is text for a reader: a control or bidirectional character in
    // the key is written as \uXXXX, so the key cannot end the line or reorder it.
    [Test]
    [Arguments("a\nb", "/a\\u000ab")]
    [Arguments("a\u202eb", "/a\\u202eb")]
    [Arguments("a\u2028b", "/a\\u2028b")]
    public async Task The_location_of_an_unknown_key_has_no_control_or_bidirectional_character(
        string key,
        string location
    )
    {
        var catalog = Catalog("orders", mount: null);
        catalog[key] = 1;

        var result = Merge(catalog);

        await Assert
            .That(
                result
                    .Report.Diagnostics.Single(static d => d.Code == OemCodes.InvalidCatalog)
                    .Location
            )
            .IsEqualTo(location);
    }

    // OT-CAT-071: a pattern of a service, a hub or an operation has at most 8,192 code points (a
    // surrogate pair is one), at its key; the refusal vectors are schema.*-pattern-one-over.
    [Test]
    [Arguments("service", 8192, true)]
    [Arguments("service", 8193, false)]
    [Arguments("hub", 8192, true)]
    [Arguments("hub", 8193, false)]
    [Arguments("operation", 8192, true)]
    [Arguments("operation", 8193, false)]
    [Arguments("hub-operation", 8193, false)]
    public async Task A_pattern_over_8192_code_points_is_refused_at_its_key(
        string owner,
        int length,
        bool accepted
    )
    {
        var pattern = new string('a', length);
        var catalog = Catalog("orders", mount: null);
        var service = catalog["services"]![0]!.AsObject();
        var operation = new JsonObject { ["name"] = "Op", ["pattern"] = "" };
        var expected = "";
        switch (owner)
        {
            case "service":
                service["pattern"] = pattern;
                expected = "/services/0/pattern";
                break;
            case "hub":
                service["hubs"] = new JsonArray(
                    new JsonObject
                    {
                        ["id"] = "h",
                        ["pattern"] = pattern,
                        ["operations"] = new JsonArray(operation),
                    }
                );
                expected = "/services/0/hubs/0/pattern";
                break;
            case "operation":
                operation["pattern"] = pattern;
                service["operations"] = new JsonArray(operation);
                expected = "/services/0/operations/0/pattern";
                break;
            default:
                operation["pattern"] = pattern;
                service["hubs"] = new JsonArray(
                    new JsonObject
                    {
                        ["id"] = "h",
                        ["pattern"] = "h",
                        ["operations"] = new JsonArray(operation),
                    }
                );
                expected = "/services/0/hubs/0/operations/0/pattern";
                break;
        }

        var result = Merge(catalog);

        await Assert
            .That(
                result.Report.Diagnostics.Any(d =>
                    d.Code == OemCodes.InvalidCatalog && d.Location == expected
                )
            )
            .IsEqualTo(!accepted);
    }

    [Test]
    public async Task A_surrogate_pair_in_a_pattern_counts_as_one_code_point()
    {
        // 8,192 pairs are 8,192 code points (16,384 UTF-16 code units): kept; 8,193 pairs are over.
        var catalog = Catalog("orders", mount: null);
        catalog["services"]![0]!["pattern"] = string.Concat(Enumerable.Repeat("\U0001F600", 8192));
        var keptDiags = new List<MergeDiagnostic>();
        CatalogSchema.Check(catalog, "orders", keptDiags);
        catalog["services"]![0]!["pattern"] = string.Concat(Enumerable.Repeat("\U0001F600", 8193));
        var overDiags = new List<MergeDiagnostic>();
        CatalogSchema.Check(catalog, "orders", overDiags);

        await Assert.That(keptDiags.Any(static d => d.Code == OemCodes.InvalidCatalog)).IsFalse();
        await Assert.That(overDiags.Any(static d => d.Code == OemCodes.InvalidCatalog)).IsTrue();
    }

    // A hostile catalog may be refused once per array entry: the report lists the first
    // CatalogSchema.MAX_LISTED and counts the rest in one closing diagnostic, and the merge is
    // refused all the same.
    [Test]
    public async Task The_refusals_of_one_catalog_are_capped_and_the_rest_counted()
    {
        var catalog = Catalog("orders", mount: null);
        var entries = new JsonArray();
        for (var i = 0; i < 1_000; i++)
        {
            entries.Add(JsonValue.Create(i));
        }

        catalog["types"] = entries;

        var result = Merge(catalog);

        await Assert.That(result.Succeeded).IsFalse();
        var refusals = result
            .Report.Diagnostics.Where(static d => d.Code == OemCodes.InvalidCatalog)
            .ToArray();
        await Assert.That(refusals.Length).IsEqualTo(CatalogSchema.MAX_LISTED + 1);
        await Assert.That(refusals[0].Location).IsEqualTo("/types/0");
        await Assert.That(refusals[^1].Location).IsEqualTo("/");
        await Assert
            .That(refusals[^1].Message)
            .IsEqualTo("900 further refusals of this catalog are not listed.");
    }

    // Finding 7: singular phrasing when exactly 1 refusal exceeds MAX_LISTED.
    [Test]
    public async Task One_extra_catalog_refusal_uses_singular_phrasing()
    {
        var catalog = Catalog("orders", mount: null);
        var entries = new JsonArray();
        for (var i = 0; i < CatalogSchema.MAX_LISTED + 1; i++)
        {
            entries.Add(JsonValue.Create(i));
        }

        catalog["types"] = entries;
        var result = Merge(catalog);

        var refusals = result
            .Report.Diagnostics.Where(static d => d.Code == OemCodes.InvalidCatalog)
            .ToArray();
        await Assert.That(refusals.Length).IsEqualTo(CatalogSchema.MAX_LISTED + 1);
        await Assert
            .That(refusals[^1].Message)
            .IsEqualTo("1 further refusal of this catalog is not listed.");
    }

    // Finding 3: RouteKey must not collapse placeholders across '/' and must stay linear on 8,192 '{'.
    [Test]
    public async Task RouteKey_does_not_collapse_across_segments_and_stays_linear_on_unclosed_braces()
    {
        var first = WithOperation(null, "a", "{x/y}/b", null);
        first["services"]![0]!["id"] = "first";
        var second = WithOperation(null, "a", "{z}/b", null);
        second["services"]![0]!["id"] = "second";

        var distinctDiagnostics = new List<MergeDiagnostic>();
        CatalogMerger.Merge(
            [
                new NormalizedDocument
                {
                    ServiceId = "first",
                    Kind = DocumentKindNames.OpenTransport,
                    Catalog = first,
                    Destination = "first",
                    MountPrefix = "/first",
                    Mounts = [],
                    Diagnostics = [],
                },
                new NormalizedDocument
                {
                    ServiceId = "second",
                    Kind = DocumentKindNames.OpenTransport,
                    Catalog = second,
                    Destination = "second",
                    MountPrefix = "/second",
                    Mounts = [],
                    Diagnostics = [],
                },
            ],
            SampleDocuments.Options(),
            distinctDiagnostics
        );
        await Assert
            .That(distinctDiagnostics.Any(static d => d.Code == OemCodes.CatalogPathConflict))
            .IsFalse();

        var manyBraces = WithOperation(null, null, new string('{', 8192), null);
        manyBraces["services"]![0]!["id"] = "braces";
        var braceDiagnostics = new List<MergeDiagnostic>();
        var linear = CatalogMerger.Merge(
            [
                new NormalizedDocument
                {
                    ServiceId = "braces",
                    Kind = DocumentKindNames.OpenTransport,
                    Catalog = manyBraces,
                    Destination = "braces",
                    MountPrefix = "/braces",
                    Mounts = [],
                    Diagnostics = [],
                },
            ],
            SampleDocuments.Options(),
            braceDiagnostics
        );
        await Assert.That(linear).IsNotNull();
        await Assert.That(braceDiagnostics).IsEmpty();
    }

    // Finding 11 & R3 Should 3: Programmatically built deeply nested JsonNode is refused iteratively
    // with OEM1009 via Merge(IReadOnlyList<MergeInput>) and OEM1120 via OpenTransportDocumentKind.Normalize.
    [Test]
    public async Task Deeply_nested_catalog_JsonNode_is_refused_without_stack_overflow()
    {
        var catalog = BuildDeepCatalog(depth: 20_000);

        var result = Merge(catalog);
        await Assert.That(result.Succeeded).IsFalse();
        await Assert
            .That(result.Report.Diagnostics.Any(static d => d.Code == OemCodes.NestingTooDeep))
            .IsTrue();

        var kindResult = new OpenTransportDocumentKind().Normalize(
            new SourceDocument
            {
                ServiceId = "orders",
                Kind = DocumentKindNames.OpenTransport,
                Root = catalog,
            },
            SampleDocuments.Options()
        );
        await Assert.That(kindResult.Catalog).IsNull();
        await Assert
            .That(kindResult.Diagnostics.Any(static d => d.Code == OemCodes.InvalidCatalog))
            .IsTrue();
    }

    private static JsonObject BuildDeepCatalog(int depth)
    {
        var catalog = Catalog("orders", mount: null);
        var leaf = new JsonObject();
        var current = leaf;
        for (var i = 0; i < depth; i++)
        {
            var next = new JsonObject();
            current["n"] = next;
            current = next;
        }

        catalog["info"] = leaf;
        return catalog;
    }

    // Finding 17: Type-name ASCII case collision across fragments carries the fragment prefix.
    [Test]
    public async Task Type_name_case_collision_includes_fragment_prefix()
    {
        var first = Catalog("first", mount: null);
        first["types"] = new JsonArray(
            new JsonObject
            {
                ["name"] = "Item",
                ["entry"] = "object",
                ["members"] = new JsonArray(),
            }
        );
        var second = Catalog("second", mount: null);
        second["types"] = new JsonArray(
            new JsonObject
            {
                ["name"] = "item",
                ["entry"] = "object",
                ["members"] = new JsonArray(),
            }
        );

        var diagnostics = new List<MergeDiagnostic>();
        CatalogMerger.Merge(
            [
                new NormalizedDocument
                {
                    ServiceId = "first",
                    Kind = DocumentKindNames.OpenTransport,
                    Catalog = first,
                    Destination = "first",
                    MountPrefix = "/first",
                    Mounts = [],
                    Diagnostics = [],
                },
                new NormalizedDocument
                {
                    ServiceId = "second",
                    Kind = DocumentKindNames.OpenTransport,
                    Catalog = second,
                    Destination = "second",
                    MountPrefix = "/second",
                    Mounts = [],
                    Diagnostics = [],
                },
            ],
            SampleDocuments.Options(),
            diagnostics
        );

        var refusal = diagnostics.Single(static d => d.Code == OemCodes.IdGrammar);
        await Assert.That(refusal.Location).IsEqualTo("/1/types/0/name");
    }

    // Findings 4 & 5: Shown bounds huge strings and arrays without full serialization, and
    // CheckNumbers rejects oversized digit literals and caps long diagnostic pointers.
    [Test]
    public async Task Shown_and_CheckNumbers_stay_bounded_on_large_inputs()
    {
        var shownString = CatalogSchema.Shown(JsonValue.Create(new string('a', 1_000_000)));
        await Assert.That(shownString.Length).IsLessThanOrEqualTo(67);
        await Assert.That(shownString.EndsWith("...", StringComparison.Ordinal)).IsTrue();

        var bigArray = new JsonArray();
        for (var i = 0; i < 10_000; i++)
        {
            bigArray.Add(i);
        }

        var shownArray = CatalogSchema.Shown(bigArray);
        await Assert.That(shownArray.Length).IsLessThanOrEqualTo(67);
        await Assert.That(shownArray.EndsWith("...", StringComparison.Ordinal)).IsTrue();

        var hugeNumberJson = "1" + new string('0', 100_000);
        var midNumberJson = "1" + new string('0', 50);
        var catalog = Catalog("orders", mount: null);
        // R2 Should 3: exercise writer reuse across valid, 41..4096-byte, >4096-byte (aborted), and
        // subsequent non-canonical numbers in a single CheckNumbers walk.
        catalog["info"] = new JsonObject
        {
            ["ok"] = 42,
            ["mid"] = JsonNode.Parse(midNumberJson),
            ["big"] = JsonNode.Parse(hugeNumberJson),
            ["after"] = JsonNode.Parse("1.5"u8),
        };

        var result = Merge(catalog);
        await Assert.That(result.Succeeded).IsFalse();
        var numRefusals = result
            .Report.Diagnostics.Where(static d => d.Code == OemCodes.InvalidCatalog)
            .Select(static d => d.Location)
            .ToArray();
        await Assert.That(numRefusals).IsEquivalentTo(["/info/mid", "/info/big", "/info/after"]);

        // R2 Should 2: Shown handles very deep JsonNode iteratively without stack overflow or throwing.
        var deep = new JsonObject();
        var cursor = deep;
        for (var i = 0; i < 20_000; i++)
        {
            var next = new JsonObject();
            cursor["a"] = next;
            cursor = next;
        }

        var shownDeep = CatalogSchema.Shown(deep);
        await Assert.That(shownDeep.Length).IsLessThanOrEqualTo(67);
        await Assert.That(shownDeep.EndsWith("...", StringComparison.Ordinal)).IsTrue();

        // R2 Nit 4: CheckNumbers caps pointers at 256 chars without splitting a surrogate pair.
        var longPathCatalog = Catalog("orders", mount: null);
        // Build nested keys so the final segment has a surrogate pair straddling index 255/256.
        // "/info" (5) + 4 * ("/" + 60 'k') (244) = 249 chars; next segment is "/" + "aaaaaa" (7 -> index 255) + "\U0001F600" (index 256..257)
        // Make surrogate pair sit at index 255..256: 249 + 1 ('/') + 5 ('a') = 255, then high surrogate at 255, low at 256!
        var infoObj = new JsonObject();
        var walkObj = infoObj;
        for (var i = 0; i < 4; i++)
        {
            var child = new JsonObject();
            walkObj[new string('k', 60)] = child;
            walkObj = child;
        }

        walkObj["aaaaa\U0001F600tail"] = JsonNode.Parse("1.5"u8);
        longPathCatalog["info"] = infoObj;
        var longPathResult = Merge(longPathCatalog);
        await Assert.That(longPathResult.Succeeded).IsFalse();
        var capped = longPathResult.Report.Diagnostics.Single(static d =>
            d.Code == OemCodes.InvalidCatalog
        );
        await Assert.That(capped.Location.EndsWith("...", StringComparison.Ordinal)).IsTrue();
        await Assert.That(capped.Location.EndsWith("....", StringComparison.Ordinal)).IsFalse();
        await Assert.That(capped.Location.Length).IsEqualTo(255 + 3);
        var prefix = capped.Location[..^3];
        await Assert.That(char.IsHighSurrogate(prefix[^1])).IsFalse();
        var reportLocation = longPathResult.Report.ToJson()["diagnostics"]![0]![
            "location"
        ]!.GetValue<string>();
        await Assert.That(reportLocation).IsEqualTo(capped.Location);
    }

    // R2 Should 1: OpenTransportDocumentKind passes options.MaxNestingDepth to CatalogSchema.Check,
    // and StrictJsonParser clamps programmatic MaxNestingDepth to MergeConfiguration.MAX_NESTING_DEPTH.
    [Test]
    public async Task OpenTransportDocumentKind_honors_MaxNestingDepth_and_StrictJsonParser_clamps_it()
    {
        var catalog = Catalog("orders", mount: null);
        var root = new JsonObject();
        var cur = root;
        for (var i = 0; i < 15; i++)
        {
            var next = new JsonObject();
            cur["n"] = next;
            cur = next;
        }

        catalog["info"] = root;
        var tightOptions = new MergeOptions
        {
            Title = "t",
            Version = "1.0.0",
            MaxNestingDepth = 10,
        };
        var kindResult = new OpenTransportDocumentKind().Normalize(
            new SourceDocument
            {
                ServiceId = "orders",
                Kind = DocumentKindNames.OpenTransport,
                Root = catalog,
            },
            tightOptions
        );
        await Assert.That(kindResult.Catalog).IsNull();
        await Assert
            .That(kindResult.Diagnostics.Any(static d => d.Code == OemCodes.InvalidCatalog))
            .IsTrue();

        var result = new MergeEngine(tightOptions).Merge([Input("orders", catalog)]);
        await Assert.That(result.Succeeded).IsFalse();
        await Assert
            .That(result.Report.Diagnostics.Any(static d => d.Code == OemCodes.NestingTooDeep))
            .IsTrue();

        var hugeOptions = new MergeOptions
        {
            Title = "t",
            Version = "1.0.0",
            MaxNestingDepth = 5000,
        };
        var deepJson = new string('[', 1005) + new string(']', 1005);
        var ex = await Assert
            .That(() =>
                OpenEndpoints.Merge.Json.StrictJsonParser.Parse(deepJson, hugeOptions, "deep.json")
            )
            .Throws<OpenEndpoints.Merge.Json.MergeParseException>();
        await Assert.That(ex!.Diagnostic.Code).IsEqualTo(OemCodes.NestingTooDeep);
        await Assert.That(ex.Diagnostic.Message).Contains("1000", StringComparison.Ordinal);
    }

    // R3 Nit 1: OEM1107 and OEM1108 bound and escape conflicting type names and service ids.
    [Test]
    public async Task Conflict_diagnostics_bound_and_escape_type_name_and_service_id()
    {
        var evilType = "Type\n\u202e" + new string('A', 200);
        var first = Catalog("first", mount: null);
        first["types"] = new JsonArray(
            new JsonObject
            {
                ["name"] = evilType,
                ["entry"] = "object",
                ["members"] = new JsonArray(new JsonObject { ["name"] = "a", ["type"] = "int32" }),
            }
        );
        var second = Catalog("second", mount: null);
        second["types"] = new JsonArray(
            new JsonObject
            {
                ["name"] = evilType,
                ["entry"] = "object",
                ["members"] = new JsonArray(new JsonObject { ["name"] = "a", ["type"] = "string" }),
            }
        );

        var typeDiagnostics = new List<MergeDiagnostic>();
        CatalogMerger.Merge(
            [
                new NormalizedDocument
                {
                    ServiceId = "first",
                    Kind = DocumentKindNames.OpenTransport,
                    Catalog = first,
                    Destination = "first",
                    MountPrefix = "/first",
                    Mounts = [],
                    Diagnostics = [],
                },
                new NormalizedDocument
                {
                    ServiceId = "second",
                    Kind = DocumentKindNames.OpenTransport,
                    Catalog = second,
                    Destination = "second",
                    MountPrefix = "/second",
                    Mounts = [],
                    Diagnostics = [],
                },
            ],
            SampleDocuments.Options(),
            typeDiagnostics
        );
        var typeConflict = typeDiagnostics.Single(static d =>
            d.Code == OemCodes.CatalogTypeConflict
        );
        await Assert.That(typeConflict.Message.Length).IsLessThan(200);
        await Assert.That(typeConflict.Message.Contains('\n', StringComparison.Ordinal)).IsFalse();
        await Assert
            .That(typeConflict.Message.Contains('\u202e', StringComparison.Ordinal))
            .IsFalse();
        await Assert.That(typeConflict.Message).Contains("\\u000a", StringComparison.Ordinal);
        await Assert.That(typeConflict.Message).Contains("\\u202e", StringComparison.Ordinal);

        var longServiceId = "s" + new string('a', 200);
        var svcFirst = Catalog(longServiceId, mount: null);
        svcFirst["services"]![0]!["pattern"] = "p1";
        var svcSecond = Catalog(longServiceId, mount: null);
        svcSecond["services"]![0]!["pattern"] = "p2";
        var svcResult = new MergeEngine(SampleDocuments.Options()).Merge([
            Input("first", svcFirst),
            Input("second", svcSecond),
        ]);
        var svcConflict = svcResult.Report.Diagnostics.Single(static d =>
            d.Code == OemCodes.CatalogServiceConflict
        );
        await Assert.That(svcConflict.Message.Length).IsLessThan(200);
        await Assert.That(svcConflict.Message).Contains("...", StringComparison.Ordinal);
    }

    // R3 Nit 2, R4 Findings 1/3/4, R5 S1/S2/N1/N2: Non-finite floats (including boxed
    // JsonValueCustomized<object>), unsealed Uri subclasses, composite/undefined JsonElement values,
    // and multi-MB JsonElement strings are handled safely in MergeEngine, CatalogSchema.Check, and
    // CatalogSchema.Shown.
    [Test]
    public async Task Non_finite_floats_and_deep_JsonElement_are_handled_safely_in_Check_and_Shown()
    {
        var resolverOptions = new System.Text.Json.JsonSerializerOptions
        {
            MaxDepth = 256,
            TypeInfoResolver =
                new System.Text.Json.Serialization.Metadata.DefaultJsonTypeInfoResolver(),
        };
        var objTypeInfo = resolverOptions.GetTypeInfo<object>();
        var uriTypeInfo = resolverOptions.GetTypeInfo<Uri>();
        var elTypeInfo = resolverOptions.GetTypeInfo<System.Text.Json.JsonElement>();

        var catalog = Catalog("orders", mount: null);
        catalog["info"] = new JsonObject
        {
            ["d"] = JsonValue.Create(double.NaN),
            ["f"] = JsonValue.Create(float.PositiveInfinity),
            ["h"] = JsonValue.Create(Half.NaN),
            ["boxedNan"] = JsonValue.Create<object>(double.NaN, objTypeInfo),
        };

        // MergeEngine.Merge refuses non-finite floats before DeepClone with OEM1004.
        var mergeResult = Merge(catalog);
        await Assert.That(mergeResult.Succeeded).IsFalse();
        await Assert
            .That(mergeResult.Report.Diagnostics.Any(static d => d.Code == OemCodes.InvalidJson))
            .IsTrue();

        // OpenTransportDocumentKind.Normalize (CatalogSchema.Check) emits per-field OEM1120.
        var kindNan = new OpenTransportDocumentKind().Normalize(
            new SourceDocument
            {
                ServiceId = "orders",
                Kind = DocumentKindNames.OpenTransport,
                Root = catalog,
            },
            SampleDocuments.Options()
        );
        await Assert.That(kindNan.Catalog).IsNull();
        var locations = kindNan
            .Diagnostics.Where(static d => d.Code == OemCodes.InvalidCatalog)
            .Select(static d => d.Location)
            .ToArray();
        await Assert
            .That(locations)
            .IsEquivalentTo(["/info/d", "/info/f", "/info/h", "/info/boxedNan"]);

        await Assert
            .That(CatalogSchema.Shown(JsonValue.Create(double.NaN)))
            .IsEqualTo("\"\\u003Cnon-finite\\u003E\"");
        await Assert
            .That(CatalogSchema.Shown(JsonValue.Create(float.PositiveInfinity)))
            .IsEqualTo("\"\\u003Cnon-finite\\u003E\"");
        await Assert
            .That(CatalogSchema.Shown(JsonValue.Create(Half.NaN)))
            .IsEqualTo("\"\\u003Cnon-finite\\u003E\"");
        await Assert
            .That(CatalogSchema.Shown(JsonValue.Create<object>(double.NaN, objTypeInfo)))
            .IsEqualTo("\"\\u003Cnon-finite\\u003E\"");

        // R5 S2: Unsealed Uri subclasses (absolute and relative) are refused everywhere and shown as <value>.
        foreach (
            var customUri in new Uri[]
            {
                new CustomCatalogUri("https://example.com/a", UriKind.Absolute),
                new CustomCatalogUri("/relative/path", UriKind.Relative),
            }
        )
        {
            var customUriNode = JsonValue.Create(customUri, uriTypeInfo);
            await Assert.That(CatalogSchema.Shown(customUriNode)).IsEqualTo("<value>");

            var uriCatalog = Catalog("orders", mount: null);
            uriCatalog["info"] = new JsonObject
            {
                ["u"] = JsonValue.Create(customUri, uriTypeInfo),
            };
            var uriMerge = Merge(uriCatalog);
            await Assert.That(uriMerge.Succeeded).IsFalse();
            await Assert
                .That(uriMerge.Report.Diagnostics.Any(static d => d.Code == OemCodes.InvalidJson))
                .IsTrue();

            var uriKind = new OpenTransportDocumentKind().Normalize(
                new SourceDocument
                {
                    ServiceId = "orders",
                    Kind = DocumentKindNames.OpenTransport,
                    Root = uriCatalog,
                },
                SampleDocuments.Options()
            );
            await Assert.That(uriKind.Catalog).IsNull();
            await Assert
                .That(
                    uriKind.Diagnostics.Any(static d =>
                        d.Code == OemCodes.InvalidCatalog && d.Location == "/info/u"
                    )
                )
                .IsTrue();
        }

        // R5 N2: Verify .NET 11 rejects Object/Array JsonElement in JsonValue.Create(el, elTypeInfo),
        // and cover JsonArray.Create(deepElement), JsonValueCustomized<object> (deep + composite box),
        // and Undefined default(JsonElement).
        using var objDoc = System.Text.Json.JsonDocument.Parse("""{"k":"v"}""");
        using var doc = System.Text.Json.JsonDocument.Parse(
            new string('[', 200) + new string(']', 200),
            new System.Text.Json.JsonDocumentOptions { MaxDepth = 256 }
        );
        await Assert
            .That(() => JsonValue.Create(objDoc.RootElement.Clone(), elTypeInfo))
            .Throws<InvalidOperationException>();
        await Assert
            .That(() => JsonValue.Create(doc.RootElement.Clone(), elTypeInfo))
            .Throws<InvalidOperationException>();

        var deepArrayFromElement = JsonArray.Create(doc.RootElement.Clone());
        var shownElem = CatalogSchema.Shown(deepArrayFromElement);
        await Assert.That(shownElem).Contains("...", StringComparison.Ordinal);

        var nested = (object)1;
        for (var i = 0; i < 200; i++)
        {
            nested = new[] { nested };
        }

        var deepCustomValue = JsonValue.Create(nested, objTypeInfo);
        await Assert.That(CatalogSchema.Shown(deepCustomValue)).IsEqualTo("<value>");

        var compositeBoxValue = JsonValue.Create<object>(
            new CatalogElementBox(objDoc.RootElement.Clone()),
            objTypeInfo
        );
        await Assert.That(CatalogSchema.Shown(compositeBoxValue)).IsEqualTo("<value>");

        var undefinedElement = JsonValue.Create(default(System.Text.Json.JsonElement), elTypeInfo);
        await Assert.That(CatalogSchema.Shown(undefinedElement)).IsEqualTo("<value>");

        // R4 Nit 2: Multi-MB Uri in Shown is sliced O(1) without serializing the full string.
        var hugeUri = new Uri("https://example.com/" + new string('a', 2_000_000));
        var shownUri = CatalogSchema.Shown(JsonValue.Create(hugeUri));
        await Assert.That(shownUri.Length).IsLessThanOrEqualTo(67);
        await Assert
            .That(shownUri.StartsWith("\"https://example.com/a", StringComparison.Ordinal))
            .IsTrue();
        await Assert.That(shownUri.EndsWith("...", StringComparison.Ordinal)).IsTrue();

        // R5 N1: Multi-MB JsonElement-backed string (top-level and inside JsonArray, with escapes
        // and surrogate pairs) is sliced O(1) from raw UTF-8 without materializing the full string.
        var hugeJsonStringText =
            "\"line1\\n\\\"quoted\\\"\\uD83D\\uDE00\U0001F600" + new string('z', 2_000_000) + "\"";
        using var hugeStrDoc = System.Text.Json.JsonDocument.Parse(hugeJsonStringText);
        var hugeStrNode = JsonValue.Create(hugeStrDoc.RootElement.Clone());
        var shownHugeStr = CatalogSchema.Shown(hugeStrNode);
        await Assert.That(shownHugeStr.Length).IsLessThanOrEqualTo(67);
        await Assert.That(shownHugeStr.EndsWith("...", StringComparison.Ordinal)).IsTrue();
        await Assert.That(shownHugeStr).Contains("\\n", StringComparison.Ordinal);
        await Assert.That(shownHugeStr).Contains("\\u0022quoted\\u0022", StringComparison.Ordinal);
        await Assert.That(char.IsHighSurrogate(shownHugeStr[^4])).IsFalse();

        var hugeStrInArray = new JsonArray(JsonValue.Create(hugeStrDoc.RootElement.Clone()));
        var shownHugeArray = CatalogSchema.Shown(hugeStrInArray);
        await Assert.That(shownHugeArray.Length).IsLessThanOrEqualTo(67);
        await Assert
            .That(shownHugeArray.StartsWith("[\"line1\\n", StringComparison.Ordinal))
            .IsTrue();
        await Assert.That(shownHugeArray.EndsWith("...", StringComparison.Ordinal)).IsTrue();

        // R4 Finding 1: CatalogSchema.Check refuses non-scalar JsonValueCustomized<object>,
        // composite wrapper, and Undefined JsonElement with OEM1120 without calling GetValueKind().
        var nonScalarCatalog = Catalog("orders", mount: null);
        nonScalarCatalog["info"] = new JsonObject
        {
            ["custom"] = JsonValue.Create(nested, objTypeInfo),
            ["box"] = JsonValue.Create<object>(
                new CatalogElementBox(objDoc.RootElement.Clone()),
                objTypeInfo
            ),
            ["undef"] = JsonValue.Create(default(System.Text.Json.JsonElement), elTypeInfo),
        };
        var kindCheck = new OpenTransportDocumentKind().Normalize(
            new SourceDocument
            {
                ServiceId = "orders",
                Kind = DocumentKindNames.OpenTransport,
                Root = nonScalarCatalog,
            },
            SampleDocuments.Options()
        );
        await Assert.That(kindCheck.Catalog).IsNull();
        var nonScalarLocations = kindCheck
            .Diagnostics.Where(static d => d.Code == OemCodes.InvalidCatalog)
            .Select(static d => d.Location)
            .ToArray();
        await Assert
            .That(nonScalarLocations)
            .IsEquivalentTo(["/info/custom", "/info/box", "/info/undef"]);
    }

    // R6 S2 & N1: Boxed JsonElement number and boxed string in CatalogSchema.Check, plus multi-MB
    // JsonElement format and pattern short-circuit without materializing multi-MB strings.
    [Test]
    public async Task Boxed_JsonElement_number_boxed_string_and_multi_MB_format_or_pattern_are_handled_in_O1()
    {
        var resolverOptions = new System.Text.Json.JsonSerializerOptions
        {
            TypeInfoResolver =
                new System.Text.Json.Serialization.Metadata.DefaultJsonTypeInfoResolver(),
        };
        var objTypeInfo = resolverOptions.GetTypeInfo<object>();

        using var bigNumDoc = System.Text.Json.JsonDocument.Parse("1" + new string('0', 50));
        var catalog = Catalog("orders", mount: null);
        catalog["info"] = new JsonObject
        {
            ["bigNum"] = JsonValue.Create<object>(bigNumDoc.RootElement.Clone(), objTypeInfo),
            ["bigStr"] = JsonValue.Create<object>(new string('a', 2_000_000), objTypeInfo),
        };
        var checkResult = new OpenTransportDocumentKind().Normalize(
            new SourceDocument
            {
                ServiceId = "orders",
                Kind = DocumentKindNames.OpenTransport,
                Root = catalog,
            },
            SampleDocuments.Options()
        );
        await Assert.That(checkResult.Catalog).IsNull();
        var numDiag = checkResult.Diagnostics.Single(static d => d.Code == OemCodes.InvalidCatalog);
        await Assert.That(numDiag.Location).IsEqualTo("/info/bigNum");

        var hugeFormatJson =
            "{\"format\":\"1.0"
            + new string('x', 2_000_000)
            + "\",\"info\":{},\"types\":[],\"services\":[]}";
        var hugeFormatDoc = (JsonObject)JsonNode.Parse(hugeFormatJson)!;
        var formatResult = new OpenTransportDocumentKind().Normalize(
            new SourceDocument
            {
                ServiceId = "orders",
                Kind = DocumentKindNames.OpenTransport,
                Root = hugeFormatDoc,
            },
            SampleDocuments.Options()
        );
        await Assert.That(formatResult.Catalog).IsNull();
        var formatDiag = formatResult.Diagnostics.Single(static d =>
            d.Code == OemCodes.CatalogFormat
        );
        await Assert.That(formatDiag.Location).IsEqualTo("/format");
        await Assert.That(formatDiag.Message.Length).IsLessThan(200);
        await Assert.That(formatDiag.Message).Contains("...", StringComparison.Ordinal);

        var hugePatternJson =
            "{\"format\":\"1.0\",\"info\":{},\"types\":[],\"services\":[{\"id\":\"orders\",\"pattern\":\""
            + new string('a', 200_000)
            + "\",\"hubs\":[],\"operations\":[]}]}";
        var hugePatternDoc = (JsonObject)JsonNode.Parse(hugePatternJson)!;
        var patternResult = new OpenTransportDocumentKind().Normalize(
            new SourceDocument
            {
                ServiceId = "orders",
                Kind = DocumentKindNames.OpenTransport,
                Root = hugePatternDoc,
            },
            SampleDocuments.Options()
        );
        await Assert.That(patternResult.Catalog).IsNull();
        var patternDiag = patternResult.Diagnostics.Single(static d =>
            d.Code == OemCodes.InvalidCatalog
        );
        await Assert.That(patternDiag.Location).IsEqualTo("/services/0/pattern");
    }

    // R8 Should #1: Custom-converter-wrapped JsonElement (JsonValueCustomized<JsonElement>) is
    // refused by JsonTree.TryGetElement across OpenTransportDocumentKind.Normalize, MergeEngine,
    // and RouteHints.CheckNode rather than throwing InvalidOperationException or silently dropping.
    [Test]
    public async Task Boxed_JsonElement_via_custom_converter_is_refused_across_catalog_merge_and_route_hints()
    {
        var customOptions = new System.Text.Json.JsonSerializerOptions
        {
            TypeInfoResolver =
                new System.Text.Json.Serialization.Metadata.DefaultJsonTypeInfoResolver(),
            Converters = { new PassthroughJsonElementConverter() },
        };
        var elTypeInfo = customOptions.GetTypeInfo<System.Text.Json.JsonElement>();

        using var idDoc = System.Text.Json.JsonDocument.Parse("\"orders\"");
        using var mountDoc = System.Text.Json.JsonDocument.Parse("\"api/orders\"");
        using var patternDoc = System.Text.Json.JsonDocument.Parse("\"orders\"");
        using var policyDoc = System.Text.Json.JsonDocument.Parse("\"auth\"");

        var badCatalog = Catalog("orders", mount: null);
        var svc = badCatalog["services"]![0]!.AsObject();
        svc["id"] = JsonValue.Create(idDoc.RootElement.Clone(), elTypeInfo);
        svc["mount"] = JsonValue.Create(mountDoc.RootElement.Clone(), elTypeInfo);
        svc["pattern"] = JsonValue.Create(patternDoc.RootElement.Clone(), elTypeInfo);

        var kindResult = new OpenTransportDocumentKind().Normalize(
            new SourceDocument
            {
                ServiceId = "orders",
                Kind = DocumentKindNames.OpenTransport,
                Root = badCatalog,
            },
            SampleDocuments.Options()
        );
        await Assert.That(kindResult.Catalog).IsNull();
        await Assert
            .That(kindResult.Diagnostics.Any(static d => d.Code == OemCodes.InvalidCatalog))
            .IsTrue();

        var sourceResult = new MergeEngine(SampleDocuments.Options()).Merge(
            new LoadedDocumentSource([
                new SourceDocument
                {
                    ServiceId = "orders",
                    Kind = DocumentKindNames.OpenTransport,
                    Root = badCatalog,
                },
            ])
        );
        await Assert.That(sourceResult.Succeeded).IsFalse();
        await Assert
            .That(sourceResult.Report.Diagnostics.Any(static d => d.Code == OemCodes.InvalidJson))
            .IsTrue();

        var hintDiagnostics = new List<MergeDiagnostic>();
        var badHints = new JsonObject
        {
            ["policies"] = new JsonArray(
                JsonValue.Create(policyDoc.RootElement.Clone(), elTypeInfo)
            ),
        };
        OpenEndpoints.Merge.Routing.RouteHints.CheckNode(
            badHints,
            "/documents/0/routeHints",
            "merge.json",
            OemCodes.InvalidConfig,
            hintDiagnostics
        );
        await Assert.That(hintDiagnostics.Count).IsEqualTo(1);
        await Assert.That(hintDiagnostics[0].Code).IsEqualTo(OemCodes.InvalidConfig);
        await Assert
            .That(hintDiagnostics[0].Location)
            .IsEqualTo("/documents/0/routeHints/policies");
    }

    private sealed class PassthroughJsonElementConverter
        : System.Text.Json.Serialization.JsonConverter<System.Text.Json.JsonElement>
    {
        public override System.Text.Json.JsonElement Read(
            ref System.Text.Json.Utf8JsonReader reader,
            Type typeToConvert,
            System.Text.Json.JsonSerializerOptions options
        ) => throw new NotSupportedException();

        public override void Write(
            System.Text.Json.Utf8JsonWriter writer,
            System.Text.Json.JsonElement value,
            System.Text.Json.JsonSerializerOptions options
        ) => value.WriteTo(writer);
    }

    private sealed record CatalogElementBox(System.Text.Json.JsonElement Element);

    private sealed class CustomCatalogUri(string uri, UriKind kind) : Uri(uri, kind);

    // R4 Finding 2: Exact 1,000-container catalog is accepted and serializes via WriteCatalogUtf8();
    // 1,001-container catalog is refused (OEM1120 in CatalogSchema.Check, OEM1009 in MergeEngine).
    [Test]
    public async Task Catalog_exact_1000_container_depth_succeeds_and_serializes_while_1001_is_refused()
    {
        var options = new MergeOptions
        {
            Title = "t",
            Version = "1.0.0",
            MaxNestingDepth = MergeConfiguration.MAX_NESTING_DEPTH,
        };

        var okCatalog = BuildCatalogWithContainerDepth(1000, withScalarLeaf: true);
        var okDiags = new List<MergeDiagnostic>();
        CatalogSchema.Check(okCatalog, "orders", okDiags, options.MaxNestingDepth);
        await Assert.That(okDiags.Count).IsEqualTo(0);

        var okMergeDiags = new List<MergeDiagnostic>();
        var okMerged = CatalogMerger.Merge(
            [
                new NormalizedDocument
                {
                    ServiceId = "orders",
                    Kind = DocumentKindNames.OpenTransport,
                    Catalog = okCatalog,
                    Destination = "orders",
                    MountPrefix = "/orders",
                    Mounts = [],
                    Diagnostics = [],
                },
            ],
            options,
            okMergeDiags
        );
        await Assert.That(okMerged).IsNotNull();
        await Assert.That(okMergeDiags.Count).IsEqualTo(0);

        var serialized = new MergeResult
        {
            Catalog = okMerged,
            Report = new MergeReport
            {
                Diagnostics = [],
                EntityLinks = [],
                PathCounts = new Dictionary<string, int>(StringComparer.Ordinal),
                AppliedPolicies = new Dictionary<string, string>(StringComparer.Ordinal),
            },
        }.WriteCatalogUtf8();
        await Assert.That(serialized.Length).IsGreaterThan(0);

        var deepCatalog = BuildCatalogWithContainerDepth(1001, withScalarLeaf: false);
        var deepKind = new OpenTransportDocumentKind().Normalize(
            new SourceDocument
            {
                ServiceId = "orders",
                Kind = DocumentKindNames.OpenTransport,
                Root = deepCatalog,
            },
            options
        );
        await Assert.That(deepKind.Catalog).IsNull();
        await Assert
            .That(deepKind.Diagnostics.Any(static d => d.Code == OemCodes.InvalidCatalog))
            .IsTrue();

        var deepMerge = new MergeEngine(options).Merge([Input("orders", deepCatalog)]);
        await Assert.That(deepMerge.Succeeded).IsFalse();
        await Assert
            .That(deepMerge.Report.Diagnostics.Any(static d => d.Code == OemCodes.NestingTooDeep))
            .IsTrue();
    }

    private static JsonObject BuildCatalogWithContainerDepth(
        int totalContainers,
        bool withScalarLeaf
    )
    {
        // catalog (1) -> types (2) -> typeEntry (3) -> meta (4 .. totalContainers).
        var leaf = withScalarLeaf ? new JsonObject { ["v"] = 1 } : new JsonObject();
        var current = leaf;
        for (var i = 4; i < totalContainers; i++)
        {
            current = new JsonObject { ["n"] = current };
        }

        var catalog = Catalog("orders", mount: null);
        catalog["types"] = new JsonArray(
            new JsonObject
            {
                ["name"] = "Order",
                ["entry"] = "object",
                ["members"] = new JsonArray(new JsonObject { ["name"] = "id", ["type"] = "int32" }),
                ["meta"] = current,
            }
        );
        return catalog;
    }

    // The mounts and the ids in the OEM1119 messages are text of the sources: shown cut to 64
    // characters of JSON text, as the other messages of the catalog reader are.
    [Test]
    public async Task A_long_mount_in_a_collision_message_is_shown_cut()
    {
        var mount = "m" + new string('a', 10_000);
        var result = new MergeEngine(SampleDocuments.Options()).Merge([
            Input("first", Catalog("first", mount)),
            Input("second", Catalog("second", mount)),
        ]);

        var refusal = result.Report.Diagnostics.Single(static d =>
            d.Code == OemCodes.DuplicateMount
        );
        await Assert.That(refusal.Message.Length).IsLessThan(600);
    }

    // R9 Blocker #1: CollectRestPaths uses a '/'-segment trie so composed paths preserve exact
    // leading/trailing/double-slash and placeholder semantics while avoiding O(ops * (|svc|+|hub|))
    // string allocations.
    [Test]
    public async Task Rest_path_trie_preserves_slash_semantics_and_scales_linearly()
    {
        // Slash equivalence: "a/" + "b" == "a" + "/b" ("A//B"), distinct from "a" + "b" ("A/B").
        var trailingSvc = WithOperation(null, "a/", "b", null);
        trailingSvc["services"]![0]!["id"] = "svc-a";
        var leadingOp = WithOperation(null, "a", "/b", null);
        leadingOp["services"]![0]!["id"] = "svc-b";
        var plain = WithOperation(null, "a", "b", null);
        plain["services"]![0]!["id"] = "svc-c";

        var slashConflictDiags = new List<MergeDiagnostic>();
        CatalogMerger.Merge(
            [
                new NormalizedDocument
                {
                    ServiceId = "svc-a",
                    Kind = DocumentKindNames.OpenTransport,
                    Catalog = trailingSvc,
                    Destination = "svc-a",
                    MountPrefix = "/svc-a",
                    Mounts = [],
                    Diagnostics = [],
                },
                new NormalizedDocument
                {
                    ServiceId = "svc-b",
                    Kind = DocumentKindNames.OpenTransport,
                    Catalog = leadingOp,
                    Destination = "svc-b",
                    MountPrefix = "/svc-b",
                    Mounts = [],
                    Diagnostics = [],
                },
            ],
            SampleDocuments.Options(),
            slashConflictDiags
        );
        await Assert
            .That(slashConflictDiags.Any(static d => d.Code == OemCodes.CatalogPathConflict))
            .IsTrue();

        var slashDistinctDiags = new List<MergeDiagnostic>();
        CatalogMerger.Merge(
            [
                new NormalizedDocument
                {
                    ServiceId = "svc-a",
                    Kind = DocumentKindNames.OpenTransport,
                    Catalog = trailingSvc,
                    Destination = "svc-a",
                    MountPrefix = "/svc-a",
                    Mounts = [],
                    Diagnostics = [],
                },
                new NormalizedDocument
                {
                    ServiceId = "svc-c",
                    Kind = DocumentKindNames.OpenTransport,
                    Catalog = plain,
                    Destination = "svc-c",
                    MountPrefix = "/svc-c",
                    Mounts = [],
                    Diagnostics = [],
                },
            ],
            SampleDocuments.Options(),
            slashDistinctDiags
        );
        await Assert
            .That(slashDistinctDiags.Any(static d => d.Code == OemCodes.CatalogPathConflict))
            .IsFalse();

        // "/" + "x" == "" + "//x"
        var rootSlashSvc = WithOperation(null, "/", "x", null);
        rootSlashSvc["services"]![0]!["id"] = "svc-root";
        var doubleLeadingOp = WithOperation(null, "", "//x", null);
        doubleLeadingOp["services"]![0]!["id"] = "svc-dbl";
        var rootSlashDiags = new List<MergeDiagnostic>();
        CatalogMerger.Merge(
            [
                new NormalizedDocument
                {
                    ServiceId = "svc-root",
                    Kind = DocumentKindNames.OpenTransport,
                    Catalog = rootSlashSvc,
                    Destination = "svc-root",
                    MountPrefix = "/svc-root",
                    Mounts = [],
                    Diagnostics = [],
                },
                new NormalizedDocument
                {
                    ServiceId = "svc-dbl",
                    Kind = DocumentKindNames.OpenTransport,
                    Catalog = doubleLeadingOp,
                    Destination = "svc-dbl",
                    MountPrefix = "/svc-dbl",
                    Mounts = [],
                    Diagnostics = [],
                },
            ],
            SampleDocuments.Options(),
            rootSlashDiags
        );
        await Assert
            .That(rootSlashDiags.Any(static d => d.Code == OemCodes.CatalogPathConflict))
            .IsTrue();

        // Linear allocation proof: 8,191-char service pattern + 8,191-char hub pattern + 2,000 ops.
        var bigPattern = string.Join('/', Enumerable.Repeat("seg", 2048));
        var ops = new JsonArray();
        for (var i = 0; i < 2_000; i++)
        {
            ops.Add(
                new JsonObject
                {
                    ["name"] = "Op" + i.ToString(System.Globalization.CultureInfo.InvariantCulture),
                    ["pattern"] =
                        "op" + i.ToString(System.Globalization.CultureInfo.InvariantCulture),
                    ["shape"] = "unary",
                    ["method"] = "GET",
                    ["transports"] = new JsonArray("rest", "websocket", "webtransport"),
                    ["parameters"] = new JsonArray(),
                    ["response"] = "Ack",
                    ["problems"] = new JsonArray(),
                }
            );
        }

        var bigCatalog = Catalog("big", mount: "big/session");
        bigCatalog["types"] = JsonNode.Parse(
            """[{"name":"Ack","entry":"object","members":[]}]"""u8
        );
        var bigService = bigCatalog["services"]![0]!.AsObject();
        bigService["pattern"] = bigPattern;
        bigService["hubs"] = new JsonArray(
            new JsonObject
            {
                ["id"] = "hub",
                ["pattern"] = bigPattern,
                ["operations"] = ops,
            }
        );
        var bigDoc = new NormalizedDocument
        {
            ServiceId = "big",
            Kind = DocumentKindNames.OpenTransport,
            Catalog = bigCatalog,
            Destination = "big",
            MountPrefix = "/big",
            Mounts = [],
            Diagnostics = [],
        };
        var bigDiags = new List<MergeDiagnostic>();

        var beforeBytes = GC.GetAllocatedBytesForCurrentThread();
        var bigMerged = CatalogMerger.Merge([bigDoc], SampleDocuments.Options(), bigDiags);
        var allocatedBytes = GC.GetAllocatedBytesForCurrentThread() - beforeBytes;

        await Assert.That(bigMerged).IsNotNull();
        await Assert.That(bigDiags.Count).IsEqualTo(0);
        await Assert.That(allocatedBytes).IsLessThan(40_000_000L);
    }

    // R9 Blocker #2: Catalog type/service/path conflicts cap diagnostics at 100 + 1 overflow,
    // bound Diff to <= 259 chars, and cache canonical signatures so repeated conflicts stay bounded.
    [Test]
    public async Task Catalog_conflicts_cap_diagnostics_bound_diffs_and_cache_signatures()
    {
        var bigPadding = new string('x', 64_000);
        var catalogA = Catalog("svc-0", mount: null);
        catalogA["types"] = new JsonArray(
            new JsonObject
            {
                ["name"] = "BigType",
                ["entry"] = "object",
                ["members"] = new JsonArray(
                    new JsonObject { ["name"] = "id", ["type"] = "string" }
                ),
                ["doc"] = bigPadding,
            }
        );
        var svcA0 = catalogA["services"]![0]!.AsObject();
        svcA0["pattern"] = "shared";
        svcA0["doc"] = bigPadding;
        svcA0["operations"] = new JsonArray(
            new JsonObject
            {
                ["name"] = "Ping",
                ["pattern"] = "ping",
                ["shape"] = "unary",
                ["method"] = "GET",
                ["transports"] = new JsonArray("rest"),
                ["parameters"] = new JsonArray(),
                ["response"] = "Ack",
                ["problems"] = new JsonArray(),
            }
        );

        var dupTypes = new JsonArray();
        var dupServices = new JsonArray();
        var pathServices = new JsonArray();
        for (var i = 0; i < 150; i++)
        {
            var tag = i.ToString(System.Globalization.CultureInfo.InvariantCulture);
            dupTypes.Add(
                new JsonObject
                {
                    ["name"] = "BigType",
                    ["entry"] = "object",
                    ["members"] = new JsonArray(
                        new JsonObject { ["name"] = "v" + tag, ["type"] = "int32" }
                    ),
                }
            );
            dupServices.Add(
                new JsonObject
                {
                    ["id"] = "svc-0",
                    ["pattern"] = "p" + tag,
                    ["hubs"] = new JsonArray(),
                    ["operations"] = new JsonArray(),
                }
            );
            pathServices.Add(
                new JsonObject
                {
                    ["id"] = "other-" + tag,
                    ["pattern"] = "shared",
                    ["hubs"] = new JsonArray(),
                    ["operations"] = new JsonArray(
                        new JsonObject
                        {
                            ["name"] = "Ping",
                            ["pattern"] = "ping",
                            ["shape"] = "unary",
                            ["method"] = "GET",
                            ["transports"] = new JsonArray("rest", "websocket", "webtransport"),
                            ["parameters"] = new JsonArray(),
                            ["response"] = "Ack",
                            ["problems"] = new JsonArray(),
                        }
                    ),
                }
            );
        }

        var catalogB = new JsonObject
        {
            ["format"] = "1.0",
            ["info"] = new JsonObject { ["title"] = "b", ["version"] = "1.0" },
            ["types"] = dupTypes,
            ["services"] = dupServices,
        };
        var catalogC = new JsonObject
        {
            ["format"] = "1.0",
            ["info"] = new JsonObject { ["title"] = "c", ["version"] = "1.0" },
            ["types"] = new JsonArray(),
            ["services"] = pathServices,
        };

        var conflictDiags = new List<MergeDiagnostic>();
        var beforeBytes = GC.GetAllocatedBytesForCurrentThread();
        CatalogMerger.Merge(
            [
                new NormalizedDocument
                {
                    ServiceId = "a",
                    Kind = DocumentKindNames.OpenTransport,
                    Catalog = catalogA,
                    Destination = "a",
                    MountPrefix = "/a",
                    Mounts = [],
                    Diagnostics = [],
                },
                new NormalizedDocument
                {
                    ServiceId = "b",
                    Kind = DocumentKindNames.OpenTransport,
                    Catalog = catalogB,
                    Destination = "b",
                    MountPrefix = "/b",
                    Mounts = [],
                    Diagnostics = [],
                },
                new NormalizedDocument
                {
                    ServiceId = "c",
                    Kind = DocumentKindNames.OpenTransport,
                    Catalog = catalogC,
                    Destination = "c",
                    MountPrefix = "/c",
                    Mounts = [],
                    Diagnostics = [],
                },
            ],
            SampleDocuments.Options(),
            conflictDiags
        );
        var allocatedBytes = GC.GetAllocatedBytesForCurrentThread() - beforeBytes;

        var typeConflicts = conflictDiags
            .Where(static d => d.Code == OemCodes.CatalogTypeConflict)
            .ToArray();
        var serviceConflicts = conflictDiags
            .Where(static d => d.Code == OemCodes.CatalogServiceConflict)
            .ToArray();
        var pathConflicts = conflictDiags
            .Where(static d => d.Code == OemCodes.CatalogPathConflict)
            .ToArray();

        await Assert.That(typeConflicts.Length).IsEqualTo(101);
        await Assert.That(serviceConflicts.Length).IsEqualTo(101);
        await Assert.That(pathConflicts.Length).IsEqualTo(101);
        await Assert.That(typeConflicts[0].Diff).IsNotNull();
        await Assert.That(typeConflicts[0].Diff!.Length).IsLessThanOrEqualTo(259);
        await Assert.That(typeConflicts[0].Diff).Contains("...", StringComparison.Ordinal);
        await Assert.That(typeConflicts[0].Diff).Contains("\nB: ", StringComparison.Ordinal);
        await Assert.That(serviceConflicts[0].Diff).IsNotNull();
        await Assert.That(serviceConflicts[0].Diff!.Length).IsLessThanOrEqualTo(259);
        await Assert.That(serviceConflicts[0].Diff).Contains("...", StringComparison.Ordinal);
        await Assert.That(serviceConflicts[0].Diff).Contains("\nB: ", StringComparison.Ordinal);
        await Assert.That(allocatedBytes).IsLessThan(35_000_000L);
    }

    // R9 Blocker #3: ASCII case collisions in CatalogMerger.MergeTypes stay O(T) and capped.
    [Test]
    public async Task Catalog_ascii_case_collisions_stay_linear_and_capped()
    {
        var types = new JsonArray();
        for (var mask = 0; mask < 1024; mask++)
        {
            var chars = new char[10];
            for (var bit = 0; bit < 10; bit++)
            {
                chars[bit] = ((mask >> bit) & 1) == 1 ? 'A' : 'a';
            }

            types.Add(
                new JsonObject
                {
                    ["name"] = new string(chars),
                    ["entry"] = "object",
                    ["members"] = new JsonArray(),
                }
            );
        }

        var catalog = Catalog("orders", mount: null);
        catalog["types"] = types;

        var caseDiags = new List<MergeDiagnostic>();
        CatalogMerger.Merge(
            [
                new NormalizedDocument
                {
                    ServiceId = "orders",
                    Kind = DocumentKindNames.OpenTransport,
                    Catalog = catalog,
                    Destination = "orders",
                    MountPrefix = "/orders",
                    Mounts = [],
                    Diagnostics = [],
                },
            ],
            SampleDocuments.Options(),
            caseDiags
        );

        var caseConflicts = caseDiags.Where(static d => d.Code == OemCodes.IdGrammar).ToArray();
        await Assert.That(caseConflicts.Length).IsEqualTo(101);
    }

    // R9 Nit #1: Non-JsonElement CLR scalars serialize directly via JsonTree.TryWriteClrScalar
    // instead of invoking custom JsonConverter<T>.Write through node.WriteTo(writer).
    [Test]
    public async Task Clr_scalar_with_custom_converter_never_invokes_converter_Write()
    {
        var customOptions = new System.Text.Json.JsonSerializerOptions
        {
            TypeInfoResolver =
                new System.Text.Json.Serialization.Metadata.DefaultJsonTypeInfoResolver(),
            Converters = { new ThrowingIntConverter() },
        };
        var intTypeInfo = customOptions.GetTypeInfo<int>();
        var wrappedInt = JsonValue.Create(0, intTypeInfo);

        await Assert.That(DeterministicJson.CanonicalText(wrappedInt)).IsEqualTo("0");
        await Assert.That(CatalogSchema.Shown(wrappedInt)).IsEqualTo("0");

        var catalog = Catalog("orders", mount: null);
        catalog["types"] = new JsonArray(
            new JsonObject
            {
                ["name"] = "Item",
                ["entry"] = "object",
                ["members"] = new JsonArray(
                    new JsonObject
                    {
                        ["name"] = "id",
                        ["type"] = "int32",
                        ["position"] = wrappedInt,
                    }
                ),
            }
        );

        var result = Merge(catalog);
        await Assert.That(result.Succeeded).IsTrue();
    }

    // R9 Nit #2: Custom-converter-wrapped JsonElement number is refused in RouteHints.CheckNode,
    // MergeConfiguration.Parse, and MergeEngine.Merge(IReadOnlyList<MergeInput>).
    [Test]
    public async Task Boxed_JsonElement_number_via_custom_converter_is_refused_everywhere()
    {
        var customOptions = new System.Text.Json.JsonSerializerOptions
        {
            TypeInfoResolver =
                new System.Text.Json.Serialization.Metadata.DefaultJsonTypeInfoResolver(),
            Converters = { new PassthroughJsonElementConverter() },
        };
        var elTypeInfo = customOptions.GetTypeInfo<System.Text.Json.JsonElement>();
        using var numDoc = System.Text.Json.JsonDocument.Parse("42");

        var hintDiagnostics = new List<MergeDiagnostic>();
        var badHints = new JsonObject
        {
            ["timeouts"] = new JsonObject
            {
                ["requestMicroseconds"] = JsonValue.Create(numDoc.RootElement.Clone(), elTypeInfo),
            },
        };
        OpenEndpoints.Merge.Routing.RouteHints.CheckNode(
            badHints,
            "/documents/0/routeHints",
            "merge.json",
            OemCodes.InvalidConfig,
            hintDiagnostics
        );
        await Assert.That(hintDiagnostics.Count).IsEqualTo(1);
        await Assert
            .That(hintDiagnostics[0].Location)
            .IsEqualTo("/documents/0/routeHints/timeouts/requestMicroseconds");

        var badConfigOrder = new JsonObject
        {
            ["title"] = "t",
            ["version"] = "1.0",
            ["documents"] = new JsonArray(
                new JsonObject
                {
                    ["serviceId"] = "s",
                    ["kind"] = "openapi",
                    ["path"] = "a.json",
                    ["order"] = JsonValue.Create(numDoc.RootElement.Clone(), elTypeInfo),
                }
            ),
        };
        var orderEx = await Assert
            .That(() => MergeConfiguration.Parse(badConfigOrder, RepoRoot.Path, "merge.json"))
            .Throws<MergeParseException>();
        await Assert.That(orderEx!.Diagnostic.Code).IsEqualTo(OemCodes.InvalidConfig);
        await Assert.That(orderEx.Diagnostic.Location).IsEqualTo("/documents/0/order");

        var badConfigBytes = new JsonObject
        {
            ["title"] = "t",
            ["version"] = "1.0",
            ["maxDocumentBytes"] = JsonValue.Create(numDoc.RootElement.Clone(), elTypeInfo),
            ["documents"] = new JsonArray(),
        };
        var bytesEx = await Assert
            .That(() => MergeConfiguration.Parse(badConfigBytes, RepoRoot.Path, "merge.json"))
            .Throws<MergeParseException>();
        await Assert.That(bytesEx!.Diagnostic.Code).IsEqualTo(OemCodes.InvalidConfig);
        await Assert.That(bytesEx.Diagnostic.Location).IsEqualTo("/maxDocumentBytes");

        var badCatalog = Catalog("orders", mount: null);
        badCatalog["types"] = new JsonArray(
            new JsonObject
            {
                ["name"] = "Item",
                ["entry"] = "object",
                ["members"] = new JsonArray(
                    new JsonObject
                    {
                        ["name"] = "id",
                        ["type"] = "int32",
                        ["position"] = JsonValue.Create(numDoc.RootElement.Clone(), elTypeInfo),
                    }
                ),
            }
        );
        var mergeResult = Merge(badCatalog);
        await Assert.That(mergeResult.Succeeded).IsFalse();
        await Assert
            .That(mergeResult.Report.Diagnostics.Any(static d => d.Code == OemCodes.InvalidJson))
            .IsTrue();
    }

    // R10 Blocker #1: Segment-boundary radix trie compresses unshared slash-heavy patterns
    // (600 ops x 8,185 slashes) and preserves exact split-edge and mount collision semantics.
    [Test]
    public async Task Rest_path_radix_trie_compresses_slash_heavy_ops_and_preserves_split_edges()
    {
        // Split-edge equivalence: "a/b/c" vs "a" + "b/c" collides; "a/b/c" vs "a/b/d" is distinct,
        // and mount "a/b/c" still collides after "a/b/d" splits the compressed edge at "A/B".
        var abc = WithOperation("svc-abc/session", "a/b/c", "", null);
        abc["services"]![0]!["id"] = "svc-abc";
        var aPlusBc = WithOperation("svc-a-bc/session", "a", "b/c", null);
        aPlusBc["services"]![0]!["id"] = "svc-a-bc";
        var abd = WithOperation("svc-abd/session", "a/b/d", "", null);
        abd["services"]![0]!["id"] = "svc-abd";
        var mountAbc = Catalog("svc-mount", "a/b/c");

        var splitCollision = new MergeEngine(SampleDocuments.Options()).Merge([
            Input("svc-abc", abc),
            Input("svc-a-bc", aPlusBc),
        ]);
        await Assert
            .That(
                splitCollision.Report.Diagnostics.Any(static d =>
                    d.Code == OemCodes.CatalogPathConflict
                )
            )
            .IsTrue();

        var splitDistinctAndMount = new MergeEngine(SampleDocuments.Options()).Merge([
            Input("svc-abc", abc),
            Input("svc-abd", abd),
            Input("svc-mount", mountAbc),
        ]);
        await Assert
            .That(
                splitDistinctAndMount.Report.Diagnostics.Any(static d =>
                    d.Code == OemCodes.CatalogPathConflict
                )
            )
            .IsFalse();
        await Assert
            .That(
                splitDistinctAndMount.Report.Diagnostics.Any(static d =>
                    d.Code == OemCodes.DuplicateMount
                )
            )
            .IsTrue();

        // "/" + "" == "" + "/"
        var slashThenEmpty = WithOperation(null, "/", "", null);
        slashThenEmpty["services"]![0]!["id"] = "svc-se";
        var emptyThenSlash = WithOperation(null, "", "/", null);
        emptyThenSlash["services"]![0]!["id"] = "svc-es";
        var slashEmptyDiags = new List<MergeDiagnostic>();
        CatalogMerger.Merge(
            [
                new NormalizedDocument
                {
                    ServiceId = "svc-se",
                    Kind = DocumentKindNames.OpenTransport,
                    Catalog = slashThenEmpty,
                    Destination = "svc-se",
                    MountPrefix = "/svc-se",
                    Mounts = [],
                    Diagnostics = [],
                },
                new NormalizedDocument
                {
                    ServiceId = "svc-es",
                    Kind = DocumentKindNames.OpenTransport,
                    Catalog = emptyThenSlash,
                    Destination = "svc-es",
                    MountPrefix = "/svc-es",
                    Mounts = [],
                    Diagnostics = [],
                },
            ],
            SampleDocuments.Options(),
            slashEmptyDiags
        );
        await Assert
            .That(slashEmptyDiags.Any(static d => d.Code == OemCodes.CatalogPathConflict))
            .IsTrue();

        // Path-compression allocation proof: 600 unshared operations each with 8,185 slashes.
        var slashes = new string('/', 8_185);
        var ops = new JsonArray();
        for (var i = 0; i < 600; i++)
        {
            var id = i.ToString(System.Globalization.CultureInfo.InvariantCulture);
            ops.Add(
                new JsonObject
                {
                    ["name"] = "Op" + id,
                    ["pattern"] = id + slashes,
                    ["shape"] = "unary",
                    ["method"] = "GET",
                    ["transports"] = new JsonArray("rest", "websocket", "webtransport"),
                    ["parameters"] = new JsonArray(),
                    ["response"] = "Ack",
                    ["problems"] = new JsonArray(),
                }
            );
        }

        var slashCatalog = Catalog("slash-svc", mount: null);
        slashCatalog["services"]![0]!["operations"] = ops;
        var slashDiags = new List<MergeDiagnostic>();

        var beforeBytes = GC.GetAllocatedBytesForCurrentThread();
        var mergedSlash = CatalogMerger.Merge(
            [
                new NormalizedDocument
                {
                    ServiceId = "slash-svc",
                    Kind = DocumentKindNames.OpenTransport,
                    Catalog = slashCatalog,
                    Destination = "slash-svc",
                    MountPrefix = "/slash-svc",
                    Mounts = [],
                    Diagnostics = [],
                },
            ],
            SampleDocuments.Options(),
            slashDiags
        );
        var allocatedBytes = GC.GetAllocatedBytesForCurrentThread() - beforeBytes;

        await Assert.That(mergedSlash).IsNotNull();
        await Assert.That(slashDiags).IsEmpty();
        await Assert.That(allocatedBytes).IsLessThan(80_000_000L);
    }

    // R10 Should #1, Nit #2, Nit #3, Nit #4: Diff handles >128 descending keys, depth >= 128,
    // multi-MB JsonElement leaf, and keyCut early exit; DuplicateMount and OpenTransportDocumentKind
    // id/mount grammar diagnostics are capped at 100 + 1 overflow.
    [Test]
    public async Task Diff_edge_cases_and_catalog_mount_and_grammar_caps_are_enforced()
    {
        // >128 descending keys (PriorityQueue truncated branch) + keyCut early exit.
        var wideObj = new JsonObject();
        for (var i = 255; i >= 0; i--)
        {
            wideObj["z" + i.ToString("D3", System.Globalization.CultureInfo.InvariantCulture)] = i;
        }

        var wideDiff = DeterministicJson.Diff(wideObj, new JsonObject { ["a"] = 1 });
        await Assert.That(wideDiff.Length).IsLessThanOrEqualTo(259);
        await Assert.That(wideDiff).Contains("\"z000\":0", StringComparison.Ordinal);
        await Assert.That(wideDiff).Contains("...", StringComparison.Ordinal);

        var deepObj = new JsonObject { ["leaf"] = 1 };
        for (var i = 0; i < 140; i++)
        {
            deepObj = new JsonObject { ["n"] = deepObj };
        }

        var deepDiff = DeterministicJson.Diff(deepObj, new JsonObject());
        await Assert.That(deepDiff.Length).IsLessThanOrEqualTo(259);
        await Assert.That(deepDiff).Contains("...", StringComparison.Ordinal);

        var hugeJson = "{\"s\":\"" + new string('a', 100_000) + "\"}";
        var hugeNode = JsonNode.Parse(hugeJson)!;
        var hugeDiff = DeterministicJson.Diff(hugeNode, new JsonObject());
        await Assert.That(hugeDiff.Length).IsLessThanOrEqualTo(259);
        await Assert.That(hugeDiff).Contains("...", StringComparison.Ordinal);

        var keyCutObj = new JsonObject { [new string('k', 300)] = wideObj.DeepClone() };
        var keyCutDiff = DeterministicJson.Diff(keyCutObj, new JsonObject());
        await Assert.That(keyCutDiff.Length).IsLessThanOrEqualTo(259);
        await Assert.That(keyCutDiff).Contains("...", StringComparison.Ordinal);

        // DuplicateMount cap (120 colliding mounts -> 101 OEM1119 diagnostics).
        var dupServices = new JsonArray();
        for (var i = 0; i < 120; i++)
        {
            dupServices.Add(
                new JsonObject
                {
                    ["id"] = "svc-" + i.ToString(System.Globalization.CultureInfo.InvariantCulture),
                    ["mount"] = "shared/mount",
                    ["hubs"] = new JsonArray(),
                    ["operations"] = new JsonArray(),
                }
            );
        }

        var dupMountCatalog = new JsonObject
        {
            ["format"] = "1.0",
            ["info"] = new JsonObject { ["title"] = "m", ["version"] = "1.0" },
            ["types"] = new JsonArray(),
            ["services"] = dupServices,
        };
        var dupMountDiags = new List<MergeDiagnostic>();
        CatalogMerger.Merge(
            [
                new NormalizedDocument
                {
                    ServiceId = "orders",
                    Kind = DocumentKindNames.OpenTransport,
                    Catalog = dupMountCatalog,
                    Destination = "orders",
                    MountPrefix = "/orders",
                    Mounts = [],
                    Diagnostics = [],
                },
            ],
            SampleDocuments.Options(),
            dupMountDiags
        );
        var dupMounts = dupMountDiags
            .Where(static d => d.Code == OemCodes.DuplicateMount)
            .ToArray();
        await Assert.That(dupMounts.Length).IsEqualTo(101);

        // OpenTransportDocumentKind id & mount grammar caps (120 invalid ids + 120 invalid mounts).
        var badServices = new JsonArray();
        for (var i = 0; i < 120; i++)
        {
            badServices.Add(
                new JsonObject
                {
                    ["id"] = "BAD_" + i.ToString(System.Globalization.CultureInfo.InvariantCulture),
                    ["mount"] = "/bad",
                    ["hubs"] = new JsonArray(),
                    ["operations"] = new JsonArray(),
                }
            );
        }

        var badGrammarCatalog = new JsonObject
        {
            ["format"] = "1.0",
            ["info"] = new JsonObject { ["title"] = "g", ["version"] = "1.0" },
            ["types"] = new JsonArray(),
            ["services"] = badServices,
        };
        var badGrammarResult = Merge(badGrammarCatalog);
        await Assert
            .That(
                badGrammarResult.Report.Diagnostics.Count(static d => d.Code == OemCodes.IdGrammar)
            )
            .IsEqualTo(101);
        await Assert
            .That(
                badGrammarResult.Report.Diagnostics.Count(static d =>
                    d.Code == OemCodes.InvalidMount
                )
            )
            .IsEqualTo(101);
    }

    // R10 Nit #4: Extended allowlist CLR scalars round-trip through Clone, CanonicalText,
    // StructurallyEqual, and Diff without invoking custom converters.
    [Test]
    public async Task Extended_clr_scalars_and_custom_converter_work_across_diff_and_equality()
    {
        var customOptions = new System.Text.Json.JsonSerializerOptions
        {
            TypeInfoResolver =
                new System.Text.Json.Serialization.Metadata.DefaultJsonTypeInfoResolver(),
            Converters = { new ThrowingIntConverter() },
        };
        var intTypeInfo = customOptions.GetTypeInfo<int>();
        var a = new JsonObject
        {
            ["n"] = JsonValue.Create(42, intTypeInfo),
            ["half"] = JsonValue.Create((Half)1.5f),
            ["i128"] = JsonValue.Create((Int128)1234567890123456789L),
            ["u128"] = JsonValue.Create((UInt128)9876543210UL),
            ["uri"] = JsonValue.Create(new Uri("https://example.test/a")),
            ["date"] = JsonValue.Create(new DateOnly(2026, 5, 1)),
            ["time"] = JsonValue.Create(new TimeOnly(12, 30, 0)),
            ["span"] = JsonValue.Create(TimeSpan.FromSeconds(5)),
        };
        var cloned = JsonTree.Clone(a)!;

        await Assert.That(DeterministicJson.StructurallyEqual(a, cloned)).IsTrue();
        await Assert
            .That(DeterministicJson.CanonicalText(a))
            .IsEqualTo(DeterministicJson.CanonicalText(cloned));
        var diff = DeterministicJson.Diff(a, new JsonObject { ["n"] = 1 });
        await Assert.That(diff).Contains("\"n\":42", StringComparison.Ordinal);
    }

    // R10 Nit #5: Custom IApiDocumentKind returning a catalog still enforces OT-CAT-010 service
    // id grammar and OT-CAT-070 mount grammar in MergeEngine.
    [Test]
    public async Task Custom_plugin_catalog_enforces_service_id_and_mount_grammar()
    {
        var badCatalog = Catalog("orders", mount: null);
        badCatalog["services"]![0]!["id"] = "Bad_Id";
        badCatalog["services"]![0]!["mount"] = "/leading-slash";

        var result = new MergeEngine(
            SampleDocuments.Options(),
            extraKinds: [new BareCatalogKind()]
        ).Merge([
            new MergeInput
            {
                ServiceId = "plug",
                Kind = BareCatalogKind.Name,
                Document = badCatalog,
            },
        ]);

        await Assert.That(result.Succeeded).IsFalse();
        await Assert
            .That(result.Report.Diagnostics.Any(static d => d.Code == OemCodes.IdGrammar))
            .IsTrue();
        await Assert
            .That(result.Report.Diagnostics.Any(static d => d.Code == OemCodes.InvalidMount))
            .IsTrue();
    }

    // R11 Should #2 & Nit #4: Custom IApiDocumentKind catalog enforces format == "1.0", and an
    // explicit null format reports "found null" rather than "found <missing>".
    [Test]
    public async Task Custom_plugin_catalog_checks_format_and_null_format_reports_null()
    {
        var wrongFormat = Catalog("orders", mount: null);
        wrongFormat["format"] = "2.0";

        var pluginResult = new MergeEngine(
            SampleDocuments.Options(),
            extraKinds: [new BareCatalogKind()]
        ).Merge([
            new MergeInput
            {
                ServiceId = "plug",
                Kind = BareCatalogKind.Name,
                Document = wrongFormat,
            },
        ]);
        await Assert.That(pluginResult.Succeeded).IsFalse();
        await Assert
            .That(pluginResult.Report.Diagnostics.Any(static d => d.Code == OemCodes.CatalogFormat))
            .IsTrue();

        var nullFormat = Catalog("orders", mount: null);
        nullFormat["format"] = null;
        var nullResult = Merge(nullFormat);
        await Assert.That(nullResult.Succeeded).IsFalse();
        var diag = nullResult.Report.Diagnostics.Single(static d =>
            d.Code == OemCodes.CatalogFormat
        );
        await Assert.That(diag.Message).Contains("found null", StringComparison.Ordinal);
    }

    // R11 Should #5 & Nit #1: JsonTree.Clone fails closed on non-scalar JsonValue,
    // DeterministicJson.StructurallyEqual handles key-order, 1,000-depth, type distinctness, and
    // NaN without throwing, and RestPathTrieNode handles trailing-slash splits in both orders.
    [Test]
    public async Task Clone_fails_closed_StructurallyEqual_handles_edge_cases_and_trailing_slash_splits()
    {
        var resolverOptions = new System.Text.Json.JsonSerializerOptions
        {
            TypeInfoResolver =
                new System.Text.Json.Serialization.Metadata.DefaultJsonTypeInfoResolver(),
        };
        using var objDoc = System.Text.Json.JsonDocument.Parse("""{"a":1}""");
        var nonScalar = JsonValue.Create<object>(
            new CatalogElementBox(objDoc.RootElement.Clone()),
            resolverOptions.GetTypeInfo<object>()
        )!;
        await Assert.That(() => JsonTree.Clone(nonScalar)).Throws<InvalidOperationException>();

        // StructurallyEqual: key order, 1,000-level nesting, type distinctness, and NaN.
        var k1 = new JsonObject { ["b"] = 1, ["a"] = 2 };
        var k2 = new JsonObject { ["a"] = 2, ["b"] = 1 };
        await Assert.That(DeterministicJson.StructurallyEqual(k1, k2)).IsTrue();
        await Assert
            .That(DeterministicJson.StructurallyEqual(JsonValue.Create(1), JsonValue.Create("1")))
            .IsFalse();
        await Assert
            .That(DeterministicJson.StructurallyEqual(null, JsonValue.Create(false)))
            .IsFalse();

        var deepA = new JsonObject { ["v"] = 1 };
        var deepB = new JsonObject { ["v"] = 1 };
        for (var i = 0; i < 1_000; i++)
        {
            deepA = new JsonObject { ["n"] = deepA };
            deepB = new JsonObject { ["n"] = deepB };
        }

        await Assert.That(DeterministicJson.StructurallyEqual(deepA, deepB)).IsTrue();
        await Assert
            .That(
                DeterministicJson.StructurallyEqual(
                    JsonValue.Create(double.NaN),
                    JsonValue.Create(double.NaN)
                )
            )
            .IsTrue();
        await Assert
            .That(
                DeterministicJson.StructurallyEqual(
                    JsonValue.Create(double.NaN),
                    JsonValue.Create(1.0)
                )
            )
            .IsFalse();

        // RestPathTrieNode trailing-slash splits in both insertion orders: "a/" vs "a".
        var trailingA = WithOperation("trailing/session", "a/", "", null);
        trailingA["services"]![0]!["id"] = "svc-trailing";
        var plainA = WithOperation("plain/session", "a", "", null);
        plainA["services"]![0]!["id"] = "svc-plain";

        var order1Diags = new List<MergeDiagnostic>();
        CatalogMerger.Merge(
            [
                new NormalizedDocument
                {
                    ServiceId = "svc-trailing",
                    Kind = DocumentKindNames.OpenTransport,
                    Catalog = trailingA,
                    Destination = "svc-trailing",
                    MountPrefix = "/svc-trailing",
                    Mounts = [],
                    Diagnostics = [],
                },
                new NormalizedDocument
                {
                    ServiceId = "svc-plain",
                    Kind = DocumentKindNames.OpenTransport,
                    Catalog = plainA,
                    Destination = "svc-plain",
                    MountPrefix = "/svc-plain",
                    Mounts = [],
                    Diagnostics = [],
                },
            ],
            SampleDocuments.Options(),
            order1Diags
        );
        await Assert.That(order1Diags).IsEmpty();

        var order2Diags = new List<MergeDiagnostic>();
        CatalogMerger.Merge(
            [
                new NormalizedDocument
                {
                    ServiceId = "svc-plain",
                    Kind = DocumentKindNames.OpenTransport,
                    Catalog = plainA,
                    Destination = "svc-plain",
                    MountPrefix = "/svc-plain",
                    Mounts = [],
                    Diagnostics = [],
                },
                new NormalizedDocument
                {
                    ServiceId = "svc-trailing",
                    Kind = DocumentKindNames.OpenTransport,
                    Catalog = trailingA,
                    Destination = "svc-trailing",
                    MountPrefix = "/svc-trailing",
                    Mounts = [],
                    Diagnostics = [],
                },
            ],
            SampleDocuments.Options(),
            order2Diags
        );
        await Assert.That(order2Diags).IsEmpty();
    }

    private sealed class ThrowingIntConverter : System.Text.Json.Serialization.JsonConverter<int>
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

    private static MergeResult Merge(JsonObject catalog) =>
        new MergeEngine(SampleDocuments.Options()).Merge([Input("orders", catalog)]);

    // The service `orders` with one operation (and a hub when `hubPattern` is given) whose
    // composed path is `servicePattern/[hubPattern/]operationPattern`.
    private static JsonObject WithOperation(
        string? mount,
        string? servicePattern,
        string operationPattern,
        string? hubPattern
    )
    {
        var catalog = Catalog("orders", mount);
        catalog["types"] = JsonNode.Parse("""[{"name":"Ack","entry":"object","members":[]}]"""u8);
        var service = catalog["services"]![0]!.AsObject();
        if (mount is null)
        {
            service["mount"] = "orders/session";
        }
        if (servicePattern is null)
        {
            service.Remove("pattern");
        }
        else
        {
            service["pattern"] = servicePattern;
        }

        var operation = new JsonObject
        {
            ["name"] = "Ping",
            ["pattern"] = operationPattern,
            ["shape"] = "unary",
            ["method"] = "GET",
            ["transports"] = new JsonArray("rest", "websocket", "webtransport"),
            ["parameters"] = new JsonArray(),
            ["response"] = "Ack",
            ["problems"] = new JsonArray(),
        };
        if (hubPattern is null)
        {
            service["operations"] = new JsonArray(operation);
        }
        else
        {
            service["hubs"] = new JsonArray(
                new JsonObject
                {
                    ["id"] = "room",
                    ["pattern"] = hubPattern,
                    ["operations"] = new JsonArray(operation),
                }
            );
        }

        return catalog;
    }

    private static MergeInput Input(
        string service,
        JsonObject catalog,
        string? destination = null
    ) =>
        new()
        {
            ServiceId = service,
            Kind = DocumentKindNames.OpenTransport,
            Document = catalog,
            Destination = destination,
        };

    // One service with no operations, so the catalog is valid for the merge unless a test spoils
    // one member.
    private static JsonObject Catalog(string service, string? mount)
    {
        var entry = new JsonObject
        {
            ["id"] = service,
            ["pattern"] = service,
            ["hubs"] = new JsonArray(),
            ["operations"] = new JsonArray(),
        };
        if (mount is not null)
        {
            entry["mount"] = mount;
        }

        return new JsonObject
        {
            ["format"] = "1.0",
            ["info"] = new JsonObject { ["title"] = service, ["version"] = "1.0" },
            ["types"] = new JsonArray(),
            ["services"] = new JsonArray(entry),
        };
    }

    [Test]
    public async Task A_mount_equal_to_an_operation_path_in_the_same_source_is_refused_by_the_validator_as_OEM1120()
    {
        var result = new MergeEngine(SampleDocuments.Options()).Merge([
            Input("orders", WithOperation("orders/ping", "orders", "ping", null)),
        ]);

        await Assert.That(result.Succeeded).IsFalse();
        var refusal = result.Report.Diagnostics.Single(static d =>
            d.Code == OemCodes.InvalidCatalog
        );
        await Assert.That(refusal.Location).IsEqualTo("/services/0/mount");
        await Assert
            .That(refusal.Message.StartsWith("duplicate-mount:", StringComparison.Ordinal))
            .IsTrue();
    }

    [Test]
    public async Task Validator_warning_finding_maps_to_merge_warning()
    {
        var diagnostics = new List<MergeDiagnostic>();
        var warning = new OpenTransport.Validation.Finding("test-warning", "/info", "heads up")
        {
            Severity = OpenTransport.Validation.FindingSeverity.Warning,
        };

        OpenTransportDocumentKind.AppendFindings([warning], "orders", diagnostics);

        var mapped = diagnostics.Single();
        await Assert.That(mapped.Code).IsEqualTo(OemCodes.InvalidCatalog);
        await Assert.That(mapped.Severity).IsEqualTo(MergeSeverity.Warning);
        await Assert.That(mapped.Location).IsEqualTo("/info");
        await Assert.That(mapped.Message).IsEqualTo("test-warning: heads up");
    }

    [Test]
    public async Task Validator_finding_limit_appends_summary_diagnostic()
    {
        var ops = new JsonArray();
        for (var i = 0; i < 120; i++)
        {
            var suffix = i.ToString(System.Globalization.CultureInfo.InvariantCulture);
            ops.Add(
                new JsonObject
                {
                    ["name"] = "Op" + suffix,
                    ["pattern"] = "op" + suffix,
                    ["shape"] = "unary",
                    ["method"] = "GET",
                    ["transports"] = new JsonArray("rest"),
                    ["parameters"] = new JsonArray(),
                    ["response"] = "MissingType",
                    ["problems"] = new JsonArray(),
                }
            );
        }

        var catalog = new JsonObject
        {
            ["format"] = "1.0",
            ["info"] = new JsonObject { ["title"] = "limit", ["version"] = "1.0" },
            ["types"] = new JsonArray(),
            ["services"] = new JsonArray(
                new JsonObject
                {
                    ["id"] = "limit",
                    ["pattern"] = "limit",
                    ["hubs"] = new JsonArray(),
                    ["operations"] = ops,
                }
            ),
        };

        var result = new MergeEngine(SampleDocuments.Options()).Merge([Input("limit", catalog)]);

        await Assert.That(result.Succeeded).IsFalse();
        var invalid = result
            .Report.Diagnostics.Where(static d => d.Code == OemCodes.InvalidCatalog)
            .ToArray();
        await Assert.That(invalid.Length).IsEqualTo(CatalogSchema.MAX_LISTED + 1);
        await Assert
            .That(
                invalid.Any(static d =>
                    d.Message.Contains("ValidationOptions.MaxFindings", StringComparison.Ordinal)
                )
            )
            .IsTrue();
    }

    [Test]
    public async Task Engine_conflict_limits_cap_type_service_path_and_mount_conflicts_at_100()
    {
        var typesA = new JsonArray();
        var typesB = new JsonArray();
        var servicesA = new JsonArray();
        var servicesB = new JsonArray();
        for (var i = 0; i < 105; i++)
        {
            var tag = i.ToString(System.Globalization.CultureInfo.InvariantCulture);
            typesA.Add(
                new JsonObject
                {
                    ["name"] = "T" + tag,
                    ["entry"] = "object",
                    ["members"] = new JsonArray(
                        new JsonObject
                        {
                            ["name"] = "id",
                            ["type"] = "int32",
                            ["position"] = 0,
                        }
                    ),
                }
            );
            typesB.Add(
                new JsonObject
                {
                    ["name"] = "T" + tag,
                    ["entry"] = "object",
                    ["members"] = new JsonArray(
                        new JsonObject
                        {
                            ["name"] = "id",
                            ["type"] = "string",
                            ["position"] = 0,
                        }
                    ),
                }
            );
            servicesA.Add(
                new JsonObject
                {
                    ["id"] = "svc-" + tag,
                    ["pattern"] = "p" + tag,
                    ["mount"] = "m/" + tag,
                    ["hubs"] = new JsonArray(),
                    ["operations"] = new JsonArray(
                        new JsonObject
                        {
                            ["name"] = "Get",
                            ["pattern"] = "get",
                            ["shape"] = "unary",
                            ["method"] = "GET",
                            ["transports"] = new JsonArray("rest", "websocket", "webtransport"),
                            ["parameters"] = new JsonArray(),
                            ["response"] = "T" + tag,
                            ["problems"] = new JsonArray(),
                        }
                    ),
                }
            );
            servicesB.Add(
                new JsonObject
                {
                    ["id"] = "svc-" + tag,
                    ["pattern"] = "q" + tag,
                    ["mount"] = "m/" + tag,
                    ["hubs"] = new JsonArray(),
                    ["operations"] = new JsonArray(
                        new JsonObject
                        {
                            ["name"] = "Get",
                            ["pattern"] = "get",
                            ["shape"] = "unary",
                            ["method"] = "GET",
                            ["transports"] = new JsonArray("rest", "websocket", "webtransport"),
                            ["parameters"] = new JsonArray(),
                            ["response"] = "T" + tag,
                            ["problems"] = new JsonArray(),
                        }
                    ),
                }
            );
        }

        var pathServicesA = new JsonArray();
        var pathServicesB = new JsonArray();
        for (var i = 0; i < 105; i++)
        {
            var tag = i.ToString(System.Globalization.CultureInfo.InvariantCulture);
            pathServicesA.Add(
                new JsonObject
                {
                    ["id"] = "pa-" + tag,
                    ["pattern"] = "shared/" + tag,
                    ["hubs"] = new JsonArray(),
                    ["operations"] = new JsonArray(
                        new JsonObject
                        {
                            ["name"] = "Ping",
                            ["pattern"] = "ping",
                            ["shape"] = "unary",
                            ["method"] = "GET",
                            ["transports"] = new JsonArray("rest"),
                            ["parameters"] = new JsonArray(),
                            ["response"] = "T0",
                            ["problems"] = new JsonArray(),
                        }
                    ),
                }
            );
            pathServicesB.Add(
                new JsonObject
                {
                    ["id"] = "pb-" + tag,
                    ["pattern"] = "shared/" + tag,
                    ["hubs"] = new JsonArray(),
                    ["operations"] = new JsonArray(
                        new JsonObject
                        {
                            ["name"] = "Ping",
                            ["pattern"] = "ping",
                            ["shape"] = "unary",
                            ["method"] = "GET",
                            ["transports"] = new JsonArray("rest"),
                            ["parameters"] = new JsonArray(),
                            ["response"] = "T0",
                            ["problems"] = new JsonArray(),
                        }
                    ),
                }
            );
        }

        foreach (var svc in pathServicesA)
        {
            servicesA.Add(svc!.DeepClone());
        }

        foreach (var svc in pathServicesB)
        {
            servicesB.Add(svc!.DeepClone());
        }

        var catalogA = new JsonObject
        {
            ["format"] = "1.0",
            ["info"] = new JsonObject { ["title"] = "a", ["version"] = "1.0" },
            ["types"] = typesA,
            ["services"] = servicesA,
        };
        var catalogB = new JsonObject
        {
            ["format"] = "1.0",
            ["info"] = new JsonObject { ["title"] = "b", ["version"] = "1.0" },
            ["types"] = typesB,
            ["services"] = servicesB,
        };

        var result = new MergeEngine(SampleDocuments.Options()).Merge([
            Input("a", catalogA),
            Input("b", catalogB),
        ]);

        await Assert.That(result.Succeeded).IsFalse();
        await Assert
            .That(
                result.Report.Diagnostics.Count(static d => d.Code == OemCodes.CatalogTypeConflict)
            )
            .IsEqualTo(101);
        await Assert
            .That(
                result.Report.Diagnostics.Count(static d =>
                    d.Code == OemCodes.CatalogServiceConflict
                )
            )
            .IsEqualTo(101);
        await Assert
            .That(
                result.Report.Diagnostics.Count(static d => d.Code == OemCodes.CatalogPathConflict)
            )
            .IsEqualTo(101);
        await Assert
            .That(result.Report.Diagnostics.Count(static d => d.Code == OemCodes.DuplicateMount))
            .IsEqualTo(101);
    }
}

// A kind a host registers: its source document is the catalog it hands the engine, unwalked.
file sealed class BareCatalogKind : IApiDocumentKind
{
    public const string Name = "bare-catalog";

    public string Kind => Name;

    public NormalizedDocument Normalize(SourceDocument source, MergeOptions options) =>
        new()
        {
            ServiceId = source.ServiceId,
            Kind = Name,
            Catalog = (JsonObject)source.Root.DeepClone(),
            Diagnostics = [],
        };
}
