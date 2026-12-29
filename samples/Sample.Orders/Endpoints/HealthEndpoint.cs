// Copyright (c) 2026 Objective Holdings Inc.
// SPDX-License-Identifier: LicenseRef-Objective-Holdings-SAL-1.0
// Source-available, not open source. Use is subject to LICENSE.md in the repository root.
using System.Net;
using OpenEndpoints;
using OpenEndpoints.Endpoints;
using OpenEndpoints.Enums;
using OpenEndpoints.Interfaces;

namespace Sample.Orders.Endpoints;

public sealed class HealthEndpoint : ResponseEndpoint<HealthEndpoint, HealthStatus>, IEndpoint
{
    public static string Pattern => "/health";

    public static EndpointMethods Method => EndpointMethods.Get;

    public static string Name => "GetHealth";

    public static string DisplayName => "Health";

    public static string Description => "Anonymous health check.";

    public static IReadOnlyCollection<string> Tags => ["system"];

    public static IReadOnlyCollection<HttpStatusCode> Problems => [];

    public static IReadOnlyCollection<Enum>? Roles => null;

    public override ValueTask<EndpointResult<HealthStatus>> HandleAsync(
        CancellationToken cancellationToken
    )
    {
        EndpointResult<HealthStatus> result = new HealthStatus { Ok = true };
        return ValueTask.FromResult(result);
    }
}

public sealed record HealthStatus
{
    public required bool Ok { get; init; }
}
