// Copyright (c) 2026 Objective Holdings Inc.
// SPDX-License-Identifier: LicenseRef-Objective-Holdings-SAL-1.0
// Source-available, not open source. Use is subject to LICENSE.md in the repository root.
using System.Text.Json;
using Microsoft.CodeAnalysis;
using TUnit.Assertions;
using TUnit.Core;

namespace OpenEndpoints.Generator.Tests;

/// <summary>
/// Pins the previously unkept probe rows of <c>docs/readiness-first-hubs.md</c> (issue #19 item
/// 13): unary and server-stream hub operations with a <c>uuid</c> path parameter,
/// <c>DateOnly</c> / <c>DateOnly?</c>, <c>DateTimeOffset</c> / <c>DateTimeOffset?</c>, and
/// <c>IReadOnlyList&lt;Guid&gt;</c> across catalog 1.0, OpenAPI 3.2, and generated REST codecs.
/// Also pins that <c>DocumentComposer</c> and <c>RuntimeComposer</c> currently process
/// <c>IEndpoint</c> types only: hub operations listing <c>rest</c> do not emit OpenAPI paths or
/// REST handlers.
/// </summary>
public sealed class ReadinessFirstHubsProbeTests
{
    private const string PROBE_TYPES = """
        [System.Runtime.Serialization.DataContract]
        public sealed record ItemRecord
        {
            [System.Runtime.Serialization.DataMember] public required DateOnly EffectiveOn { get; init; }
            [System.Runtime.Serialization.DataMember] public DateOnly? ExpiresOn { get; init; }
            [System.Runtime.Serialization.DataMember] public required Guid Id { get; init; }
            [System.Runtime.Serialization.DataMember] public required DateTimeOffset OccurredAt { get; init; }
            [System.Runtime.Serialization.DataMember] public Guid? RelatedId { get; init; }
            [System.Runtime.Serialization.DataMember] public required IReadOnlyList<Guid> Tags { get; init; }
            [System.Runtime.Serialization.DataMember] public DateTimeOffset? UpdatedAt { get; init; }
        }

        [System.Runtime.Serialization.DataContract]
        public sealed record SearchRequest
        {
            [System.Runtime.Serialization.DataMember] public DateOnly? FromDate { get; init; }
            [System.Runtime.Serialization.DataMember] public required string Query { get; init; }
            [System.Runtime.Serialization.DataMember] public DateTimeOffset? Since { get; init; }
        }

        [System.Runtime.Serialization.DataContract]
        public sealed record StreamRequest
        {
            [System.Runtime.Serialization.DataMember] public DateTimeOffset? CursorAt { get; init; }
            [System.Runtime.Serialization.DataMember] public required IReadOnlyList<Guid> ItemIds { get; init; }
        }
        """;

    private const string HUB_SOURCE =
        "\nnamespace Probe;\n\n"
        + PROBE_TYPES
        + "\n\n"
        + """
        public sealed class ItemParams
        {
            public required Guid Id { get; init; }
        }

        public sealed class ItemsService : ICatalogService
        {
            public static string Id => "items";
            public static string Pattern => "v1";
            public static string Mount => "items/.well-known/items";
            public static IReadOnlyCollection<Enum>? Roles => null;
            public static void RegisterHubs()
            {
                ItemsHub.Register();
            }
        }

        public sealed class ItemsHub : Hub<ItemsHub>, IHub
        {
            public static string Id => "items";
            public static string Pattern => "items";
            public static IReadOnlyCollection<Enum>? Roles => null;

            public sealed class GetOperation : IHubOperation<ItemParams, ItemRecord, ItemRecord>
            {
                public static string Name => "Get";
                public static string Pattern => "items/{id}";
                public static OperationShapes Shape => OperationShapes.Unary;
                public static EndpointMethods Method => EndpointMethods.Get;
                public static IReadOnlyCollection<string> Transports => ["rest", "websocket", "webtransport"];
                public static IReadOnlyCollection<HttpStatusCode> Problems => [HttpStatusCode.NotFound];
            }

            public sealed class SearchOperation : IHubOperation<SearchRequest, ItemRecord>
            {
                public static string Name => "Search";
                public static string Pattern => "search";
                public static OperationShapes Shape => OperationShapes.Unary;
                public static EndpointMethods Method => EndpointMethods.Post;
                public static IReadOnlyCollection<string> Transports => ["rest", "websocket", "webtransport"];
                public static IReadOnlyCollection<HttpStatusCode> Problems => [HttpStatusCode.BadRequest];
            }

            public sealed class StreamOperation : IHubOperation<StreamRequest, ItemRecord>
            {
                public static string Name => "Stream";
                public static string Pattern => "stream";
                public static OperationShapes Shape => OperationShapes.ServerStream;
                public static EndpointMethods Method => EndpointMethods.Post;
                public static IReadOnlyCollection<string> Transports => ["rest", "websocket", "webtransport"];
                public static IReadOnlyCollection<HttpStatusCode> Problems => [HttpStatusCode.BadRequest];
            }

            public sealed class StreamSessionOnlyOperation : IHubOperation<StreamRequest, ItemRecord>
            {
                public static string Name => "StreamSessionOnly";
                public static string Pattern => "stream-session";
                public static OperationShapes Shape => OperationShapes.ServerStream;
                public static EndpointMethods Method => EndpointMethods.Post;
                public static IReadOnlyCollection<string> Transports => ["websocket", "webtransport"];
                public static IReadOnlyCollection<HttpStatusCode> Problems => [];
            }
        }
        """;

    private const string REST_ENDPOINT_SOURCE =
        "\nnamespace Probe;\n\n"
        + PROBE_TYPES
        + "\n\n"
        + """
        public sealed class EchoItem : RequestResponseEndpoint<EchoItem, ItemRecord, ItemRecord>, IEndpoint
        {
            public static string Pattern => "/items";
            public static EndpointMethods Method => EndpointMethods.Post;
            public static string Name => "EchoItem";
            public static string DisplayName => "Echo item";
            public static string Description => "Echoes an item record.";
            public static IReadOnlyCollection<HttpStatusCode> Problems => [];
            public static IReadOnlyCollection<Enum>? Roles => null;
            public override ValueTask<EndpointResult<ItemRecord>> HandleAsync(
                ItemRecord request,
                CancellationToken cancellationToken
            ) => throw new NotSupportedException();
        }
        """;

    [Test]
    public async Task Unary_server_stream_and_uuid_path_parameter_emit_in_catalog_1_0()
    {
        var (json, diagnostics, _) = CompilationHost.ComposeCatalog(
            CompilationHost.CatalogOptions("Items", "1.0"),
            Snippets.Usings + HUB_SOURCE
        );

        await Assert
            .That(string.Join("\n", diagnostics.Select(static d => d.ToString())))
            .IsEqualTo(string.Empty);
        await Assert.That(json).IsNotNull();
        await AssertCatalogCheck(json!);

        using var catalog = JsonDocument.Parse(json!);
        var operations = catalog
            .RootElement.GetProperty("services"u8)[0]
            .GetProperty("hubs"u8)[0]
            .GetProperty("operations"u8)
            .EnumerateArray()
            .ToDictionary(
                static o => o.GetProperty("name"u8).GetString()!,
                StringComparer.Ordinal
            );

        await Assert
            .That(operations.Keys)
            .IsEquivalentTo(new[] { "Get", "Search", "Stream", "StreamSessionOnly" });

        var get = operations["Get"];
        await Assert.That(get.GetProperty("shape"u8).GetString()).IsEqualTo("unary");
        await Assert.That(get.GetProperty("method"u8).GetString()).IsEqualTo("GET");
        await Assert.That(get.GetProperty("pattern"u8).GetString()).IsEqualTo("items/{id}");
        await Assert
            .That(
                get.GetProperty("transports"u8)
                    .EnumerateArray()
                    .Select(static t => t.GetString()!)
                    .ToArray()
            )
            .IsEquivalentTo(new[] { "rest", "websocket", "webtransport" });
        await Assert.That(get.GetProperty("parameters"u8).GetArrayLength()).IsEqualTo(1);
        var idParam = get.GetProperty("parameters"u8)[0];
        await Assert.That(idParam.GetProperty("name"u8).GetString()).IsEqualTo("id");
        await Assert.That(idParam.GetProperty("type"u8).GetString()).IsEqualTo("uuid");
        await Assert.That(get.TryGetProperty("request"u8, out _)).IsFalse();
        await Assert.That(get.GetProperty("response"u8).GetString()).IsEqualTo("ItemRecord");
        await Assert
            .That(
                get.GetProperty("problems"u8)
                    .EnumerateArray()
                    .Select(static p => p.GetInt32())
                    .ToArray()
            )
            .IsEquivalentTo(new[] { 404 });

        var search = operations["Search"];
        await Assert.That(search.GetProperty("shape"u8).GetString()).IsEqualTo("unary");
        await Assert.That(search.GetProperty("method"u8).GetString()).IsEqualTo("POST");
        await Assert.That(search.GetProperty("pattern"u8).GetString()).IsEqualTo("search");
        await Assert
            .That(
                search
                    .GetProperty("transports"u8)
                    .EnumerateArray()
                    .Select(static t => t.GetString()!)
                    .ToArray()
            )
            .IsEquivalentTo(new[] { "rest", "websocket", "webtransport" });
        await Assert.That(search.GetProperty("parameters"u8).GetArrayLength()).IsEqualTo(0);
        await Assert.That(search.GetProperty("request"u8).GetString()).IsEqualTo("SearchRequest");
        await Assert.That(search.GetProperty("response"u8).GetString()).IsEqualTo("ItemRecord");
        await Assert
            .That(
                search
                    .GetProperty("problems"u8)
                    .EnumerateArray()
                    .Select(static p => p.GetInt32())
                    .ToArray()
            )
            .IsEquivalentTo(new[] { 400 });

        var stream = operations["Stream"];
        await Assert.That(stream.GetProperty("shape"u8).GetString()).IsEqualTo("server-stream");
        await Assert.That(stream.GetProperty("method"u8).GetString()).IsEqualTo("POST");
        await Assert.That(stream.GetProperty("pattern"u8).GetString()).IsEqualTo("stream");
        await Assert
            .That(
                stream
                    .GetProperty("transports"u8)
                    .EnumerateArray()
                    .Select(static t => t.GetString()!)
                    .ToArray()
            )
            .IsEquivalentTo(new[] { "rest", "websocket", "webtransport" });
        await Assert.That(stream.GetProperty("parameters"u8).GetArrayLength()).IsEqualTo(0);
        await Assert.That(stream.GetProperty("request"u8).GetString()).IsEqualTo("StreamRequest");
        await Assert.That(stream.GetProperty("response"u8).GetString()).IsEqualTo("ItemRecord");
        await Assert
            .That(
                stream
                    .GetProperty("problems"u8)
                    .EnumerateArray()
                    .Select(static p => p.GetInt32())
                    .ToArray()
            )
            .IsEquivalentTo(new[] { 400 });

        var streamSessionOnly = operations["StreamSessionOnly"];
        await Assert
            .That(streamSessionOnly.GetProperty("shape"u8).GetString())
            .IsEqualTo("server-stream");
        await Assert.That(streamSessionOnly.TryGetProperty("method"u8, out _)).IsFalse();
        await Assert
            .That(streamSessionOnly.GetProperty("pattern"u8).GetString())
            .IsEqualTo("stream-session");
        await Assert
            .That(
                streamSessionOnly
                    .GetProperty("transports"u8)
                    .EnumerateArray()
                    .Select(static t => t.GetString()!)
                    .ToArray()
            )
            .IsEquivalentTo(new[] { "websocket", "webtransport" });
        await Assert
            .That(streamSessionOnly.GetProperty("parameters"u8).GetArrayLength())
            .IsEqualTo(0);
        await Assert
            .That(streamSessionOnly.GetProperty("request"u8).GetString())
            .IsEqualTo("StreamRequest");
        await Assert
            .That(streamSessionOnly.GetProperty("response"u8).GetString())
            .IsEqualTo("ItemRecord");
        await Assert
            .That(streamSessionOnly.GetProperty("problems"u8).GetArrayLength())
            .IsEqualTo(0);
    }

    [Test]
    public async Task DateOnly_DateTimeOffset_and_Guid_list_members_emit_their_catalog_kinds()
    {
        var (json, diagnostics, _) = CompilationHost.ComposeCatalog(
            CompilationHost.CatalogOptions("Items", "1.0"),
            Snippets.Usings + HUB_SOURCE
        );

        await Assert
            .That(string.Join("\n", diagnostics.Select(static d => d.ToString())))
            .IsEqualTo(string.Empty);
        await Assert.That(json).IsNotNull();

        using var catalog = JsonDocument.Parse(json!);
        var members = new Dictionary<string, string>(StringComparer.Ordinal);
        foreach (var type in catalog.RootElement.GetProperty("types"u8).EnumerateArray())
        {
            var typeName = type.GetProperty("name"u8).GetString()!;
            foreach (var member in type.GetProperty("members"u8).EnumerateArray())
            {
                members[typeName + "." + member.GetProperty("name"u8).GetString()!] = member
                    .GetProperty("type"u8)
                    .GetString()!;
            }
        }

        await Assert.That(members["ItemRecord.effectiveOn"]).IsEqualTo("date");
        await Assert.That(members["ItemRecord.expiresOn"]).IsEqualTo("nullable<date>");
        await Assert.That(members["ItemRecord.id"]).IsEqualTo("uuid");
        await Assert.That(members["ItemRecord.occurredAt"]).IsEqualTo("datetime");
        await Assert.That(members["ItemRecord.relatedId"]).IsEqualTo("nullable<uuid>");
        await Assert.That(members["ItemRecord.tags"]).IsEqualTo("list<uuid>");
        await Assert.That(members["ItemRecord.updatedAt"]).IsEqualTo("nullable<datetime>");
        await Assert.That(members["SearchRequest.fromDate"]).IsEqualTo("nullable<date>");
        await Assert.That(members["SearchRequest.query"]).IsEqualTo("string");
        await Assert.That(members["SearchRequest.since"]).IsEqualTo("nullable<datetime>");
        await Assert.That(members["StreamRequest.cursorAt"]).IsEqualTo("nullable<datetime>");
        await Assert.That(members["StreamRequest.itemIds"]).IsEqualTo("list<uuid>");
    }

    [Test]
    public async Task Hub_operations_listing_rest_do_not_emit_openapi_paths_or_rest_handlers()
    {
        // Doc-vs-code gap pinned as currently implemented:
        // DocumentComposer.Route discovers IEndpoint and IGroup types only, and RuntimeComposer
        // emits handlers only for those routes (plus 405 MapNotAllowed for hub operations without
        // "rest"). Hub operations that list "rest" are written to the catalog, not to OpenAPI 3.2
        // paths or generated REST handlers.
        var source = Snippets.Usings + HUB_SOURCE;
        var properties = CompilationHost.Defaults();
        properties["build_property.OpenEndpointsRuntime"] = "true";
        properties["build_property.OpenEndpointsCatalog"] = "true";
        properties["build_property.OpenEndpointsCatalogTitle"] = "Items";
        properties["build_property.OpenEndpointsCatalogVersion"] = "1.0";

        var (run, output) = CompilationHost.RunAndCompile(source, properties);

        await Assert
            .That(string.Join("\n", run.Diagnostics.Select(static d => d.ToString())))
            .IsEqualTo(string.Empty);
        await Assert
            .That(
                output
                    .Where(static d => d.Severity >= DiagnosticSeverity.Warning)
                    .Select(static d => d.ToString())
                    .ToArray()
            )
            .IsEmpty();

        var generated = run.Results[0].GeneratedSources;
        var catalog = generated
            .Single(static s => s.HintName == "OpenEndpointsCatalog.g.cs")
            .SourceText.ToString();
        var document = generated
            .Single(static s => s.HintName == "OpenEndpointsDocument.g.cs")
            .SourceText.ToString();
        var registration = generated
            .Single(static s => s.HintName == "OpenEndpointsRegistration.g.cs")
            .SourceText.ToString();

        await Assert.That(catalog).Contains("\"items/{id}\"");
        await Assert.That(catalog).Contains("\"search\"");
        await Assert.That(catalog).Contains("\"stream\"");
        await Assert.That(catalog).Contains("\"stream-session\"");

        await Assert.That(document).DoesNotContain("/v1/items");
        await Assert.That(document).DoesNotContain("items/{id}");

        var (composedDoc, docDiagnostics, _) = CompilationHost.Compose(source);
        await Assert
            .That(string.Join("\n", docDiagnostics.Select(static d => d.ToString())))
            .IsEqualTo(string.Empty);
        using var openApi = JsonDocument.Parse(composedDoc!);
        await Assert
            .That(
                openApi
                    .RootElement.GetProperty("paths"u8)
                    .EnumerateObject()
                    .Select(static p => p.Name)
                    .ToArray()
            )
            .IsEmpty();

        await Assert
            .That(registration)
            .Contains(
                "global::OpenEndpoints.Runtime.GeneratedHandlers.MapNotAllowed(endpoints, \"/v1/items/stream-session\");"
            );
        await Assert.That(registration).DoesNotContain("/v1/items/items/{id}");
        await Assert.That(registration).DoesNotContain("/v1/items/search");
        await Assert.That(registration).DoesNotContain("/v1/items/stream\"");
        await Assert.That(registration).DoesNotContain("ReadJsonAsync");
        await Assert.That(registration).DoesNotContain("WriteAsync");
    }

    [Test]
    public async Task DateOnly_DateTimeOffset_and_Guid_list_members_project_to_openapi_32_slot_schemas()
    {
        var dateExpected = SlotProjectionTests.SlotProjection("date");
        var dateTimeExpected = SlotProjectionTests.SlotProjection("datetime");
        var uuidExpected = SlotProjectionTests.SlotProjection("uuid");

        var (json, diagnostics, _) = CompilationHost.Compose(
            Snippets.GetEndpoint(responseType: "ItemRecord", extraTypes: PROBE_TYPES)
        );

        await Assert
            .That(string.Join("\n", diagnostics.Select(static d => d.ToString())))
            .IsEqualTo(string.Empty);
        await Assert.That(json).IsNotNull();
        await OpenApi32ValidationTests.AssertValid(json!);

        using var document = JsonDocument.Parse(json!);
        var properties = document
            .RootElement.GetProperty("components"u8)
            .GetProperty("schemas"u8)
            .GetProperty("ItemRecord"u8)
            .GetProperty("properties"u8);

        await Assert
            .That(SlotProjectionTests.Same(properties.GetProperty("effectiveOn"u8), dateExpected))
            .IsTrue();
        await AssertNullableProjection(properties.GetProperty("expiresOn"u8), dateExpected);

        await Assert
            .That(
                SlotProjectionTests.Same(properties.GetProperty("occurredAt"u8), dateTimeExpected)
            )
            .IsTrue();
        await AssertNullableProjection(properties.GetProperty("updatedAt"u8), dateTimeExpected);

        await Assert
            .That(SlotProjectionTests.Same(properties.GetProperty("id"u8), uuidExpected))
            .IsTrue();
        await AssertNullableProjection(properties.GetProperty("relatedId"u8), uuidExpected);

        var tags = properties.GetProperty("tags"u8);
        await Assert.That(tags.GetProperty("type"u8).GetString()).IsEqualTo("array");
        await Assert
            .That(SlotProjectionTests.Same(tags.GetProperty("items"u8), uuidExpected))
            .IsTrue();
    }

    [Test]
    public async Task Rest_endpoint_with_DateOnly_DateTimeOffset_and_Guid_list_members_emits_codecs_and_compiles_clean()
    {
        var properties = CompilationHost.Defaults();
        properties["build_property.OpenEndpointsRuntime"] = "true";

        var (run, output) = CompilationHost.RunAndCompile(
            Snippets.Usings + REST_ENDPOINT_SOURCE,
            properties
        );

        await Assert
            .That(string.Join("\n", run.Diagnostics.Select(static d => d.ToString())))
            .IsEqualTo(string.Empty);
        await Assert
            .That(
                output
                    .Where(static d => d.Severity >= DiagnosticSeverity.Warning)
                    .Select(static d => d.ToString())
                    .ToArray()
            )
            .IsEmpty();
        await Assert
            .That(
                run.Results[0]
                    .GeneratedSources.Any(static s =>
                        s.HintName.Contains("ItemRecord", StringComparison.Ordinal)
                    )
            )
            .IsTrue();
    }

    private static async Task AssertNullableProjection(JsonElement actual, JsonElement expected)
    {
        var type = actual.GetProperty("type"u8);
        await Assert.That(type.ValueKind).IsEqualTo(JsonValueKind.Array);
        await Assert
            .That(string.Join(",", type.EnumerateArray().Select(static t => t.GetString())))
            .IsEqualTo("string,null");
        foreach (
            var keyword in expected
                .EnumerateObject()
                .Where(static k => !string.Equals(k.Name, "type", StringComparison.Ordinal))
        )
        {
            await Assert
                .That(JsonElement.DeepEquals(actual.GetProperty(keyword.Name), keyword.Value))
                .IsTrue();
        }
    }

    private static async Task AssertCatalogCheck(string catalog)
    {
        var findings = new OpenTransport.Validation.CatalogChecker().Check(catalog);
        await Assert
            .That(
                string.Join(
                    "\n",
                    findings.Select(static f => f.Code + " " + f.Path + " " + f.Message)
                )
            )
            .IsEqualTo(string.Empty);
    }
}
