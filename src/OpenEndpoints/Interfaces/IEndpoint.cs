// Copyright (c) 2026 Objective Holdings Inc.
// SPDX-License-Identifier: LicenseRef-Objective-Holdings-SAL-1.0
// Source-available, not open source. Use is subject to LICENSE.md in the repository root.
using System.Net;
using Microsoft.AspNetCore.Builder;
using OpenEndpoints.Enums;

namespace OpenEndpoints.Interfaces;

public interface IEndpoint
{
    public static abstract string Pattern { get; }

    public static abstract EndpointMethods Method { get; }

    public static abstract string Name { get; }
    public static abstract string DisplayName { get; }
    public static abstract string Description { get; }

    public static virtual IReadOnlyCollection<string> Tags { get; } = [];

    public static abstract IReadOnlyCollection<HttpStatusCode> Problems { get; }

    public static abstract IReadOnlyCollection<Enum>? Roles { get; }

    public static virtual void Configure(RouteHandlerBuilder builder) { }

    public static virtual bool IsObsolete => false;

    /// <summary>
    /// Media type advertised and used as the fallback response <c>Content-Type</c> for
    /// file-download endpoints (<c>FileResponseEndpoint</c> and
    /// <c>RequestFileResponseEndpoint</c>). Defaults to <c>application/octet-stream</c>.
    /// </summary>
    public static virtual string ContentType => "application/octet-stream";
}
