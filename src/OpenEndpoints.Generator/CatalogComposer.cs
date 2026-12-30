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
/// Builds the non-service OpenTransport catalog 1.0 document skeleton (<c>format</c>, <c>info</c>,
/// <c>types</c>, and optional <c>closedUses</c>) from <see cref="WireGenerator.Generate"/>.
/// Does not emit catalog <c>services</c>.
/// </summary>
internal static class CatalogComposer
{
    internal static (string? Json, ImmutableArray<Diagnostic> Diagnostics) Compose(
        Compilation compilation,
        DocumentOptions options
    )
    {
        var diagnostics = new List<Diagnostic>();
        if (!options.CatalogEnabled)
        {
            return (null, ImmutableArray<Diagnostic>.Empty);
        }

        var result = WireGenerator.Generate(
            compilation,
            Array.Empty<ITypeSymbol>(),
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
}
