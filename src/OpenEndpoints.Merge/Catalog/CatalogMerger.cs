// Copyright (c) 2026 Objective Holdings Inc.
// SPDX-License-Identifier: LicenseRef-Objective-Holdings-SAL-1.0
// Source-available, not open source. Use is subject to LICENSE.md in the repository root.
using System.Globalization;
using System.Text.Json.Nodes;
using OpenEndpoints.Merge.Diagnostics;
using OpenEndpoints.Merge.Documents;
using OpenEndpoints.Merge.Json;

namespace OpenEndpoints.Merge.Catalog;

internal static class CatalogMerger
{
    public static JsonObject? Merge(
        IReadOnlyList<NormalizedDocument> documents,
        MergeOptions options,
        List<MergeDiagnostic> diagnostics
    )
    {
        var catalogs = documents.Where(static d => d.Catalog is not null).ToArray();
        if (catalogs.Length == 0)
        {
            return null;
        }

        var types = new Dictionary<string, (JsonObject Type, string Service)>(
            StringComparer.Ordinal
        );
        var services = new Dictionary<string, (JsonObject Service, string Source)>(
            StringComparer.Ordinal
        );
        var mountRoutes = new Dictionary<string, (string Service, string Source, int Index)>(
            StringComparer.Ordinal
        );
        var restPaths = new Dictionary<string, (string Operation, string Source)>(
            StringComparer.Ordinal
        );
        var closedUses = new SortedSet<string>(StringComparer.Ordinal);

        foreach (var document in catalogs)
        {
            var catalog = document.Catalog!;
            MergeTypes(catalog, document.ServiceId, types, diagnostics);
            MergeServices(
                catalog,
                document.ServiceId,
                services,
                mountRoutes,
                restPaths,
                diagnostics
            );
            if (JsonTree.GetArray(catalog, "closedUses") is { } uses)
            {
                foreach (var use in uses)
                {
                    closedUses.Add(use!.GetValue<string>());
                }
            }
        }

        CheckMountsAgainstRestPaths(mountRoutes, restPaths, diagnostics);

        var typesArray = new JsonArray();
        foreach (var name in types.Keys.OrderBy(static n => n, StringComparer.Ordinal))
        {
            JsonTree.Add(typesArray, types[name].Type.DeepClone());
        }

        var servicesArray = new JsonArray();
        foreach (var id in services.Keys.OrderBy(static n => n, StringComparer.Ordinal))
        {
            JsonTree.Add(servicesArray, services[id].Service.DeepClone());
        }

        var merged = new JsonObject
        {
            ["format"] = OpenTransportDocumentKind.FormatMajorMinor,
            ["info"] = new JsonObject
            {
                ["title"] = options.Title,
                ["version"] = ToCatalogVersion(options.Version),
            },
            ["types"] = typesArray,
            ["services"] = servicesArray,
        };
        if (closedUses.Count > 0)
        {
            var array = new JsonArray();
            foreach (var use in closedUses)
            {
                JsonTree.Add(array, use);
            }

            merged["closedUses"] = array;
        }

        return merged;
    }

    private static void MergeTypes(
        JsonObject catalog,
        string serviceId,
        Dictionary<string, (JsonObject Type, string Service)> types,
        List<MergeDiagnostic> diagnostics
    )
    {
        // `CatalogSchema` has refused any other shape: the merge never gets here with one.
        var array = catalog["types"]!.AsArray();
        for (var i = 0; i < array.Count; i++)
        {
            var type = array[i]!.AsObject();
            var name = type["name"]!.GetValue<string>();

            foreach (var existingName in types.Keys)
            {
                if (
                    !string.Equals(existingName, name, StringComparison.Ordinal)
                    && string.Equals(existingName, name, StringComparison.OrdinalIgnoreCase)
                )
                {
                    diagnostics.Add(
                        new MergeDiagnostic(
                            OemCodes.IdGrammar,
                            MergeSeverity.Error,
                            "/types/" + i.ToString(CultureInfo.InvariantCulture) + "/name",
                            $"Type name '{name}' collides in ASCII case with '{existingName}'.",
                            types[existingName].Service,
                            serviceId
                        )
                    );
                }
            }

            if (!types.TryGetValue(name, out var existing))
            {
                types[name] = ((JsonObject)type.DeepClone(), serviceId);
                continue;
            }

            if (!DeterministicJson.StructurallyEqual(existing.Type, type))
            {
                diagnostics.Add(
                    new MergeDiagnostic(
                        OemCodes.CatalogTypeConflict,
                        MergeSeverity.Error,
                        "/types/" + i.ToString(CultureInfo.InvariantCulture),
                        $"Catalog type '{name}' differs between sources.",
                        existing.Service,
                        serviceId,
                        DeterministicJson.Diff(existing.Type, type)
                    )
                );
            }
        }
    }

    private static void MergeServices(
        JsonObject catalog,
        string serviceId,
        Dictionary<string, (JsonObject Service, string Source)> services,
        Dictionary<string, (string Service, string Source, int Index)> mountRoutes,
        Dictionary<string, (string Operation, string Source)> restPaths,
        List<MergeDiagnostic> diagnostics
    )
    {
        // `CatalogSchema` and the kind's id grammar have refused any other shape.
        var array = catalog["services"]!.AsArray();
        for (var i = 0; i < array.Count; i++)
        {
            var service = array[i]!.AsObject();
            var id = service["id"]!.GetValue<string>();

            CheckMount(service, id, serviceId, i, mountRoutes, diagnostics);
            CollectRestPaths(service, id, serviceId, restPaths);
            if (!services.TryGetValue(id, out var existing))
            {
                services[id] = ((JsonObject)service.DeepClone(), serviceId);
                continue;
            }

            if (!DeterministicJson.StructurallyEqual(existing.Service, service))
            {
                diagnostics.Add(
                    new MergeDiagnostic(
                        OemCodes.CatalogServiceConflict,
                        MergeSeverity.Error,
                        "/services/" + i.ToString(CultureInfo.InvariantCulture),
                        $"Catalog service '{id}' differs between sources.",
                        existing.Source,
                        serviceId,
                        DeterministicJson.Diff(existing.Service, service)
                    )
                );
            }
        }
    }

    /// <summary>
    /// OT-CAT-070: two sessions on one endpoint cannot be routed, so no mount may equal another
    /// mount or another mount plus <c>-ws</c>, compared without regard to ASCII case (the mount
    /// grammar admits no other letters). A route is never claimed twice, not even by a repeat of
    /// the same service: each document contributes its own route to its own destination, so a
    /// second document that copies a service and its mount would put a second route on the
    /// endpoint (a repeated service id in one document is a specification error as well).
    /// </summary>
    private static void CheckMount(
        JsonObject service,
        string id,
        string source,
        int index,
        Dictionary<string, (string Service, string Source, int Index)> routes,
        List<MergeDiagnostic> diagnostics
    )
    {
        if (JsonTree.GetString(service, "mount") is not { } mount)
        {
            return;
        }

        foreach (var route in new[] { mount, mount + "-ws" })
        {
            var key = AsciiUpper(route);
            if (routes.TryAdd(key, (id, source, index)))
            {
                continue;
            }

            var other = routes[key];
            diagnostics.Add(
                new MergeDiagnostic(
                    OemCodes.DuplicateMount,
                    MergeSeverity.Error,
                    "/services/" + index.ToString(CultureInfo.InvariantCulture) + "/mount",
                    $"The mount '{mount}' of service '{id}' collides with the mount of service '{other.Service}' on the route '{route}', compared without regard to case: the server cannot route two services to one endpoint (OT-CAT-070).",
                    other.Source,
                    source
                )
            );
            return;
        }
    }

    /// <summary>
    /// Records the composed path of every operation of the service, folded to ASCII upper case:
    /// the mount grammar has no brace, so a path with a parameter never equals a mount and needs
    /// no template normalization.
    /// </summary>
    private static void CollectRestPaths(
        JsonObject service,
        string id,
        string source,
        Dictionary<string, (string Operation, string Source)> restPaths
    )
    {
        var servicePattern = JsonTree.GetString(service, "pattern");
        Collect(service, servicePattern, null);
        foreach (var hub in service["hubs"]!.AsArray())
        {
            Collect(hub!.AsObject(), servicePattern, hub["pattern"]!.GetValue<string>());
        }

        void Collect(JsonObject owner, string? servicePart, string? hubPart)
        {
            foreach (var operation in owner["operations"]!.AsArray())
            {
                var path = string.Join(
                    '/',
                    new[] { servicePart, hubPart, operation!["pattern"]!.GetValue<string>() }.Where(
                        static p => !string.IsNullOrEmpty(p)
                    )
                );
                var name = CatalogSchema.Shown(operation["name"]);
                restPaths.TryAdd(AsciiUpper(path), ($"{id}/{name}", source));
            }
        }
    }

    /// <summary>
    /// OT-CAT-070, third clause: neither a mount nor its <c>-ws</c> route may be the composed path
    /// of an operation, compared without regard to ASCII case, whichever source holds it. The
    /// routes are visited in ordinal order, so the report does not depend on the dictionary.
    /// </summary>
    private static void CheckMountsAgainstRestPaths(
        Dictionary<string, (string Service, string Source, int Index)> mountRoutes,
        Dictionary<string, (string Operation, string Source)> restPaths,
        List<MergeDiagnostic> diagnostics
    )
    {
        foreach (var key in mountRoutes.Keys.Order(StringComparer.Ordinal))
        {
            if (!restPaths.TryGetValue(key, out var operation))
            {
                continue;
            }

            var mount = mountRoutes[key];
            diagnostics.Add(
                new MergeDiagnostic(
                    OemCodes.DuplicateMount,
                    MergeSeverity.Error,
                    "/services/" + mount.Index.ToString(CultureInfo.InvariantCulture) + "/mount",
                    $"A session route of service '{mount.Service}' (its mount or the mount plus -ws) is also the REST path of the operation {operation.Operation}, compared without regard to case: the server cannot route a session and a request to one endpoint (OT-CAT-070).",
                    operation.Source,
                    mount.Source
                )
            );
        }
    }

    /// <summary>
    /// The text with the ASCII letters upper-cased and every other character as it is: the
    /// specification compares routes without regard to ASCII case only (a culture rule would join
    /// <c>ı</c> to <c>I</c>).
    /// </summary>
    private static string AsciiUpper(string text) =>
        string.Create(text.Length, text, static (span, source) =>
        {
            for (var i = 0; i < source.Length; i++)
            {
                span[i] = char.IsAsciiLetterLower(source[i])
                    ? (char)(source[i] - ('a' - 'A'))
                    : source[i];
            }
        });

    private static string ToCatalogVersion(string version)
    {
        var parts = version.Split('.', 3);
        if (
            parts.Length >= 2
            && int.TryParse(parts[0], NumberStyles.None, CultureInfo.InvariantCulture, out _)
            && int.TryParse(parts[1], NumberStyles.None, CultureInfo.InvariantCulture, out _)
        )
        {
            return parts[0] + "." + parts[1];
        }

        return "1.0";
    }
}
