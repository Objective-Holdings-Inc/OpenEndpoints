// Copyright (c) 2026 Objective Holdings Inc.
// SPDX-License-Identifier: LicenseRef-Objective-Holdings-SAL-1.0
// Source-available, not open source. Use is subject to LICENSE.md in the repository root.
using System;
using System.Collections.Generic;
using System.Collections.Immutable;
using Microsoft.CodeAnalysis;

namespace OpenEndpoints.Generator;

internal static class DocumentComposer
{
    internal static (string? Json, ImmutableArray<Diagnostic> Diagnostics) Compose(
        Compilation compilation,
        ImmutableArray<INamedTypeSymbol> endpointSymbols,
        ImmutableArray<INamedTypeSymbol> groupSymbols,
        DocumentOptions options
    )
    {
        if (!options.Enabled)
        {
            return (null, ImmutableArray<Diagnostic>.Empty);
        }

        var graph = Route(compilation, endpointSymbols, groupSymbols);
        if (graph.Diagnostics.Count > 0)
        {
            return (null, graph.Diagnostics.ToImmutableArray());
        }

        return Compose(compilation, graph, options);
    }

    /// <summary>Writes the document of a walked graph that has no diagnostics.</summary>
    internal static (string? Json, ImmutableArray<Diagnostic> Diagnostics) Compose(
        Compilation compilation,
        RouteGraph graph,
        DocumentOptions options
    )
    {
        var diagnostics = new List<Diagnostic>();
        var schemas = new SchemaWalker(diagnostics, options);
        var operations = new List<OperationModel>();
        var checkedEndpoints = new HashSet<INamedTypeSymbol>(SymbolEqualityComparer.Default);
        foreach (var route in graph.Routes)
        {
            var routeDiagnostics =
                !options.RuntimeEnabled && checkedEndpoints.Add(route.Endpoint.Type)
                    ? diagnostics
                    : null;
            operations.Add(
                OperationBuilder.Build(route.Endpoint, route.Pattern, schemas, routeDiagnostics)
            );
        }

        var keys = new HashSet<string>(StringComparer.Ordinal);
        foreach (var operation in operations)
        {
            var key = operation.HttpMethod + " " + operation.Path;
            if (!keys.Add(key))
            {
                diagnostics.Add(
                    OeDiagnostics.Error(
                        OeDiagnostics.TypeNotDescribable,
                        operation.Endpoint.Location,
                        "duplicate path and method '" + key + "'"
                    )
                );
            }
        }

        operations.Sort(
            (a, b) =>
            {
                var byPath = string.CompareOrdinal(a.Path, b.Path);
                return byPath != 0 ? byPath : string.CompareOrdinal(a.HttpMethod, b.HttpMethod);
            }
        );

        IncludeMarkedTypes(compilation.Assembly.GlobalNamespace, schemas);
        foreach (var pair in options.Profile.ExtraSchemas)
        {
            schemas.TryReserveExtra(pair.Key, "profile extraSchemas." + pair.Key, Location.None);
        }

        if (diagnostics.Count > 0)
        {
            return (null, diagnostics.ToImmutableArray());
        }

        var json = OpenApiDocumentBuilder.Build(options, operations, schemas);
        return (json, ImmutableArray<Diagnostic>.Empty);
    }

    /// <summary>
    /// Reads every endpoint and group and walks the registration graph from its roots (the groups
    /// no other group registers), ordered by type name; endpoints no group registers follow in
    /// discovery order. Each route is an endpoint with its composed pattern. The document and the
    /// generated handlers both use this walk, so they see the same routes.
    /// </summary>
    internal static RouteGraph Route(
        Compilation compilation,
        ImmutableArray<INamedTypeSymbol> endpointSymbols,
        ImmutableArray<INamedTypeSymbol> groupSymbols
    )
    {
        var diagnostics = new List<Diagnostic>();
        var endpoints = new Dictionary<INamedTypeSymbol, EndpointModel>(
            SymbolEqualityComparer.Default
        );
        var endpointOrder = new List<INamedTypeSymbol>();
        foreach (var symbol in Distinct(endpointSymbols))
        {
            var model = EndpointReader.Read(symbol, compilation, diagnostics);
            if (model is not null)
            {
                endpoints[symbol] = model;
                endpointOrder.Add(symbol);
            }
        }

        var groups = new Dictionary<INamedTypeSymbol, GroupRegistration>(
            SymbolEqualityComparer.Default
        );
        foreach (var symbol in Distinct(groupSymbols))
        {
            groups[symbol] = GroupGraph.Read(symbol, compilation, diagnostics);
        }

        var registeredAsSub = new HashSet<INamedTypeSymbol>(SymbolEqualityComparer.Default);
        foreach (var group in groups.Values)
        {
            foreach (var sub in group.SubGroups)
            {
                registeredAsSub.Add(sub);
            }
        }

        var roots = new List<GroupRegistration>();
        foreach (var group in groups.Values)
        {
            if (!registeredAsSub.Contains(group.Type))
            {
                roots.Add(group);
            }
        }

        roots.Sort(
            (a, b) => string.CompareOrdinal(a.Type.ToDisplayString(), b.Type.ToDisplayString())
        );
        var routes = new List<RoutedEndpoint>();
        var seen = new HashSet<INamedTypeSymbol>(SymbolEqualityComparer.Default);
        foreach (var root in roots)
        {
            WalkGroup(root, "/", groups, endpoints, routes, seen, diagnostics);
        }

        var ungrouped = new List<EndpointModel>();
        foreach (var symbol in endpointOrder)
        {
            if (!seen.Contains(symbol))
            {
                var endpoint = endpoints[symbol];
                ungrouped.Add(endpoint);
                routes.Add(new RoutedEndpoint(endpoint, endpoint.Pattern));
            }
        }

        var rootTypes = new List<INamedTypeSymbol>();
        foreach (var root in roots)
        {
            rootTypes.Add(root.Type);
        }

        return new RouteGraph(routes, rootTypes, ungrouped, diagnostics);
    }

    private static void WalkGroup(
        GroupRegistration group,
        string prefix,
        Dictionary<INamedTypeSymbol, GroupRegistration> groups,
        Dictionary<INamedTypeSymbol, EndpointModel> endpoints,
        List<RoutedEndpoint> routes,
        HashSet<INamedTypeSymbol> seen,
        List<Diagnostic> diagnostics
    )
    {
        var composed = RoutePatterns.Combine(prefix, group.Pattern);
        foreach (var endpointType in group.Endpoints)
        {
            if (!endpoints.TryGetValue(endpointType, out var endpoint))
            {
                diagnostics.Add(
                    OeDiagnostics.Error(
                        OeDiagnostics.TypeNotDescribable,
                        group.Location,
                        "group '"
                            + group.Type.Name
                            + "' registers '"
                            + endpointType.Name
                            + "' which is not an endpoint with constant metadata"
                    )
                );
                continue;
            }

            seen.Add(endpointType);
            routes.Add(
                new RoutedEndpoint(endpoint, RoutePatterns.Combine(composed, endpoint.Pattern))
            );
        }

        foreach (var subType in group.SubGroups)
        {
            if (!groups.TryGetValue(subType, out var sub))
            {
                diagnostics.Add(
                    OeDiagnostics.Error(
                        OeDiagnostics.RegistrationNotStatic,
                        group.Location,
                        group.Type.Name,
                        "RegisterSubGroups member " + subType.Name
                    )
                );
                continue;
            }

            WalkGroup(sub, composed, groups, endpoints, routes, seen, diagnostics);
        }
    }

    private static void IncludeMarkedTypes(INamespaceSymbol ns, SchemaWalker schemas)
    {
        foreach (var type in ns.GetTypeMembers())
        {
            IncludeMarked(type, schemas);
        }

        foreach (var child in ns.GetNamespaceMembers())
        {
            IncludeMarkedTypes(child, schemas);
        }
    }

    private static void IncludeMarked(INamedTypeSymbol type, SchemaWalker schemas)
    {
        foreach (var attribute in type.GetAttributes())
        {
            var name = attribute.AttributeClass?.ToDisplayString();
            if (
                name
                is "OpenEndpoints.Abstractions.IncludeInOpenApiAttribute"
                    or "OpenEndpoints.IncludeInOpenApiAttribute"
            )
            {
                var location = type.Locations.Length == 0 ? Location.None : type.Locations[0];
                schemas.Include(type, location);
                break;
            }
        }

        foreach (var nested in type.GetTypeMembers())
        {
            IncludeMarked(nested, schemas);
        }
    }

    private static IEnumerable<INamedTypeSymbol> Distinct(ImmutableArray<INamedTypeSymbol> symbols)
    {
        var seen = new HashSet<INamedTypeSymbol>(SymbolEqualityComparer.Default);
        foreach (var symbol in symbols)
        {
            if (symbol is null)
            {
                continue;
            }

            if (seen.Add(symbol))
            {
                yield return symbol;
            }
        }
    }
}

/// <summary>An endpoint at its composed route pattern.</summary>
internal readonly struct RoutedEndpoint
{
    internal RoutedEndpoint(EndpointModel endpoint, string pattern)
    {
        Endpoint = endpoint;
        Pattern = pattern;
    }

    internal EndpointModel Endpoint { get; }

    internal string Pattern { get; }
}

/// <summary>The walked registration graph: routes, root groups, ungrouped endpoints.</summary>
internal sealed class RouteGraph
{
    internal RouteGraph(
        IReadOnlyList<RoutedEndpoint> routes,
        IReadOnlyList<INamedTypeSymbol> roots,
        IReadOnlyList<EndpointModel> ungrouped,
        IReadOnlyList<Diagnostic> diagnostics
    )
    {
        Routes = routes;
        Roots = roots;
        Ungrouped = ungrouped;
        Diagnostics = diagnostics;
    }

    internal IReadOnlyList<RoutedEndpoint> Routes { get; }

    internal IReadOnlyList<INamedTypeSymbol> Roots { get; }

    internal IReadOnlyList<EndpointModel> Ungrouped { get; }

    internal IReadOnlyList<Diagnostic> Diagnostics { get; }
}
