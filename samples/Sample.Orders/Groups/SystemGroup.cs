// Copyright (c) 2026 Objective Holdings Inc.
// SPDX-License-Identifier: LicenseRef-Objective-Holdings-SAL-1.0
// Source-available, not open source. Use is subject to LICENSE.md in the repository root.
using Microsoft.AspNetCore.Routing;
using OpenEndpoints;
using OpenEndpoints.Interfaces;
using Sample.Orders.Endpoints;

namespace Sample.Orders.Groups;

public sealed class SystemGroup : Group<SystemGroup>, IGroup<SystemGroup>
{
    public static string Pattern => "";

    public static void RegisterEndpoints(IEndpointRouteBuilder builder)
    {
        HealthEndpoint.Register(builder);
    }

    public static void RegisterSubGroups(IEndpointRouteBuilder builder) { }
}
