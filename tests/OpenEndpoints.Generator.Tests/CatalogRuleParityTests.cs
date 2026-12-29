// Copyright (c) 2026 Objective Holdings Inc.
// SPDX-License-Identifier: LicenseRef-Objective-Holdings-SAL-1.0
// Source-available, not open source. Use is subject to LICENSE.md in the repository root.
using OpenEndpoints.Generator;
using TUnit.Assertions;
using TUnit.Core;

namespace OpenEndpoints.Generator.Tests;

public sealed class CatalogRuleParityTests
{
    [Test]
    public async Task Nullable_request_on_post_unary_is_refused_with_OE0031()
    {
        var source = OperationSource(
            requestType: "Message?",
            responseType: "Message",
            shape: "OperationShapes.Unary",
            method: "EndpointMethods.Post"
        );

        var (json, diagnostics, _) = CompilationHost.ComposeCatalog(source);

        await Assert.That(json).IsNull();
        await Assert.That(diagnostics.Any(static d => d.Id == "OE0031")).IsTrue();
    }

    [Test]
    public async Task Nullable_response_is_refused_with_OE0031()
    {
        var source = OperationSource(
            requestType: "Message",
            responseType: "int?",
            shape: "OperationShapes.Unary",
            method: "EndpointMethods.Post"
        );

        var (json, diagnostics, _) = CompilationHost.ComposeCatalog(source);

        await Assert.That(json).IsNull();
        await Assert.That(diagnostics.Any(static d => d.Id == "OE0031")).IsTrue();
    }

    [Test]
    public async Task Nullable_request_on_omitted_get_unary_is_allowed()
    {
        var source = OperationSource(
            requestType: "Message?",
            responseType: "Message",
            shape: "OperationShapes.Unary",
            method: "EndpointMethods.Get"
        );

        var (json, diagnostics, _) = CompilationHost.ComposeCatalog(source);

        await Assert.That(diagnostics.IsDefaultOrEmpty).IsTrue();
        await Assert.That(json).IsNotNull();
    }

    [Test]
    public async Task Reserved_operation_name_Session_is_refused_with_OE0031()
    {
        var source = OperationSource(name: "Session");

        var (json, diagnostics, _) = CompilationHost.ComposeCatalog(source);

        await Assert.That(json).IsNull();
        await Assert.That(diagnostics.Any(static d => d.Id == "OE0031")).IsTrue();
    }

    [Test]
    public async Task Non_push_OpenClientChannel_on_hub_with_push_is_refused_with_OE0031()
    {
        var pushOp = """
            public sealed class NotifyOperation : IHubOperation<Message, Message>
            {
                public static string Name => "Notify";
                public static string Pattern => "notify";
                public static OperationShapes Shape => OperationShapes.Push;
                public static EndpointMethods Method => EndpointMethods.Post;
                public static IReadOnlyCollection<string> Transports => ["websocket", "webtransport"];
                public static IReadOnlyCollection<HttpStatusCode> Problems => [];
            }
            """;
        var source = OperationSource(name: "OpenClientChannel", extraOps: pushOp);

        var (json, diagnostics, _) = CompilationHost.ComposeCatalog(source);

        await Assert.That(json).IsNull();
        await Assert.That(diagnostics.Any(static d => d.Id == "OE0031")).IsTrue();
    }

    [Test]
    public async Task Push_operation_named_OpenClientChannel_is_allowed()
    {
        var source = OperationSource(
            name: "OpenClientChannel",
            shape: "OperationShapes.Push",
            method: "EndpointMethods.Post"
        );

        var (json, diagnostics, _) = CompilationHost.ComposeCatalog(source);

        await Assert.That(diagnostics.IsDefaultOrEmpty).IsTrue();
        await Assert.That(json).IsNotNull();
    }

    [Test]
    public async Task Non_push_OpenClientChannel_on_hub_without_push_is_allowed()
    {
        var source = OperationSource(name: "OpenClientChannel");

        var (json, diagnostics, _) = CompilationHost.ComposeCatalog(source);

        await Assert.That(diagnostics.IsDefaultOrEmpty).IsTrue();
        await Assert.That(json).IsNotNull();
    }

    [Test]
    [Arguments("request", "Request")]
    [Arguments("call", "Call")]
    [Arguments("session", "Session")]
    [Arguments("cancellationToken", "CancellationToken")]
    public async Task Reserved_path_parameter_name_is_refused_with_OE0031(
        string paramName,
        string propName
    )
    {
        var source =
            "#nullable enable\n"
            + Snippets.Usings
            + $$"""

            using System.Runtime.Serialization;

            namespace Probe;

            [DataContract]
            public sealed record Message
            {
                [property: DataMember(Order = 0)]
                public required string Text { get; init; }
            }

            public sealed class BadParams
            {
                public string {{propName}} { get; init; } = string.Empty;
            }

            public sealed class ProbeService : ICatalogService
            {
                public static string Id => "probe";
                public static string Pattern => "v1";
                public static string Mount => "probe";
                public static IReadOnlyCollection<Enum>? Roles => null;
                public static void RegisterHubs()
                {
                    ProbeHub.Register();
                }
            }

            public sealed class ProbeHub : Hub<ProbeHub>, IHub
            {
                public static string Id => "items";
                public static string Pattern => "items";
                public static IReadOnlyCollection<Enum>? Roles => null;

                public sealed class GetItem : IHubOperation<BadParams, Message, Message>
                {
                    public static string Name => "GetItem";
                    public static string Pattern => "items/{{{paramName}}}";
                    public static OperationShapes Shape => OperationShapes.Unary;
                    public static EndpointMethods Method => EndpointMethods.Get;
                    public static IReadOnlyCollection<string> Transports => ["websocket", "webtransport"];
                    public static IReadOnlyCollection<HttpStatusCode> Problems => [];
                }
            }
            """;

        var (json, diagnostics, _) = CompilationHost.ComposeCatalog(source);

        await Assert.That(json).IsNull();
        await Assert.That(diagnostics.Any(static d => d.Id == "OE0031")).IsTrue();
    }

    [Test]
    [Arguments("{session}", "items", "get", "Session")]
    [Arguments("v1", "items/{session}", "get", "Session")]
    public async Task Reserved_parameter_name_in_service_or_hub_pattern_is_refused_with_OE0031(
        string servicePattern,
        string hubPattern,
        string opPattern,
        string propName
    )
    {
        var source =
            "#nullable enable\n"
            + Snippets.Usings
            + $$"""

            using System.Runtime.Serialization;

            namespace Probe;

            [DataContract]
            public sealed record Message
            {
                [property: DataMember(Order = 0)]
                public required string Text { get; init; }
            }

            public sealed class BadParams
            {
                public string {{propName}} { get; init; } = string.Empty;
            }

            public sealed class ProbeService : ICatalogService
            {
                public static string Id => "probe";
                public static string Pattern => "{{servicePattern}}";
                public static string Mount => "probe";
                public static IReadOnlyCollection<Enum>? Roles => null;
                public static void RegisterHubs()
                {
                    ProbeHub.Register();
                }
            }

            public sealed class ProbeHub : Hub<ProbeHub>, IHub
            {
                public static string Id => "items";
                public static string Pattern => "{{hubPattern}}";
                public static IReadOnlyCollection<Enum>? Roles => null;

                public sealed class GetItem : IHubOperation<BadParams, Message, Message>
                {
                    public static string Name => "GetItem";
                    public static string Pattern => "{{opPattern}}";
                    public static OperationShapes Shape => OperationShapes.Unary;
                    public static EndpointMethods Method => EndpointMethods.Get;
                    public static IReadOnlyCollection<string> Transports => ["websocket", "webtransport"];
                    public static IReadOnlyCollection<HttpStatusCode> Problems => [];
                }
            }
            """;

        var (json, diagnostics, _) = CompilationHost.ComposeCatalog(source);

        await Assert.That(json).IsNull();
        await Assert.That(diagnostics.Any(static d => d.Id == "OE0031")).IsTrue();
    }

    [Test]
    public async Task Duplicate_parameter_name_across_hub_and_operation_patterns_is_refused_with_OE0031()
    {
        var source =
            "#nullable enable\n"
            + Snippets.Usings
            + """

            using System.Runtime.Serialization;

            namespace Probe;

            [DataContract]
            public sealed record Message
            {
                [property: DataMember(Order = 0)]
                public required string Text { get; init; }
            }

            public sealed class DupParams
            {
                public string Id { get; init; } = string.Empty;
            }

            public sealed class ProbeService : ICatalogService
            {
                public static string Id => "probe";
                public static string Pattern => "v1";
                public static string Mount => "probe";
                public static IReadOnlyCollection<Enum>? Roles => null;
                public static void RegisterHubs()
                {
                    ProbeHub.Register();
                }
            }

            public sealed class ProbeHub : Hub<ProbeHub>, IHub
            {
                public static string Id => "items";
                public static string Pattern => "items/{id}";
                public static IReadOnlyCollection<Enum>? Roles => null;

                public sealed class GetItem : IHubOperation<DupParams, Message, Message>
                {
                    public static string Name => "GetItem";
                    public static string Pattern => "detail/{id}";
                    public static OperationShapes Shape => OperationShapes.Unary;
                    public static EndpointMethods Method => EndpointMethods.Get;
                    public static IReadOnlyCollection<string> Transports => ["websocket", "webtransport"];
                    public static IReadOnlyCollection<HttpStatusCode> Problems => [];
                }
            }
            """;

        var (json, diagnostics, _) = CompilationHost.ComposeCatalog(source);

        await Assert.That(json).IsNull();
        await Assert.That(diagnostics.Any(static d => d.Id == "OE0031")).IsTrue();
    }

    [Test]
    public async Task Cross_service_duplicate_hub_root_paths_with_different_parameter_names_are_refused_with_OE0030()
    {
        // Lowercase brace name "noteid" matches CatalogIds.IsPathPattern ([a-z0-9] only).
        var source =
            "#nullable enable\n"
            + Snippets.Usings
            + """

            using System.Runtime.Serialization;

            namespace Probe;

            [DataContract]
            public sealed record Message
            {
                [property: DataMember(Order = 0)]
                public required string Text { get; init; }
            }

            public sealed class FirstParams
            {
                public string Id { get; init; } = string.Empty;
            }

            public sealed class SecondParams
            {
                public string Noteid { get; init; } = string.Empty;
            }

            public sealed class FirstService : ICatalogService
            {
                public static string Id => "first-service";
                public static string Pattern => "v1";
                public static string Mount => "first";
                public static IReadOnlyCollection<Enum>? Roles => null;
                public static void RegisterHubs()
                {
                    FirstHub.Register();
                }
            }

            public sealed class FirstHub : Hub<FirstHub>, IHub
            {
                public static string Id => "first";
                public static string Pattern => "items/{id}";
                public static IReadOnlyCollection<Enum>? Roles => null;

                public sealed class Ping : IHubOperation<FirstParams, Message, Message>
                {
                    public static string Name => "Ping";
                    public static string Pattern => "ping";
                    public static OperationShapes Shape => OperationShapes.Unary;
                    public static EndpointMethods Method => EndpointMethods.Post;
                    public static IReadOnlyCollection<string> Transports => ["websocket", "webtransport"];
                    public static IReadOnlyCollection<HttpStatusCode> Problems => [];
                }
            }

            public sealed class SecondService : ICatalogService
            {
                public static string Id => "second-service";
                public static string Pattern => "v1/items";
                public static string Mount => "second";
                public static IReadOnlyCollection<Enum>? Roles => null;
                public static void RegisterHubs()
                {
                    SecondHub.Register();
                }
            }

            public sealed class SecondHub : Hub<SecondHub>, IHub
            {
                public static string Id => "second";
                public static string Pattern => "{noteid}";
                public static IReadOnlyCollection<Enum>? Roles => null;

                public sealed class Pong : IHubOperation<SecondParams, Message, Message>
                {
                    public static string Name => "Pong";
                    public static string Pattern => "pong";
                    public static OperationShapes Shape => OperationShapes.Unary;
                    public static EndpointMethods Method => EndpointMethods.Post;
                    public static IReadOnlyCollection<string> Transports => ["websocket", "webtransport"];
                    public static IReadOnlyCollection<HttpStatusCode> Problems => [];
                }
            }
            """;

        var (json, diagnostics, _) = CompilationHost.ComposeCatalog(source);

        await Assert.That(json).IsNull();
        await Assert.That(diagnostics.Length).IsEqualTo(1);
        await Assert.That(diagnostics[0].Id).IsEqualTo("OE0030");
        var message = diagnostics[0].GetMessage();
        await Assert.That(message).Contains("Pattern");
        await Assert
            .That(
                message.Contains("FirstHub", StringComparison.Ordinal)
                    || message.Contains("SecondHub", StringComparison.Ordinal)
            )
            .IsTrue();
    }

    [Test]
    public async Task Pattern_at_8192_code_points_is_allowed_and_8193_is_refused()
    {
        var atLimit = new string('a', CatalogIds.MAX_PATTERN_CODE_POINTS);
        var overLimit = new string('a', CatalogIds.MAX_PATTERN_CODE_POINTS + 1);

        var ok = CompilationHost.ComposeCatalog(
            OperationSource(servicePattern: atLimit, hubPattern: atLimit, opPattern: atLimit)
        );
        await Assert.That(ok.Diagnostics.IsDefaultOrEmpty).IsTrue();
        await Assert.That(ok.Json).IsNotNull();

        var serviceOver = CompilationHost.ComposeCatalog(
            OperationSource(servicePattern: overLimit)
        );
        await Assert.That(serviceOver.Json).IsNull();
        await Assert.That(serviceOver.Diagnostics.Any(static d => d.Id == "OE0032")).IsTrue();

        var hubOver = CompilationHost.ComposeCatalog(OperationSource(hubPattern: overLimit));
        await Assert.That(hubOver.Json).IsNull();
        await Assert.That(hubOver.Diagnostics.Any(static d => d.Id == "OE0030")).IsTrue();

        var opOver = CompilationHost.ComposeCatalog(OperationSource(opPattern: overLimit));
        await Assert.That(opOver.Json).IsNull();
        await Assert.That(opOver.Diagnostics.Any(static d => d.Id == "OE0031")).IsTrue();
    }

    [Test]
    public async Task WithinPatternLimit_counts_surrogate_pairs_as_single_code_points()
    {
        var atLimit = string.Concat(
            Enumerable.Repeat("\U0001F600", CatalogIds.MAX_PATTERN_CODE_POINTS)
        );
        var overLimit = atLimit + "\U0001F600";

        await Assert.That(CatalogIds.WithinPatternLimit(atLimit)).IsTrue();
        await Assert.That(CatalogIds.WithinPatternLimit(overLimit)).IsFalse();
    }

    [Test]
    public async Task Duplicate_hub_root_paths_are_refused_with_OE0030()
    {
        var source =
            "#nullable enable\n"
            + Snippets.Usings
            + """

            using System.Runtime.Serialization;

            namespace Probe;

            [DataContract]
            public sealed record Message
            {
                [property: DataMember(Order = 0)]
                public required string Text { get; init; }
            }

            public sealed class ProbeService : ICatalogService
            {
                public static string Id => "probe";
                public static string Pattern => "v1";
                public static string Mount => "probe";
                public static IReadOnlyCollection<Enum>? Roles => null;
                public static void RegisterHubs()
                {
                    FirstHub.Register();
                    SecondHub.Register();
                }
            }

            public sealed class FirstHub : Hub<FirstHub>, IHub
            {
                public static string Id => "first";
                public static string Pattern => "items";
                public static IReadOnlyCollection<Enum>? Roles => null;

                public sealed class Ping : IHubOperation<Message, Message>
                {
                    public static string Name => "Ping";
                    public static string Pattern => "ping";
                    public static OperationShapes Shape => OperationShapes.Unary;
                    public static EndpointMethods Method => EndpointMethods.Post;
                    public static IReadOnlyCollection<string> Transports => ["websocket", "webtransport"];
                    public static IReadOnlyCollection<HttpStatusCode> Problems => [];
                }
            }

            public sealed class SecondHub : Hub<SecondHub>, IHub
            {
                public static string Id => "second";
                public static string Pattern => "ITEMS";
                public static IReadOnlyCollection<Enum>? Roles => null;

                public sealed class Pong : IHubOperation<Message, Message>
                {
                    public static string Name => "Pong";
                    public static string Pattern => "pong";
                    public static OperationShapes Shape => OperationShapes.Unary;
                    public static EndpointMethods Method => EndpointMethods.Post;
                    public static IReadOnlyCollection<string> Transports => ["websocket", "webtransport"];
                    public static IReadOnlyCollection<HttpStatusCode> Problems => [];
                }
            }
            """;

        var (json, diagnostics, _) = CompilationHost.ComposeCatalog(source);

        await Assert.That(json).IsNull();
        await Assert.That(diagnostics.Any(static d => d.Id == "OE0030")).IsTrue();
    }

    private static string OperationSource(
        string name = "Ping",
        string servicePattern = "v1",
        string hubPattern = "items",
        string opPattern = "ping",
        string requestType = "Message",
        string responseType = "Message",
        string shape = "OperationShapes.Unary",
        string method = "EndpointMethods.Post",
        string extraOps = ""
    ) =>
        "#nullable enable\n"
        + Snippets.Usings
        + $$"""

        using System.Runtime.Serialization;

        namespace Probe;

        [DataContract]
        public sealed record Message
        {
            [property: DataMember(Order = 0)]
            public required string Text { get; init; }
        }

        public sealed class ProbeService : ICatalogService
        {
            public static string Id => "probe";
            public static string Pattern => "{{servicePattern}}";
            public static string Mount => "probe";
            public static IReadOnlyCollection<Enum>? Roles => null;
            public static void RegisterHubs()
            {
                ProbeHub.Register();
            }
        }

        public sealed class ProbeHub : Hub<ProbeHub>, IHub
        {
            public static string Id => "items";
            public static string Pattern => "{{hubPattern}}";
            public static IReadOnlyCollection<Enum>? Roles => null;

            public sealed class PingOperation : IHubOperation<{{requestType}}, {{responseType}}>
            {
                public static string Name => "{{name}}";
                public static string Pattern => "{{opPattern}}";
                public static OperationShapes Shape => {{shape}};
                public static EndpointMethods Method => {{method}};
                public static IReadOnlyCollection<string> Transports => ["websocket", "webtransport"];
                public static IReadOnlyCollection<HttpStatusCode> Problems => [];
            }
            {{extraOps}}
        }
        """;
}
