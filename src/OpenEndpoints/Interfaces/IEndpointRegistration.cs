// Copyright (c) 2026 Objective Holdings Inc.
// SPDX-License-Identifier: LicenseRef-Objective-Holdings-SAL-1.0
// Source-available, not open source. Use is subject to LICENSE.md in the repository root.
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Routing;

namespace OpenEndpoints.Interfaces;

public interface IEndpointRegistration
{
    /// <summary>
    /// Maps the endpoint onto <paramref name="builder"/>: its generated handler, or the dynamic
    /// path while <see cref="Runtime.DynamicRegistration.IsSupported"/>.
    /// </summary>
    public static abstract RouteHandlerBuilder Register(IEndpointRouteBuilder builder);
}
