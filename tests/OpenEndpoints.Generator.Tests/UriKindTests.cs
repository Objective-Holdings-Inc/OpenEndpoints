// Copyright (c) 2026 Objective Holdings Inc.
// SPDX-License-Identifier: LicenseRef-Objective-Holdings-SAL-1.0
// Source-available, not open source. Use is subject to LICENSE.md in the repository root.
using System.Globalization;
using System.Text.Json;
using TUnit.Assertions;
using TUnit.Core;

namespace OpenEndpoints.Generator.Tests;

/// <summary>
/// OpenEndpoints#35 (spec OT-WIRE-420 to 422, OT-CAT-062; point P82): a <c>System.Uri</c> is the
/// catalog kind <c>uri</c> in a member, a nullable member and a list item, and its OpenAPI schema is
/// the <c>openapi.schema</c> of <c>uri</c> in the spec's <c>slots.json</c> (see
/// <c>SlotProjectionTests</c>). A <c>Uri</c> is never a map key, a client default or a path
/// parameter; the emitter refuses each with the catalog code of the rule.
/// </summary>
public sealed class UriKindTests
{
    private const string Types = """
        [DataContract]
        public sealed record Bookmark
        {
            [DataMember(Order = 0)] public required Uri Link { get; init; }
            [DataMember(Order = 1)] public Uri? Next { get; init; }
            [DataMember(Order = 2)] public required IReadOnlyList<Uri> Mirrors { get; init; }
        }

        [DataContract]
        public enum Color { [EnumMember] Red = 0, [EnumMember] Green = 1 }
        """;

    private const string BookmarkOperation = """
        public sealed class BookmarkOperation : IHubOperation<Bookmark, Bookmark>
        {
            public static string Name => "Bookmark";
            public static string Pattern => "bookmark";
            public static OperationShapes Shape => OperationShapes.Unary;
            public static EndpointMethods Method => EndpointMethods.Post;
            public static IReadOnlyCollection<string> Transports => ["websocket", "webtransport"];
            public static IReadOnlyCollection<HttpStatusCode> Problems => [];
        }
        """;

    private const string LookupOperation = """
        public sealed class LookupParams
        {
            public required PARAMETER_TYPE Key { get; init; }
        }

        public sealed class LookupOperation : IHubOperation<LookupParams, Message, Message>
        {
            public static string Name => "Lookup";
            public static string Pattern => "lookup/{key}";
            public static OperationShapes Shape => OperationShapes.Unary;
            public static EndpointMethods Method => EndpointMethods.Get;
            public static IReadOnlyCollection<string> Transports => ["rest", "websocket", "webtransport"];
            public static IReadOnlyCollection<HttpStatusCode> Problems => [];
        }
        """;

    [Test]
    public async Task A_Uri_member_is_the_uri_kind_of_the_catalog()
    {
        var (json, diagnostics, _) = CompilationHost.ComposeCatalog(
            Snippets.ChatHub(extraTypes: Types, extraOps: BookmarkOperation)
        );

        await Assert
            .That(string.Join("\n", diagnostics.Select(static d => d.ToString())))
            .IsEqualTo(string.Empty);
        using var catalog = JsonDocument.Parse(json!);
        var bookmark = catalog
            .RootElement.GetProperty("types"u8)
            .EnumerateArray()
            .Single(static t => t.GetProperty("name"u8).GetString() == "Bookmark");
        var members = bookmark
            .GetProperty("members"u8)
            .EnumerateArray()
            .ToDictionary(
                static m => m.GetProperty("name"u8).GetString()!,
                static m => m.GetProperty("type"u8).GetString()!
            );

        await Assert.That(members["link"]).IsEqualTo("uri");
        await Assert.That(members["next"]).IsEqualTo("nullable<uri>");
        await Assert.That(members["mirrors"]).IsEqualTo("list<uri>");
    }

    [Test]
    public async Task A_Uri_map_key_is_refused_as_invalid_map_key()
    {
        var (json, diagnostics, _) = CompilationHost.ComposeCatalog(
            Snippets.ChatHub(
                extraTypes: MemberType("IReadOnlyDictionary<Uri, int>"),
                extraOps: BookmarkOperation
            )
        );

        await Assert.That(json).IsNull();
        var diagnostic = diagnostics.Single(static d => d.Id == "OTS0026");
        await Assert
            .That(diagnostic.GetMessage(CultureInfo.InvariantCulture))
            .StartsWith("invalid-map-key: map key 'Uri'");
    }

    [Test]
    public async Task A_Uri_client_default_is_refused_as_client_default_ineligible()
    {
        var (json, diagnostics, _) = CompilationHost.ComposeCatalog(
            Snippets.ChatHub(
                extraTypes: MemberType(
                    "Uri",
                    "[global::OpenTransport.Serialization.ClientDefault] "
                ),
                extraOps: BookmarkOperation
            )
        );

        await Assert.That(json).IsNull();
        var diagnostic = diagnostics.Single(static d => d.Id == "OTS0036");
        await Assert
            .That(diagnostic.GetMessage(CultureInfo.InvariantCulture))
            .StartsWith("client-default-ineligible: ");
    }

    [Test]
    [Arguments("Uri", "uri")]
    [Arguments("decimal", "decimal128")]
    [Arguments("Guid?", "nullable<uuid>")]
    [Arguments("IReadOnlyList<Guid>", "list<uuid>")]
    [Arguments("Bookmark", "Bookmark")]
    [Arguments("Color?", "nullable<Color>")]
    [Arguments("double", "binary64")]
    [Arguments("byte[]", "bytes")]
    public async Task A_path_parameter_that_is_not_a_path_kind_is_refused_as_invalid_parameter_type(
        string type,
        string kind
    )
    {
        var (json, diagnostics, _) = CompilationHost.ComposeCatalog(
            Snippets.ChatHub(
                extraTypes: Types,
                extraOps: LookupOperation.Replace("PARAMETER_TYPE", type, StringComparison.Ordinal)
            )
        );

        await Assert.That(json).IsNull();
        await Assert.That(diagnostics.Any(static d => d.Id == "OE0031")).IsFalse();
        await Assert
            .That(
                diagnostics
                    .Single(static d => d.Id == "OE0039")
                    .GetMessage(CultureInfo.InvariantCulture)
            )
            .IsEqualTo(
                $"invalid-parameter-type: 'LookupOperation' path parameter 'key' is of type {kind}; OT-CAT-062: a path parameter is a boolean, string, uuid, date, time, datetime, an integer kind or an enum, never nullable"
            );
    }

    // A type the catalog has no expression for is the same refusal as any other type that is no path
    // kind (issue 41), not a statement that the operation's metadata is not constant.
    [Test]
    [Arguments("int[]")]
    [Arguments("dynamic")]
    public async Task A_path_parameter_with_no_catalog_expression_is_invalid_parameter_type(
        string type
    )
    {
        var (json, diagnostics, _) = CompilationHost.ComposeCatalog(
            Snippets.ChatHub(
                extraTypes: Types,
                extraOps: LookupOperation.Replace("PARAMETER_TYPE", type, StringComparison.Ordinal)
            )
        );

        await Assert.That(json).IsNull();
        await Assert.That(diagnostics.Any(static d => d.Id == "OE0031")).IsFalse();
        await Assert
            .That(
                diagnostics
                    .Single(static d => d.Id == "OE0039")
                    .GetMessage(CultureInfo.InvariantCulture)
            )
            .IsEqualTo(
                $"invalid-parameter-type: 'LookupOperation' path parameter 'key' is of type {type}; OT-CAT-062: a path parameter is a boolean, string, uuid, date, time, datetime, an integer kind or an enum, never nullable"
            );
    }

    // A [Flags] enum is an enum, so it is accepted as a path parameter (issue 41).
    [Test]
    public async Task A_Flags_enum_path_parameter_is_accepted_as_an_enum()
    {
        var (json, diagnostics, _) = CompilationHost.ComposeCatalog(
            Snippets.ChatHub(
                extraTypes: Types
                    + """

                    [Flags]
                    [DataContract]
                    public enum Permissions
                    {
                        [EnumMember] None = 0,
                        [EnumMember] Read = 1,
                        [EnumMember] Write = 2,
                    }
                    """,
                extraOps: LookupOperation.Replace(
                    "PARAMETER_TYPE",
                    "Permissions",
                    StringComparison.Ordinal
                )
            )
        );

        await Assert
            .That(string.Join("\n", diagnostics.Select(static d => d.ToString())))
            .IsEqualTo(string.Empty);
        await Assert.That(json).IsNotNull();
        using var catalog = JsonDocument.Parse(json!);
        var parameter = catalog
            .RootElement.GetProperty("services"u8)[0]
            .GetProperty("hubs"u8)[0]
            .GetProperty("operations"u8)
            .EnumerateArray()
            .Single(static o => o.GetProperty("name"u8).GetString() == "Lookup")
            .GetProperty("parameters"u8)[0];
        await Assert.That(parameter.GetProperty("type"u8).GetString()).IsEqualTo("Permissions");
    }

    [Test]
    [Arguments("Guid")]
    [Arguments("string")]
    [Arguments("long")]
    [Arguments("DateOnly")]
    [Arguments("TimeOnly")]
    [Arguments("DateTimeOffset")]
    [Arguments("bool")]
    [Arguments("Color")]
    public async Task A_path_parameter_of_a_path_kind_is_accepted(string type)
    {
        var (json, diagnostics, _) = CompilationHost.ComposeCatalog(
            Snippets.ChatHub(
                extraTypes: Types,
                extraOps: LookupOperation.Replace("PARAMETER_TYPE", type, StringComparison.Ordinal)
            )
        );

        await Assert
            .That(string.Join("\n", diagnostics.Select(static d => d.ToString())))
            .IsEqualTo(string.Empty);
        await Assert.That(json).IsNotNull();
    }

    [Test]
    public async Task A_Uri_in_a_REST_body_and_response_is_the_uri_slot_projection()
    {
        var expected = SlotProjectionTests.SlotProjection("uri");
        var (json, diagnostics, _) = CompilationHost.Compose(
            Snippets.GetEndpoint(responseType: "Bookmark", extraTypes: Types)
        );

        await Assert
            .That(string.Join("\n", diagnostics.Select(static d => d.ToString())))
            .IsEqualTo(string.Empty);
        using var document = JsonDocument.Parse(json!);
        var properties = document
            .RootElement.GetProperty("components"u8)
            .GetProperty("schemas"u8)
            .GetProperty("Bookmark"u8)
            .GetProperty("properties"u8);

        await Assert
            .That(SlotProjectionTests.Same(properties.GetProperty("link"u8), expected))
            .IsTrue();
        await Assert
            .That(
                SlotProjectionTests.Same(
                    properties.GetProperty("mirrors"u8).GetProperty("items"u8),
                    expected
                )
            )
            .IsTrue();
        var next = properties.GetProperty("next"u8);
        await Assert
            .That(
                string.Join(
                    ",",
                    next.GetProperty("type"u8).EnumerateArray().Select(static t => t.GetString())
                )
            )
            .IsEqualTo("string,null");
        foreach (var keyword in expected.EnumerateObject().Where(static k => k.Name != "type"))
        {
            await Assert
                .That(JsonElement.DeepEquals(next.GetProperty(keyword.Name), keyword.Value))
                .IsTrue();
        }
    }

    private static string MemberType(string type, string attributes = "") => $$"""
        [DataContract]
        public sealed record Bookmark
        {
            [DataMember(Order = 0)] {{attributes}}public required {{type}} Link { get; init; }
        }
        """;
}
