// Copyright (c) 2026 Objective Holdings Inc.
// SPDX-License-Identifier: LicenseRef-Objective-Holdings-SAL-1.0
// Source-available, not open source. Use is subject to LICENSE.md in the repository root.
using System.Net;
using OpenEndpoints.Enums;

namespace OpenEndpoints.Interfaces;

/// <summary>
/// A hub operation. Static members must be constant expressions; otherwise the generator reports
/// a diagnostic and writes no <c>services</c>.
/// </summary>
public interface IHubOperation
{
    /// <summary>The operation name; generated clients use it as the method name.</summary>
    public static abstract string Name { get; }

    /// <summary>The path segment of the operation: literals and {name} parameters joined by /.</summary>
    public static abstract string Pattern { get; }

    /// <summary>The call shape.</summary>
    public static abstract OperationShapes Shape { get; }

    /// <summary>The HTTP method of the REST projection; the channel opener of a stream.</summary>
    public static abstract EndpointMethods Method { get; }

    /// <summary>Where the operation is served, in catalog order.</summary>
    public static abstract IReadOnlyCollection<string> Transports { get; }

    /// <summary>The HTTP problem statuses the operation declares; 405 and 500 are implied.</summary>
    public static abstract IReadOnlyCollection<HttpStatusCode> Problems { get; }

    /// <summary>
    /// True when the operation can be called without a principal: the catalog carries
    /// <c>security: { "roles": null }</c> on it (OT-CAT-120, C32). Never inferred; the default is
    /// false. Not allowed on a <see cref="OperationShapes.Push"/> operation or on an operation of
    /// an <see cref="IRecordHub{TRecord, TPatch}"/> (OT-CAT-120); OpenEndpoints also refuses
    /// <c>IsAnonymous => true</c> where the effective <c>Roles</c> of the hub (else of the
    /// service) are non-empty (<c>OE0037</c>).
    /// </summary>
    public static virtual bool IsAnonymous => false;
}

/// <summary>A hub operation with a request frame and a response frame, and no path parameters.</summary>
public interface IHubOperation<TRequest, TResponse> : IHubOperation
    where TRequest : class
    where TResponse : class;

/// <summary>A hub operation with path parameters, a request frame and a response frame.</summary>
public interface IHubOperation<TParams, TRequest, TResponse> : IHubOperation
    where TParams : class
    where TRequest : class
    where TResponse : class;
