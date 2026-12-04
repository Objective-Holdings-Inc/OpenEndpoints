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
        var diagnostics = new List<Diagnostic>();
        if (!options.Enabled)
        {
            return (null, ImmutableArray<Diagnostic>.Empty);
        }

        var endpoints = new Dictionary<INamedTypeSymbol, EndpointModel>(
            SymbolEqualityComparer.Default
        );
        foreach (var symbol in Distinct(endpointSymbols))
        {
            var model = EndpointReader.Read(symbol, compilation, diagnostics);
            if (model is not null)
            {
                endpoints[symbol] = model;
            }
        }

        var groups = new Dictionary<INamedTypeSymbol, GroupRegistration>(
            SymbolEqualityComparer.Default
        );
        foreach (var symbol in Distinct(groupSymbols))
        {
            groups[symbol] = GroupGraph.Read(symbol, compilation, diagnostics);
        }

        var schemas = new SchemaWalker(diagnostics, options);
        var operations = new List<OperationModel>();
        var seen = new HashSet<INamedTypeSymbol>(SymbolEqualityComparer.Default);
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
        foreach (var root in roots)
        {
            WalkGroup(root, "/", groups, endpoints, schemas, operations, seen, diagnostics);
        }

        foreach (var pair in endpoints)
        {
            if (seen.Contains(pair.Key))
            {
                continue;
            }

            operations.Add(OperationBuilder.Build(pair.Value, pair.Value.Pattern, schemas));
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

    private static void WalkGroup(
        GroupRegistration group,
        string prefix,
        Dictionary<INamedTypeSymbol, GroupRegistration> groups,
        Dictionary<INamedTypeSymbol, EndpointModel> endpoints,
        SchemaWalker schemas,
        List<OperationModel> operations,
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
            operations.Add(
                OperationBuilder.Build(
                    endpoint,
                    RoutePatterns.Combine(composed, endpoint.Pattern),
                    schemas
                )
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

            WalkGroup(sub, composed, groups, endpoints, schemas, operations, seen, diagnostics);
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
