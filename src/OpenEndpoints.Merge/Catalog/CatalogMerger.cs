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
        var mountRoutes = new Dictionary<string, (string Service, string Source)>(
            StringComparer.Ordinal
        );
        var closedUses = new SortedSet<string>(StringComparer.Ordinal);

        foreach (var document in catalogs)
        {
            var catalog = document.Catalog!;
            MergeTypes(catalog, document.ServiceId, types, diagnostics);
            MergeServices(catalog, document.ServiceId, services, mountRoutes, diagnostics);
            if (JsonTree.GetArray(catalog, "closedUses") is { } uses)
            {
                foreach (var use in uses)
                {
                    if (use is JsonValue value && value.TryGetValue<string>(out var text))
                    {
                        closedUses.Add(text);
                    }
                }
            }
        }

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
        if (JsonTree.GetArray(catalog, "types") is not { } array)
        {
            return;
        }

        for (var i = 0; i < array.Count; i++)
        {
            if (array[i] is not JsonObject type)
            {
                continue;
            }

            var name = JsonTree.GetString(type, "name");
            if (name is null)
            {
                continue;
            }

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
        Dictionary<string, (string Service, string Source)> mountRoutes,
        List<MergeDiagnostic> diagnostics
    )
    {
        if (JsonTree.GetArray(catalog, "services") is not { } array)
        {
            return;
        }

        for (var i = 0; i < array.Count; i++)
        {
            if (array[i] is not JsonObject service)
            {
                continue;
            }

            var id = JsonTree.GetString(service, "id");
            if (id is null)
            {
                continue;
            }

            CheckMount(service, id, serviceId, i, mountRoutes, diagnostics);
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
        Dictionary<string, (string Service, string Source)> routes,
        List<MergeDiagnostic> diagnostics
    )
    {
        if (JsonTree.GetString(service, "mount") is not { } mount)
        {
            return;
        }

        foreach (var route in new[] { mount, mount + "-ws" })
        {
            var key = route.ToUpperInvariant();
            if (routes.TryAdd(key, (id, source)))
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
