// Copyright (c) 2026 Objective Holdings Inc.
// SPDX-License-Identifier: LicenseRef-Objective-Holdings-SAL-1.0
// Source-available, not open source. Use is subject to LICENSE.md in the repository root.
using System.ComponentModel;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Routing;
using OpenEndpoints.Interfaces;

namespace OpenEndpoints.Runtime;

/// <summary>
/// The generated handler of one endpoint type. The generated <c>MapOpenEndpoints()</c> sets
/// <see cref="Map"/> before it registers the groups, and the endpoint's <c>Register</c> then maps
/// the generated handler instead of the dynamic path. For generated code only.
/// </summary>
/// <typeparam name="TEndpoint">The endpoint type.</typeparam>
[EditorBrowsable(EditorBrowsableState.Never)]
public static class GeneratedEndpoint<TEndpoint>
    where TEndpoint : IEndpoint
{
    /// <summary>Maps the endpoint's generated handler onto a route builder.</summary>
    public static Func<IEndpointRouteBuilder, RouteHandlerBuilder>? Map { get; set; }
}
