// Copyright (c) 2026 Objective Holdings Inc.
// SPDX-License-Identifier: LicenseRef-Objective-Holdings-SAL-1.0
// Source-available, not open source. Use is subject to LICENSE.md in the repository root.
using System;
using System.Collections.Generic;
using System.Collections.Immutable;
using Microsoft.CodeAnalysis;
using OpenTransport.Serialization.Generator;

namespace OpenEndpoints.Generator;

/// <summary>
/// Builds an OpenTransport catalog 1.0 document: types from
/// <see cref="WireGenerator.Generate"/>, services from hub symbols.
/// </summary>
internal static class CatalogComposer
{
    /// <summary>
    /// Reads every service and its hubs once, so the catalog and the generated runtime share one
    /// reading and one set of diagnostics. Null when any service or hub is refused (the
    /// diagnostics are added); otherwise the services ordered by id.
    /// </summary>
    internal static IReadOnlyList<CatalogServiceModel>? Read(
        Compilation compilation,
        ImmutableArray<INamedTypeSymbol> serviceSymbols,
        IList<Diagnostic> diagnostics
    )
    {
        var services = new List<CatalogServiceModel>();
        var seenHubRoots = new HashSet<string>(StringComparer.Ordinal);
        var failed = false;
        foreach (var symbol in Distinct(serviceSymbols))
        {
            var service = HubGraph.ReadService(symbol, compilation, diagnostics);
            if (service is null)
            {
                failed = true;
                continue;
            }

            var hubs = new List<HubModel>();
            foreach (var hubType in service.Hubs)
            {
                if (!EndpointDiscovery.Implements(hubType, EndpointDiscovery.HubInterface))
                {
                    diagnostics.Add(
                        OeDiagnostics.Error(
                            OeDiagnostics.TypeNotDescribable,
                            service.Location,
                            "service '"
                                + service.Type.Name
                                + "' registers '"
                                + hubType.Name
                                + "' which is not a hub with constant metadata"
                        )
                    );
                    failed = true;
                    continue;
                }

                var hub = HubReader.Read(
                    hubType,
                    service.Pattern,
                    compilation,
                    service.Roles,
                    diagnostics
                );
                if (hub is null)
                {
                    failed = true;
                    continue;
                }

                // OT-CAT-070: no two hubs of a catalog share a composed root path
                // (compared as a route template without regard to case).
                var rootKey = RoutePatterns.CollisionKey(
                    RoutePatterns.Combine(service.Pattern, hub.Pattern)
                );
                if (!seenHubRoots.Add(rootKey))
                {
                    diagnostics.Add(
                        OeDiagnostics.Error(
                            OeDiagnostics.HubMetadataNotConstant,
                            hub.Location,
                            hub.Type.Name,
                            "Pattern"
                        )
                    );
                    failed = true;
                    continue;
                }

                hubs.Add(hub);
            }

            hubs.Sort((a, b) => string.CompareOrdinal(a.Id, b.Id));
            service.ResolvedHubs = hubs;
            services.Add(service);
        }

        if (failed)
        {
            return null;
        }

        services.Sort((a, b) => string.CompareOrdinal(a.Id, b.Id));
        return services;
    }

    internal static (string? Json, ImmutableArray<Diagnostic> Diagnostics) Compose(
        Compilation compilation,
        IReadOnlyList<CatalogServiceModel>? services,
        DocumentOptions options
    )
    {
        var diagnostics = new List<Diagnostic>();
        if (!options.CatalogEnabled || services is null)
        {
            return (null, ImmutableArray<Diagnostic>.Empty);
        }

        var roots = CollectRoots(services);
        var result = WireGenerator.Generate(
            compilation,
            roots,
            new CatalogInfo(options.CatalogTitle, options.CatalogVersion)
        );
        diagnostics.AddRange(result.Diagnostics);
        if (result.Catalog is null)
        {
            return (null, diagnostics.ToImmutableArray());
        }

        if (!JsonValue.TryParse(result.Catalog.Json, out var catalog, out var error))
        {
            diagnostics.Add(
                OeDiagnostics.Error(
                    OeDiagnostics.TypeNotDescribable,
                    Location.None,
                    "catalog-json: " + error
                )
            );
            return (null, diagnostics.ToImmutableArray());
        }

        var json = new JsonText();
        json.BeginObject();
        WriteField(json, catalog, "format");
        WriteField(json, catalog, "info");
        WriteField(json, catalog, "types");
        json.Name("services");
        CatalogServicesWriter.Write(json, services);
        if (catalog.TryGet("closedUses", out var closedUses) && closedUses.Kind == JsonKind.Array)
        {
            json.Name("closedUses");
            closedUses.WriteTo(json);
        }

        json.EndObject();
        return (json.ToString(), diagnostics.ToImmutableArray());
    }

    private static void WriteField(JsonText json, JsonValue catalog, string name)
    {
        if (!catalog.TryGet(name, out var value))
        {
            return;
        }

        json.Name(name);
        value.WriteTo(json);
    }

    private static List<ITypeSymbol> CollectRoots(IReadOnlyList<CatalogServiceModel> services)
    {
        var roots = new List<ITypeSymbol>();
        var seen = new HashSet<ITypeSymbol>(SymbolEqualityComparer.IncludeNullability);
        foreach (var service in services)
        {
            foreach (var hub in service.ResolvedHubs)
            {
                AddRoot(roots, seen, hub.RecordType);
                AddRoot(roots, seen, hub.PatchType);
                foreach (var operation in hub.Operations)
                {
                    if (operation.RequestExpression is not null)
                    {
                        AddRoot(roots, seen, operation.Request);
                    }

                    AddRoot(roots, seen, operation.Response);
                    foreach (var parameter in operation.PathParameters)
                    {
                        AddRoot(roots, seen, parameter.Symbol);
                    }
                }
            }
        }

        return roots;
    }

    private static void AddRoot(
        List<ITypeSymbol> roots,
        HashSet<ITypeSymbol> seen,
        ITypeSymbol? type
    )
    {
        if (type is null)
        {
            return;
        }

        var expression = TypeExpressions.From(type);
        if (expression is KindExpr or InvalidExpr)
        {
            return;
        }

        if (seen.Add(type))
        {
            roots.Add(type);
        }
    }

    private static IEnumerable<INamedTypeSymbol> Distinct(ImmutableArray<INamedTypeSymbol> symbols)
    {
        var seen = new HashSet<INamedTypeSymbol>(SymbolEqualityComparer.Default);
        foreach (var symbol in symbols)
        {
            if (symbol is not null && seen.Add(symbol))
            {
                yield return symbol;
            }
        }
    }
}
