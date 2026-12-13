// Copyright (c) 2026 Objective Holdings Inc.
// SPDX-License-Identifier: LicenseRef-Objective-Holdings-SAL-1.0
// Source-available, not open source. Use is subject to LICENSE.md in the repository root.
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Routing;

namespace OpenEndpoints.Interfaces;

public interface IGroup<TSelf>
    where TSelf : IGroup<TSelf>
{
    public static abstract string Pattern { get; }

    public static void Register(IEndpointRouteBuilder builder)
    {
        var group = builder.MapGroup(TSelf.Pattern);
        TSelf.RegisterEndpoints(group);
        TSelf.RegisterSubGroups(group);
    }

    public static abstract void RegisterEndpoints(IEndpointRouteBuilder builder);
    public static abstract void RegisterSubGroups(IEndpointRouteBuilder builder);
}
