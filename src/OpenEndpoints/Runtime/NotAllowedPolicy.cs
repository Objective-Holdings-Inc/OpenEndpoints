// Copyright (c) 2026 Objective Holdings Inc.
// SPDX-License-Identifier: LicenseRef-Objective-Holdings-SAL-1.0
// Source-available, not open source. Use is subject to LICENSE.md in the repository root.

using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Http.Metadata;
using Microsoft.AspNetCore.Routing;
using Microsoft.AspNetCore.Routing.Matching;

namespace OpenEndpoints.Runtime;

/// <summary>
/// Marks an any-method route that answers 405. With methods it stands for the endpoints of a path
/// (<see cref="GeneratedHandlers.Map{TEndpoint}"/>) and gives way to a real endpoint; with none it is a
/// reserved route (<see cref="GeneratedHandlers.MapNotAllowed"/>), which gives way to nothing below it.
/// </summary>
internal sealed class NotAllowedRouteMetadata(IReadOnlyList<string> methods, bool isStandIn = false)
{
    internal IReadOnlyList<string> Methods { get; } = methods;

    /// <summary>Whether <see cref="NotAllowedPolicy"/> added the route for an endpoint of the host.</summary>
    internal bool IsStandIn { get; } = isStandIn;
}

/// <summary>The value of <c>Allow</c> for the 405 of this request, set by <see cref="NotAllowedPolicy"/>.</summary>
internal sealed record AllowedMethods(string Value);

/// <summary>
/// Decides between a real endpoint and the 405 routes of its path (OT-SES-800), after
/// <see cref="OpenEndpointsRawPathPolicy"/> and before the framework splits a node by method. A
/// real endpoint that is still valid always wins.
/// </summary>
internal sealed class NotAllowedPolicy : MatcherPolicy, INodeBuilderPolicy, IEndpointSelectorPolicy
{
    private const string ANY_METHOD = "*";

    // Takes the place of a dropped 405 route, always as an invalid candidate. In a node with a dynamic
    // endpoint the framework's method and content type policies run after this one and read invalid
    // candidates too: one that lists no method, or no content type, turns off their 405 or 415.
    private static readonly Endpoint Dropped = new(
        requestDelegate: null,
        new EndpointMetadataCollection(
            new HttpMethodMetadata([ANY_METHOD]),
            new AcceptsMetadata(["application/json"])
        ),
        "Dropped 405 route"
    );

    public override int Order => -1001;

    bool INodeBuilderPolicy.AppliesToEndpoints(IReadOnlyList<Endpoint> endpoints) =>
        !ContainsDynamicEndpoints(endpoints) && endpoints.Any(IsPathRoute);

    bool IEndpointSelectorPolicy.AppliesToEndpoints(IReadOnlyList<Endpoint> endpoints) =>
        endpoints.Any(IsPathRoute);

    /// <summary>
    /// An any-method route in a node turns off two answers of the framework for the host's own
    /// endpoints there: the 405 that lists their methods, so each gets a stand-in, and the 415 of an
    /// endpoint that lists content types, so the method of such an endpoint gets an edge without
    /// the 405 routes.
    /// </summary>
    public IReadOnlyList<PolicyNodeEdge> GetEdges(IReadOnlyList<Endpoint> endpoints)
    {
        var all = new List<Endpoint>(endpoints);
        var real = new List<Endpoint>();
        var typedMethods = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var endpoint in endpoints)
        {
            if (IsPathRoute(endpoint))
            {
                continue;
            }

            real.Add(endpoint);
            var methods = endpoint.Metadata.GetMetadata<IHttpMethodMetadata>()?.HttpMethods ?? [];
            if (endpoint.Metadata.GetMetadata<IAcceptsMetadata>()?.ContentTypes.Count > 0)
            {
                if (methods.Count == 0)
                {
                    typedMethods.Add(ANY_METHOD);
                }

                typedMethods.UnionWith(methods);
            }

            if (
                methods.Count > 0
                && endpoint is RouteEndpoint route
                && !HasPathRoute(endpoints, route, methods)
            )
            {
                all.Add(StandIn(route, methods));
            }
        }

        var edges = new List<PolicyNodeEdge>
        {
            new(ANY_METHOD, typedMethods.Remove(ANY_METHOD) ? real : all),
        };
        foreach (var method in typedMethods)
        {
            edges.Add(new PolicyNodeEdge(method, real));
        }

        return edges;
    }

    public PolicyJumpTable BuildJumpTable(
        int exitDestination,
        IReadOnlyList<PolicyJumpTableEdge> edges
    )
    {
        var destinations = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
        foreach (var edge in edges)
        {
            destinations.Add((string)edge.State, edge.Destination);
        }

        destinations.Remove(ANY_METHOD, out var anyMethod);
        return new MethodJumpTable(destinations, anyMethod);
    }

    /// <summary>
    /// Reads the valid candidates in routing's order. A real one first: the path routes go. A
    /// reserved one first: it answers, and nothing ranked below it counts. Otherwise the path is
    /// known with other methods, unless a route lists the request's own method: then another rule
    /// (a host filter) refused that endpoint, and the framework's 404 stands.
    /// </summary>
    public Task ApplyAsync(HttpContext httpContext, CandidateSet candidates)
    {
        ArgumentNullException.ThrowIfNull(httpContext);
        ArgumentNullException.ThrowIfNull(candidates);

        var winner = -1;
        var winnerIsStandIn = false;
        var isRefusedElsewhere = false;
        var methods = (SortedSet<string>?)null;
        for (var i = 0; i < candidates.Count; i++)
        {
            if (!candidates.IsValidCandidate(i))
            {
                continue;
            }

            var route = candidates[i].Endpoint.Metadata.GetMetadata<NotAllowedRouteMetadata>();
            if (route is null)
            {
                DropPathRoutes(candidates);
                return Task.CompletedTask;
            }

            if (route.Methods.Count == 0)
            {
                if (winner < 0 || winnerIsStandIn || isRefusedElsewhere)
                {
                    winner = i;
                }

                if (isRefusedElsewhere)
                {
                    methods = null;
                    isRefusedElsewhere = false;
                }

                break;
            }

            if (winner < 0 || (winnerIsStandIn && !route.IsStandIn))
            {
                winner = i;
                winnerIsStandIn = route.IsStandIn;
            }

            methods ??= new SortedSet<string>(StringComparer.OrdinalIgnoreCase);
            methods.UnionWith(route.Methods);
            isRefusedElsewhere |= methods.Contains(httpContext.Request.Method);
        }

        if (isRefusedElsewhere)
        {
            DropPathRoutes(candidates);
            return Task.CompletedTask;
        }

        for (var i = 0; i < candidates.Count; i++)
        {
            if (i != winner)
            {
                candidates.SetValidity(i, false);
            }
        }

        httpContext.Features.Set(
            methods is null ? null : new AllowedMethods(string.Join(", ", methods))
        );
        return Task.CompletedTask;
    }

    // An invalid candidate has no endpoint when a dynamic route resolved to nothing.
    private static bool IsPathRoute(Endpoint? endpoint) =>
        endpoint?.Metadata.GetMetadata<NotAllowedRouteMetadata>() is { Methods.Count: > 0 };

    private static bool HasPathRoute(
        IReadOnlyList<Endpoint> endpoints,
        RouteEndpoint route,
        IReadOnlyList<string> methods
    ) =>
        endpoints.Any(e =>
            e is RouteEndpoint other
            && e.Metadata.GetMetadata<NotAllowedRouteMetadata>() is { } notAllowed
            && string.Equals(
                other.RoutePattern.RawText,
                route.RoutePattern.RawText,
                StringComparison.Ordinal
            )
            && methods.All(m => notAllowed.Methods.Contains(m, StringComparer.OrdinalIgnoreCase))
        );

    private static void DropPathRoutes(CandidateSet candidates)
    {
        for (var i = 0; i < candidates.Count; i++)
        {
            if (IsPathRoute(candidates[i].Endpoint))
            {
                candidates.ReplaceEndpoint(i, Dropped, null);
                candidates.SetValidity(i, false);
            }
        }
    }

    private static RouteEndpoint StandIn(RouteEndpoint route, IReadOnlyList<string> methods)
    {
        var metadata = new List<object> { new NotAllowedRouteMetadata(methods, isStandIn: true) };
        if (route.Metadata.GetMetadata<OpenEndpointsRouteMetadata>() is { } managed)
        {
            // An endpoint of the dynamic path: the raw-path rule holds for its stand-in too.
            metadata.Add(managed);
        }

        return new RouteEndpoint(
            WriteFrameworkNotAllowed,
            route.RoutePattern,
            route.Order,
            new EndpointMetadataCollection(metadata),
            "405 HTTP Method Not Supported"
        );
    }

    // The answer of HttpMethodMatcherPolicy's own rejection endpoint: status and Allow, no body.
    private static Task WriteFrameworkNotAllowed(HttpContext context)
    {
        context.Response.StatusCode = StatusCodes.Status405MethodNotAllowed;
        context.Response.Headers.Allow = context.Features.Get<AllowedMethods>()?.Value;
        return Task.CompletedTask;
    }

    private sealed class MethodJumpTable(Dictionary<string, int> destinations, int anyMethod)
        : PolicyJumpTable
    {
        public override int GetDestination(HttpContext httpContext) =>
            destinations.TryGetValue(httpContext.Request.Method, out var destination)
                ? destination
                : anyMethod;
    }
}
