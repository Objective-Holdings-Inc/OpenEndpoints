// Copyright (c) 2026 Objective Holdings Inc.
// SPDX-License-Identifier: LicenseRef-Objective-Holdings-SAL-1.0
// Source-available, not open source. Use is subject to LICENSE.md in the repository root.
namespace OpenEndpoints.Generator.Tests;

internal static class Snippets
{
    internal const string Usings = """
        using System;
        using System.Collections.Generic;
        using System.IO;
        using System.Net;
        using System.Text.Json.Serialization;
        using System.Threading;
        using System.Threading.Tasks;
        using Microsoft.AspNetCore.Routing;
        using OpenEndpoints;
        using OpenEndpoints.Abstractions;
        using OpenEndpoints.Endpoints;
        using OpenEndpoints.Enums;
        using OpenEndpoints.Interfaces;
        """;

    internal static string GetEndpoint(
        string typeName = "ProbeEndpoint",
        string pattern = "\"/probe\"",
        string method = "EndpointMethods.Get",
        string name = "\"Probe\"",
        string display = "\"Probe\"",
        string description = "\"A probe.\"",
        string problems = "[]",
        string roles = "null",
        string extraMembers = "",
        string responseType = "ProbeDto",
        string extraTypes = """
            public sealed record ProbeDto
            {
                public required string Name { get; init; }
            }
            """
    ) =>
        Usings
        + $$"""


            namespace Probe;

            public sealed class {{typeName}} : ResponseEndpoint<{{typeName}}, {{responseType}}>, IEndpoint
            {
                public static string Pattern => {{pattern}};
                public static EndpointMethods Method => {{method}};
                public static string Name => {{name}};
                public static string DisplayName => {{display}};
                public static string Description => {{description}};
                public static IReadOnlyCollection<HttpStatusCode> Problems => {{problems}};
                public static IReadOnlyCollection<Enum>? Roles => {{roles}};
                {{extraMembers}}
                public override ValueTask<EndpointResult<{{responseType}}>> HandleAsync(CancellationToken cancellationToken)
                {
                    throw new NotImplementedException();
                }
            }

            {{extraTypes}}
            """;

    internal static string RequestEndpoint(
        string typeName,
        string requestType,
        string responseType,
        string pattern,
        string method,
        string extraTypes
    ) =>
        Usings
        + $$"""


            namespace Probe;

            public sealed class {{typeName}}
                : RequestResponseEndpoint<{{typeName}}, {{requestType}}, {{responseType}}>, IEndpoint
            {
                public static string Pattern => {{pattern}};
                public static EndpointMethods Method => {{method}};
                public static string Name => "{{typeName}}";
                public static string DisplayName => "{{typeName}}";
                public static string Description => "{{typeName}}";
                public static IReadOnlyCollection<HttpStatusCode> Problems => [];
                public static IReadOnlyCollection<Enum>? Roles => null;
                public override ValueTask<EndpointResult<{{responseType}}>> HandleAsync(
                    {{requestType}} request,
                    CancellationToken cancellationToken
                )
                {
                    throw new NotImplementedException();
                }
            }

            {{extraTypes}}
            """;

    internal static string Group(
        string endpointSource,
        string registerBody,
        string extraGroups = ""
    ) =>
        endpointSource
        + $$"""

            public sealed class ProbeGroup : Group<ProbeGroup>, IGroup<ProbeGroup>
            {
                public static string Pattern => "/g";
                public static void RegisterEndpoints(IEndpointRouteBuilder builder)
                {
                    {{registerBody}}
                }
                public static void RegisterSubGroups(IEndpointRouteBuilder builder) { }
            }
            {{extraGroups}}
            """;

    /// <summary>
    /// Operations to put beside the <c>Chat</c> operation of <see cref="ChatHub"/>: a server stream and a
    /// client stream on the session pair only, a unary that also lists <c>rest</c>, and a duplex.
    /// </summary>
    internal const string SessionOnlyAndRestOperations = """
        public sealed class FollowOperation : IHubOperation<Message, Message>
        {
            public static string Name => "Follow";
            public static string Pattern => "follow";
            public static OperationShapes Shape => OperationShapes.ServerStream;
            public static EndpointMethods Method => EndpointMethods.Post;
            public static IReadOnlyCollection<string> Transports => ["websocket", "webtransport"];
            public static IReadOnlyCollection<HttpStatusCode> Problems => [];
        }

        public sealed class CollectOperation : IHubOperation<Message, Message>
        {
            public static string Name => "Collect";
            public static string Pattern => "collect";
            public static OperationShapes Shape => OperationShapes.ClientStream;
            public static EndpointMethods Method => EndpointMethods.Post;
            public static IReadOnlyCollection<string> Transports => ["websocket", "webtransport"];
            public static IReadOnlyCollection<HttpStatusCode> Problems => [];
        }

        public sealed class TotalOperation : IHubOperation<Message, Message>
        {
            public static string Name => "Total";
            public static string Pattern => "total";
            public static OperationShapes Shape => OperationShapes.Unary;
            public static EndpointMethods Method => EndpointMethods.Get;
            public static IReadOnlyCollection<string> Transports => ["rest", "websocket", "webtransport"];
            public static IReadOnlyCollection<HttpStatusCode> Problems => [];
        }

        public sealed class WatchOperation : IHubOperation<Message, Message>
        {
            public static string Name => "Watch";
            public static string Pattern => "watch";
            public static OperationShapes Shape => OperationShapes.Duplex;
            public static EndpointMethods Method => EndpointMethods.Get;
            public static IReadOnlyCollection<string> Transports => ["websocket", "webtransport"];
            public static IReadOnlyCollection<HttpStatusCode> Problems => [];
        }
        """;

    internal static string ChatHub(
        string hubId = "\"messages\"",
        string transports = """["websocket", "webtransport"]""",
        string method = "EndpointMethods.Get",
        string problems = "[HttpStatusCode.Unauthorized, HttpStatusCode.NotFound]",
        string shape = "OperationShapes.Duplex",
        string hubIfaces = "IHub",
        string extraTypes = "",
        string extraOps = "",
        string serviceRoles = "null",
        string hubRoles = "null",
        string chatMembers = "",
        string serviceMount = "\"chat\""
    ) =>
        Usings
        + ChatHubSnippet
            .Body.Replace("HUB_ID", hubId, StringComparison.Ordinal)
            .Replace("TRANSPORTS", transports, StringComparison.Ordinal)
            .Replace("METHOD", method, StringComparison.Ordinal)
            .Replace("PROBLEMS", problems, StringComparison.Ordinal)
            .Replace("SHAPE", shape, StringComparison.Ordinal)
            .Replace("HUB_IFACES", hubIfaces, StringComparison.Ordinal)
            .Replace("EXTRA_TYPES", extraTypes, StringComparison.Ordinal)
            .Replace("EXTRA_OPS", extraOps, StringComparison.Ordinal)
            .Replace("SERVICE_ROLES", serviceRoles, StringComparison.Ordinal)
            .Replace("HUB_ROLES", hubRoles, StringComparison.Ordinal)
            .Replace("CHAT_MEMBERS", chatMembers, StringComparison.Ordinal)
            .Replace("SERVICE_MOUNT", serviceMount, StringComparison.Ordinal);

    internal static string RecordHub(string openMembers = "", string extraOps = "") =>
        Usings
        + RecordHubSnippet
            .Body.Replace("OPEN_MEMBERS", openMembers, StringComparison.Ordinal)
            .Replace("EXTRA_OPS", extraOps, StringComparison.Ordinal);
}
