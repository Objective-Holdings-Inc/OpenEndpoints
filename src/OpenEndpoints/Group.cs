// Copyright (c) 2026 Objective Holdings Inc.
// SPDX-License-Identifier: LicenseRef-Objective-Holdings-SAL-1.0
// Source-available, not open source. Use is subject to LICENSE.md in the repository root.
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Routing;
using OpenEndpoints.Interfaces;

namespace OpenEndpoints;

public abstract class Group<TSelf>
    where TSelf : Group<TSelf>, IGroup<TSelf>
{
    public static void Register(IEndpointRouteBuilder builder)
    {
        var group = builder.MapGroup(TSelf.Pattern);
        TSelf.RegisterEndpoints(group);
        TSelf.RegisterSubGroups(group);
    }
}
