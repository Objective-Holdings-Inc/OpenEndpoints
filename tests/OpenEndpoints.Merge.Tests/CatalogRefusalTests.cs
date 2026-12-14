// Copyright (c) 2026 Objective Holdings Inc.
// SPDX-License-Identifier: LicenseRef-Objective-Holdings-SAL-1.0
// Source-available, not open source. Use is subject to LICENSE.md in the repository root.
using System.Text.Json.Nodes;
using OpenEndpoints.Merge;
using OpenEndpoints.Merge.Diagnostics;
using OpenEndpoints.Merge.Documents;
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
    [Arguments("1.1")]
    [Arguments("1.01")]
    [Arguments("2.0")]
    public async Task A_format_other_than_exactly_1_0_is_refused(string format)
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
    [Arguments("version", "1.0")] // the precursor dialect's API version (OT-CAT-001)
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
              {"name":"Shape","entry":"union","cases":[{"id":"Circle","name":"Circle"}]},
              {"name":"Item","entry":"object","members":[{"name":"id","type":"uuid","position":0}]}
            ]
            """u8
        );
        catalog["closedUses"] = new JsonArray("Page<int32>");

        var result = Merge(catalog);

        await Assert.That(result.Succeeded).IsTrue();
        await Assert.That(result.Catalog!["closedUses"]!.AsArray().Count).IsEqualTo(1);
        await Assert.That(result.Catalog["types"]!.AsArray().Count).IsEqualTo(3);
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
        var result = Merge(WithOperation(mount, servicePattern, operationPattern, hubPattern));

        await Assert.That(result.Succeeded).IsFalse();
        var refusal = result.Report.Diagnostics.Single(static d =>
            d.Code == OemCodes.DuplicateMount
        );
        await Assert.That(refusal.Location).IsEqualTo("/services/0/mount");
        await Assert.That(result.RouteTable).IsNull();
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

        var result = Merge(catalog);

        await Assert.That(result.Succeeded).IsFalse();
        await Assert
            .That(result.Report.Diagnostics.Any(static d => d.Code == OemCodes.DuplicateMount))
            .IsTrue();
    }

    // Case is folded for ASCII only: a dotless i is not an i, so this is no collision.
    [Test]
    public async Task A_mount_is_not_joined_to_a_path_by_a_culture_rule()
    {
        var result = Merge(WithOperation("orders/info", "orders", "\u0131nfo", null));

        await Assert.That(result.Succeeded).IsTrue();
        await Assert
            .That(result.Report.Diagnostics.Any(static d => d.Code == OemCodes.DuplicateMount))
            .IsFalse();
    }

    [Test]
    public async Task A_mount_beside_but_not_equal_to_a_rest_path_is_kept()
    {
        var result = Merge(WithOperation("orders/pings", "orders", "ping", null));

        await Assert.That(result.Succeeded).IsTrue();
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
        var service = catalog["services"]![0]!.AsObject();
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
