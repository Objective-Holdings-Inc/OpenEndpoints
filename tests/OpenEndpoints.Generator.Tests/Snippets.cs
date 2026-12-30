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
}
