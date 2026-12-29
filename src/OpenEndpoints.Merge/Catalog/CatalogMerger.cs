// Copyright (c) 2026 Objective Holdings Inc.
// SPDX-License-Identifier: LicenseRef-Objective-Holdings-SAL-1.0
// Source-available, not open source. Use is subject to LICENSE.md in the repository root.
using System.Globalization;
using System.Text;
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

        var mergedFormat = JsonTree.GetString(catalogs[0].Catalog!, "format")
            ?? OpenTransportDocumentKind.FormatMajorMinor;
        var isFormat11 = string.Equals(
            mergedFormat,
            OpenTransportDocumentKind.FORMAT_11,
            StringComparison.Ordinal
        );
        var types = new Dictionary<(string Namespace, string Name), MergedEntry>(
            TypeKeyComparer.Instance
        );
        var typesByUpper = new Dictionary<
            (string Namespace, string Name),
            (string Name, string Service)
        >(TypeKeyComparer.Instance);
        var namespacesByUpper = new Dictionary<
            string,
            (string Spelling, string Service, int Fragment)
        >(StringComparer.Ordinal);
        var reportedNamespaceSpellings = new HashSet<string>(StringComparer.Ordinal);
        var typeQualifiedUpper = new Dictionary<
            string,
            (string Qualified, string Service, int Fragment, int Index)
        >(StringComparer.Ordinal);
        var simpleNamesByFragment = new Dictionary<string, (int Fragment, string Service)>(
            StringComparer.Ordinal
        );
        var typeParametersByType =
            new List<(int Fragment, int Index, string Service, IReadOnlyList<string> Parameters)>();
        var services = new Dictionary<string, MergedEntry>(StringComparer.Ordinal);
        var mountRoutes = new Dictionary<string, (string Service, string Source, int Index)>(
            StringComparer.Ordinal
        );
        var restPaths = new RestPathTrieNode();
        var closedUses = new SortedSet<string>(StringComparer.Ordinal);
        var formatConflicts = new DiagnosticCap(
            diagnostics,
            OemCodes.CatalogFormat,
            "catalog format mismatch"
        );
        var typeConflicts = new DiagnosticCap(
            diagnostics,
            OemCodes.CatalogTypeConflict,
            "catalog type conflict"
        );
        var serviceConflicts = new DiagnosticCap(
            diagnostics,
            OemCodes.CatalogServiceConflict,
            "catalog service conflict"
        );
        var caseConflicts = new DiagnosticCap(
            diagnostics,
            OemCodes.IdGrammar,
            "type name case collision"
        );
        var pathConflicts = new DiagnosticCap(
            diagnostics,
            OemCodes.CatalogPathConflict,
            "catalog path conflict"
        );
        var mountConflicts = new DiagnosticCap(
            diagnostics,
            OemCodes.DuplicateMount,
            "duplicate mount conflict"
        );

        for (var fragment = 0; fragment < catalogs.Length; fragment++)
        {
            var document = catalogs[fragment];
            var catalog = document.Catalog!;
            var format = JsonTree.GetString(catalog, "format")
                ?? OpenTransportDocumentKind.FormatMajorMinor;
            if (!string.Equals(format, mergedFormat, StringComparison.Ordinal))
            {
                if (formatConflicts.IsFull)
                {
                    formatConflicts.CountOnly();
                }
                else
                {
                    formatConflicts.Record(
                        new MergeDiagnostic(
                            OemCodes.CatalogFormat,
                            MergeSeverity.Error,
                            Fragment(fragment) + "/format",
                            $"Catalog format {CatalogSchema.Shown(format)} differs from fragment 0 format {CatalogSchema.Shown(mergedFormat)} (OT-CAT-090).",
                            catalogs[0].ServiceId,
                            document.ServiceId
                        )
                    );
                }

                continue;
            }

            MergeTypes(
                catalog,
                document.ServiceId,
                fragment,
                isFormat11,
                types,
                typesByUpper,
                namespacesByUpper,
                reportedNamespaceSpellings,
                typeQualifiedUpper,
                simpleNamesByFragment,
                typeParametersByType,
                typeConflicts,
                caseConflicts
            );
            MergeServices(
                catalog,
                document.ServiceId,
                fragment,
                services,
                mountRoutes,
                restPaths,
                serviceConflicts,
                pathConflicts,
                mountConflicts
            );
            if (JsonTree.GetArray(catalog, "closedUses") is { } uses)
            {
                foreach (var use in uses)
                {
                    closedUses.Add(use!.GetValue<string>());
                }
            }
        }

        if (isFormat11)
        {
            CheckTypeNameVsNamespaceCollisions(
                typeQualifiedUpper,
                namespacesByUpper,
                caseConflicts
            );
        }

        CheckParameterShadowsType(simpleNamesByFragment, typeParametersByType, caseConflicts);

        CheckMountsAgainstRestPaths(mountRoutes, restPaths, mountConflicts);

        formatConflicts.Close();
        typeConflicts.Close();
        serviceConflicts.Close();
        caseConflicts.Close();
        pathConflicts.Close();
        mountConflicts.Close();

        var typesArray = new JsonArray();
        foreach (
            var key in types
                .Keys.OrderBy(static k => k.Namespace, StringComparer.Ordinal)
                .ThenBy(static k => k.Name, StringComparer.Ordinal)
        )
        {
            JsonTree.Add(typesArray, types[key].Node);
        }

        var servicesArray = new JsonArray();
        foreach (var id in services.Keys.OrderBy(static n => n, StringComparer.Ordinal))
        {
            JsonTree.Add(servicesArray, services[id].Node);
        }

        var merged = new JsonObject
        {
            ["format"] = mergedFormat,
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

    private sealed class MergedEntry(JsonObject node, string source, long length, string sha256)
    {
        public JsonObject Node { get; } = node;

        public string Source { get; } = source;

        public long Length { get; } = length;

        public string Sha256 { get; } = sha256;

        public string? DiffPrefix { get; set; }
    }

    private sealed class TypeKeyComparer : IEqualityComparer<(string Namespace, string Name)>
    {
        public static readonly TypeKeyComparer Instance = new();

        public bool Equals((string Namespace, string Name) x, (string Namespace, string Name) y) =>
            string.Equals(x.Namespace, y.Namespace, StringComparison.Ordinal)
            && string.Equals(x.Name, y.Name, StringComparison.Ordinal);

        public int GetHashCode((string Namespace, string Name) obj) =>
            HashCode.Combine(
                StringComparer.Ordinal.GetHashCode(obj.Namespace),
                StringComparer.Ordinal.GetHashCode(obj.Name)
            );
    }

    private static void MergeTypes(
        JsonObject catalog,
        string serviceId,
        int fragment,
        bool isFormat11,
        Dictionary<(string Namespace, string Name), MergedEntry> types,
        Dictionary<(string Namespace, string Name), (string Name, string Service)> typesByUpper,
        Dictionary<string, (string Spelling, string Service, int Fragment)> namespacesByUpper,
        HashSet<string> reportedNamespaceSpellings,
        Dictionary<
            string,
            (string Qualified, string Service, int Fragment, int Index)
        > typeQualifiedUpper,
        Dictionary<string, (int Fragment, string Service)> simpleNamesByFragment,
        List<(
            int Fragment,
            int Index,
            string Service,
            IReadOnlyList<string> Parameters
        )> typeParametersByType,
        DiagnosticCap typeConflicts,
        DiagnosticCap caseConflicts
    )
    {
        // `CatalogSchema` has refused any other shape: the merge never gets here with one.
        var array = catalog["types"]!.AsArray();
        for (var i = 0; i < array.Count; i++)
        {
            var type = array[i]!.AsObject();
            var ns = isFormat11 ? type["namespace"]!.GetValue<string>() : string.Empty;
            var name = type["name"]!.GetValue<string>();
            var displayName = isFormat11 ? ns + "." + name : name;

            simpleNamesByFragment.TryAdd(name, (fragment, serviceId));
            var key = (ns, name);
            var isFirstDeclaration = !types.ContainsKey(key);
            if (isFirstDeclaration)
            {
                if (JsonTree.GetArray(type, "parameters") is { Count: > 0 } parametersArray)
                {
                    var parameters = new List<string>(parametersArray.Count);
                    foreach (var param in parametersArray)
                    {
                        if (param is JsonValue pv && pv.TryGetValue<string>(out var paramName))
                        {
                            parameters.Add(paramName);
                        }
                    }

                    if (parameters.Count > 0)
                    {
                        typeParametersByType.Add((fragment, i, serviceId, parameters));
                    }
                }
            }

            if (isFormat11)
            {
                CheckNamespacePrefixes(
                    ns,
                    serviceId,
                    fragment,
                    i,
                    namespacesByUpper,
                    reportedNamespaceSpellings,
                    caseConflicts
                );
                var qualifiedUpper = AsciiUpper(displayName);
                typeQualifiedUpper.TryAdd(qualifiedUpper, (displayName, serviceId, fragment, i));
            }

            // OT-CAT-090: compare simple names within the same exact namespace so a namespace
            // case collision is reported once at /namespace and not duplicated at /name.
            if (isFirstDeclaration)
            {
                var folded = (ns, AsciiUpper(name));
                if (typesByUpper.TryGetValue(folded, out var first))
                {
                    if (!string.Equals(first.Name, displayName, StringComparison.Ordinal))
                    {
                        if (caseConflicts.IsFull)
                        {
                            caseConflicts.CountOnly();
                        }
                        else
                        {
                            caseConflicts.Record(
                                new MergeDiagnostic(
                                    OemCodes.IdGrammar,
                                    MergeSeverity.Error,
                                    Fragment(fragment)
                                        + "/types/"
                                        + i.ToString(CultureInfo.InvariantCulture)
                                        + "/name",
                                    $"Type name '{DiagnosticText.Bounded(displayName)}' collides in ASCII case with '{DiagnosticText.Bounded(first.Name)}'.",
                                    first.Service,
                                    serviceId
                                )
                            );
                        }
                    }
                }
                else
                {
                    typesByUpper[folded] = (displayName, serviceId);
                }
            }

            var (length, sha256) = DeterministicJson.Signature(type);
            if (!types.TryGetValue(key, out var existing))
            {
                types[key] = new MergedEntry(
                    (JsonObject)JsonTree.Clone(type)!,
                    serviceId,
                    length,
                    sha256
                );
                continue;
            }

            if (
                existing.Length == length
                && string.Equals(existing.Sha256, sha256, StringComparison.Ordinal)
                && DeterministicJson.StructurallyEqual(existing.Node, type)
            )
            {
                continue;
            }

            if (typeConflicts.IsFull)
            {
                typeConflicts.CountOnly();
            }
            else
            {
                existing.DiffPrefix ??= DeterministicJson.CanonicalPrefix(existing.Node);
                typeConflicts.Record(
                    new MergeDiagnostic(
                        OemCodes.CatalogTypeConflict,
                        MergeSeverity.Error,
                        Fragment(fragment) + "/types/" + i.ToString(CultureInfo.InvariantCulture),
                        $"Catalog type '{DiagnosticText.Bounded(displayName)}' differs between sources.",
                        existing.Source,
                        serviceId,
                        DeterministicJson.Diff(existing.DiffPrefix, type)
                    )
                );
            }
        }
    }

    private static void CheckNamespacePrefixes(
        string ns,
        string serviceId,
        int fragment,
        int index,
        Dictionary<string, (string Spelling, string Service, int Fragment)> namespacesByUpper,
        HashSet<string> reportedNamespaceSpellings,
        DiagnosticCap caseConflicts
    )
    {
        var reported = false;
        for (var pos = 0; pos <= ns.Length; pos++)
        {
            if (pos != ns.Length && ns[pos] != '.')
            {
                continue;
            }

            var prefix = ns[..pos];
            var folded = AsciiUpper(prefix);
            if (namespacesByUpper.TryGetValue(folded, out var first))
            {
                if (!string.Equals(first.Spelling, prefix, StringComparison.Ordinal))
                {
                    var isNewSpelling = reportedNamespaceSpellings.Add(prefix);
                    if (!reported && isNewSpelling)
                    {
                        reported = true;
                        if (caseConflicts.IsFull)
                        {
                            caseConflicts.CountOnly();
                        }
                        else
                        {
                            caseConflicts.Record(
                                new MergeDiagnostic(
                                    OemCodes.IdGrammar,
                                    MergeSeverity.Error,
                                    Fragment(fragment)
                                        + "/types/"
                                        + index.ToString(CultureInfo.InvariantCulture)
                                        + "/namespace",
                                    $"Namespace '{DiagnosticText.Bounded(prefix)}' collides in ASCII case with '{DiagnosticText.Bounded(first.Spelling)}' (OT-CAT-097).",
                                    first.Service,
                                    serviceId
                                )
                            );
                        }
                    }
                }
            }
            else
            {
                namespacesByUpper[folded] = (prefix, serviceId, fragment);
            }
        }
    }

    private static void CheckParameterShadowsType(
        Dictionary<string, (int Fragment, string Service)> simpleNamesByFragment,
        List<(
            int Fragment,
            int Index,
            string Service,
            IReadOnlyList<string> Parameters
        )> typeParametersByType,
        DiagnosticCap caseConflicts
    )
    {
        foreach (var entry in typeParametersByType)
        {
            foreach (var parameter in entry.Parameters)
            {
                if (
                    !simpleNamesByFragment.TryGetValue(parameter, out var declared)
                    || declared.Fragment == entry.Fragment
                )
                {
                    continue;
                }

                if (caseConflicts.IsFull)
                {
                    caseConflicts.CountOnly();
                }
                else
                {
                    caseConflicts.Record(
                        new MergeDiagnostic(
                            OemCodes.IdGrammar,
                            MergeSeverity.Error,
                            Fragment(entry.Fragment)
                                + "/types/"
                                + entry.Index.ToString(CultureInfo.InvariantCulture)
                                + "/parameters",
                            $"Type parameter '{DiagnosticText.Bounded(parameter)}' shadows a type declared in another fragment (OT-CAT-090).",
                            declared.Service,
                            entry.Service
                        )
                    );
                }

                break;
            }
        }
    }

    private static void CheckTypeNameVsNamespaceCollisions(
        Dictionary<
            string,
            (string Qualified, string Service, int Fragment, int Index)
        > typeQualifiedUpper,
        Dictionary<string, (string Spelling, string Service, int Fragment)> namespacesByUpper,
        DiagnosticCap caseConflicts
    )
    {
        foreach (
            var (folded, entry) in typeQualifiedUpper
                .OrderBy(static kv => kv.Value.Fragment)
                .ThenBy(static kv => kv.Value.Index)
        )
        {
            if (!namespacesByUpper.TryGetValue(folded, out var nsEntry))
            {
                continue;
            }

            if (caseConflicts.IsFull)
            {
                caseConflicts.CountOnly();
            }
            else
            {
                caseConflicts.Record(
                    new MergeDiagnostic(
                        OemCodes.IdGrammar,
                        MergeSeverity.Error,
                        Fragment(entry.Fragment)
                            + "/types/"
                            + entry.Index.ToString(CultureInfo.InvariantCulture)
                            + "/name",
                        $"Type '{DiagnosticText.Bounded(entry.Qualified)}' collides with namespace '{DiagnosticText.Bounded(nsEntry.Spelling)}' (OT-CAT-097).",
                        nsEntry.Service,
                        entry.Service
                    )
                );
            }
        }
    }

    private static void MergeServices(
        JsonObject catalog,
        string serviceId,
        int fragment,
        Dictionary<string, MergedEntry> services,
        Dictionary<string, (string Service, string Source, int Index)> mountRoutes,
        RestPathTrieNode restPaths,
        DiagnosticCap serviceConflicts,
        DiagnosticCap pathConflicts,
        DiagnosticCap mountConflicts
    )
    {
        // `CatalogSchema` and the kind's id grammar have refused any other shape.
        var array = catalog["services"]!.AsArray();
        for (var i = 0; i < array.Count; i++)
        {
            var service = array[i]!.AsObject();
            var id = service["id"]!.GetValue<string>();

            CheckMount(service, id, serviceId, i, mountRoutes, mountConflicts);
            if (CollectRestPaths(service, id, serviceId, restPaths) is { } held)
            {
                if (pathConflicts.IsFull)
                {
                    pathConflicts.CountOnly();
                }
                else
                {
                    var heldOp =
                        $"{CatalogSchema.Shown(held.Service)}/{CatalogSchema.Shown(held.Operation)}";
                    pathConflicts.Record(
                        new MergeDiagnostic(
                            OemCodes.CatalogPathConflict,
                            MergeSeverity.Error,
                            Fragment(fragment)
                                + "/services/"
                                + i.ToString(CultureInfo.InvariantCulture),
                            $"Service {CatalogSchema.Shown(id)} takes a composed path that service {CatalogSchema.Shown(held.Service)} has (the operation {heldOp}), compared as route templates and without regard to case, and the two services are not identical (OT-CAT-090).",
                            held.Source,
                            serviceId
                        )
                    );
                }
            }

            var (length, sha256) = DeterministicJson.Signature(service);
            if (!services.TryGetValue(id, out var existing))
            {
                services[id] = new MergedEntry(
                    (JsonObject)JsonTree.Clone(service)!,
                    serviceId,
                    length,
                    sha256
                );
                continue;
            }

            if (
                existing.Length == length
                && string.Equals(existing.Sha256, sha256, StringComparison.Ordinal)
                && DeterministicJson.StructurallyEqual(existing.Node, service)
            )
            {
                continue;
            }

            if (serviceConflicts.IsFull)
            {
                serviceConflicts.CountOnly();
            }
            else
            {
                existing.DiffPrefix ??= DeterministicJson.CanonicalPrefix(existing.Node);
                serviceConflicts.Record(
                    new MergeDiagnostic(
                        OemCodes.CatalogServiceConflict,
                        MergeSeverity.Error,
                        Fragment(fragment)
                            + "/services/"
                            + i.ToString(CultureInfo.InvariantCulture),
                        $"Catalog service '{DiagnosticText.Bounded(id)}' differs between sources.",
                        existing.Source,
                        serviceId,
                        DeterministicJson.Diff(existing.DiffPrefix, service)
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
        DiagnosticCap mountConflicts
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

            if (mountConflicts.IsFull)
            {
                mountConflicts.CountOnly();
            }
            else
            {
                var other = routes[key];
                mountConflicts.Record(
                    new MergeDiagnostic(
                        OemCodes.DuplicateMount,
                        MergeSeverity.Error,
                        "/services/" + index.ToString(CultureInfo.InvariantCulture) + "/mount",
                        $"The mount {CatalogSchema.Shown(mount)} of service {CatalogSchema.Shown(id)} collides with the mount of service {CatalogSchema.Shown(other.Service)} on the route {CatalogSchema.Shown(route)}, compared without regard to case: the server cannot route two services to one endpoint (OT-CAT-070).",
                        other.Source,
                        source
                    )
                );
            }

            return;
        }
    }

    /// <summary>
    /// Records the composed path of every operation of the service in a path-compressed
    /// <c>'/'</c>-segment radix trie without regard to ASCII case (<see cref="NormalizePart"/>),
    /// walking each service and hub pattern once instead of joining per operation, and returns the
    /// first path that another service already holds (OT-CAT-090).
    /// </summary>
    private static (string Service, string Operation, string Source)? CollectRestPaths(
        JsonObject service,
        string id,
        string source,
        RestPathTrieNode restPaths
    )
    {
        var conflict = ((string Service, string Operation, string Source)?)null;
        var serviceNode = AdvancePart(restPaths, JsonTree.GetString(service, "pattern"));
        Collect(service, serviceNode);
        foreach (var hub in service["hubs"]!.AsArray())
        {
            var hubObj = hub!.AsObject();
            var hubNode = AdvancePart(serviceNode, hubObj["pattern"]!.GetValue<string>());
            Collect(hubObj, hubNode);
        }

        return conflict;

        void Collect(JsonObject owner, RestPathTrieNode ownerNode)
        {
            foreach (var operation in owner["operations"]!.AsArray())
            {
                var leaf = AdvancePart(ownerNode, operation!["pattern"]!.GetValue<string>());
                if (leaf.Owner is not { } held)
                {
                    leaf.Owner = (id, operation["name"]!.GetValue<string>(), source);
                }
                else if (!string.Equals(held.Service, id, StringComparison.Ordinal))
                {
                    conflict ??= held;
                }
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
        RestPathTrieNode restPaths,
        DiagnosticCap mountConflicts
    )
    {
        foreach (var key in mountRoutes.Keys.Order(StringComparer.Ordinal))
        {
            if (!TryLookupRestPath(restPaths, key, out var operation))
            {
                continue;
            }

            if (mountConflicts.IsFull)
            {
                mountConflicts.CountOnly();
                continue;
            }

            var mount = mountRoutes[key];
            var operationLabel =
                $"{CatalogSchema.Shown(operation.Service)}/{CatalogSchema.Shown(operation.Operation)}";
            mountConflicts.Record(
                new MergeDiagnostic(
                    OemCodes.DuplicateMount,
                    MergeSeverity.Error,
                    "/services/" + mount.Index.ToString(CultureInfo.InvariantCulture) + "/mount",
                    $"A session route of service {CatalogSchema.Shown(mount.Service)} (its mount or the mount plus -ws) is also the REST path of the operation {operationLabel}, compared without regard to case: the server cannot route a session and a request to one endpoint (OT-CAT-070).",
                    operation.Source,
                    mount.Source
                )
            );
        }
    }

    private sealed class RestPathTrieNode
    {
        public string EdgeText { get; set; } = string.Empty;

        public int EdgeStart { get; set; }

        public int EdgeLength { get; set; }

        public RestPathTrieNode? SingleChild { get; set; }

        public Dictionary<string, RestPathTrieNode>? Children { get; set; }

        public (string Service, string Operation, string Source)? Owner { get; set; }
    }

    private static ReadOnlySpan<char> FirstSegment(ReadOnlySpan<char> span)
    {
        var slash = span.IndexOf('/');
        return slash < 0 ? span : span[..slash];
    }

    private static RestPathTrieNode? FindChild(
        RestPathTrieNode node,
        ReadOnlySpan<char> firstSegment
    )
    {
        if (node.Children is not null)
        {
            var lookup = node.Children.GetAlternateLookup<ReadOnlySpan<char>>();
            return lookup.TryGetValue(firstSegment, out var found) ? found : null;
        }

        if (node.SingleChild is { } single)
        {
            var singleFirst = FirstSegment(
                single.EdgeText.AsSpan(single.EdgeStart, single.EdgeLength)
            );
            return singleFirst.SequenceEqual(firstSegment) ? single : null;
        }

        return null;
    }

    private static void AddChild(
        RestPathTrieNode parent,
        ReadOnlySpan<char> firstSegment,
        RestPathTrieNode child
    )
    {
        if (parent.Children is not null)
        {
            parent.Children[firstSegment.ToString()] = child;
            return;
        }

        if (parent.SingleChild is null)
        {
            parent.SingleChild = child;
            return;
        }

        var existing = parent.SingleChild;
        parent.SingleChild = null;
        var existingFirst = FirstSegment(
            existing.EdgeText.AsSpan(existing.EdgeStart, existing.EdgeLength)
        );
        parent.Children = new Dictionary<string, RestPathTrieNode>(StringComparer.Ordinal)
        {
            [existingFirst.ToString()] = existing,
            [firstSegment.ToString()] = child,
        };
    }

    private static void ReplaceChild(
        RestPathTrieNode parent,
        ReadOnlySpan<char> firstSegment,
        RestPathTrieNode replacement
    )
    {
        if (parent.Children is not null)
        {
            var lookup = parent.Children.GetAlternateLookup<ReadOnlySpan<char>>();
            lookup[firstSegment] = replacement;
        }
        else
        {
            parent.SingleChild = replacement;
        }
    }

    private static RestPathTrieNode AdvancePart(RestPathTrieNode node, string? part)
    {
        if (string.IsNullOrEmpty(part))
        {
            return node;
        }

        var text = NormalizePart(part);
        var start = 0;
        var length = text.Length;
        while (true)
        {
            var rem = text.AsSpan(start, length);
            var firstSeg = FirstSegment(rem);
            var child = FindChild(node, firstSeg);
            if (child is null)
            {
                var leaf = new RestPathTrieNode
                {
                    EdgeText = text,
                    EdgeStart = start,
                    EdgeLength = length,
                };
                AddChild(node, firstSeg, leaf);
                return leaf;
            }

            var edge = child.EdgeText.AsSpan(child.EdgeStart, child.EdgeLength);
            var pos = firstSeg.Length;
            while (true)
            {
                var remEnd = pos == rem.Length;
                var edgeEnd = pos == edge.Length;
                if (remEnd && edgeEnd)
                {
                    return child;
                }

                if (edgeEnd)
                {
                    start += pos + 1;
                    length -= pos + 1;
                    node = child;
                    break;
                }

                if (remEnd)
                {
                    var split = new RestPathTrieNode
                    {
                        EdgeText = child.EdgeText,
                        EdgeStart = child.EdgeStart,
                        EdgeLength = pos,
                        SingleChild = child,
                    };
                    child.EdgeStart += pos + 1;
                    child.EdgeLength -= pos + 1;
                    ReplaceChild(node, firstSeg, split);
                    return split;
                }

                var next = pos + 1;
                var remSlash = rem[next..].IndexOf('/');
                var remSegLen = remSlash < 0 ? rem.Length - next : remSlash;
                var edgeSlash = edge[next..].IndexOf('/');
                var edgeSegLen = edgeSlash < 0 ? edge.Length - next : edgeSlash;
                if (
                    remSegLen == edgeSegLen
                    && rem.Slice(next, remSegLen).SequenceEqual(edge.Slice(next, edgeSegLen))
                )
                {
                    pos = next + remSegLen;
                    continue;
                }

                var splitNode = new RestPathTrieNode
                {
                    EdgeText = child.EdgeText,
                    EdgeStart = child.EdgeStart,
                    EdgeLength = pos,
                };
                child.EdgeStart += pos + 1;
                child.EdgeLength -= pos + 1;
                var newBranch = new RestPathTrieNode
                {
                    EdgeText = text,
                    EdgeStart = start + pos + 1,
                    EdgeLength = length - pos - 1,
                };
                var childNextFirst = FirstSegment(
                    child.EdgeText.AsSpan(child.EdgeStart, child.EdgeLength)
                );
                var newNextFirst = FirstSegment(
                    newBranch.EdgeText.AsSpan(newBranch.EdgeStart, newBranch.EdgeLength)
                );
                splitNode.Children = new Dictionary<string, RestPathTrieNode>(
                    StringComparer.Ordinal
                )
                {
                    [childNextFirst.ToString()] = child,
                    [newNextFirst.ToString()] = newBranch,
                };
                ReplaceChild(node, firstSeg, splitNode);
                return newBranch;
            }
        }
    }

    private static bool TryLookupRestPath(
        RestPathTrieNode root,
        string upperRoute,
        out (string Service, string Operation, string Source) owner
    )
    {
        var node = root;
        if (upperRoute.Length > 0)
        {
            var start = 0;
            var length = upperRoute.Length;
            while (true)
            {
                var rem = upperRoute.AsSpan(start, length);
                var child = FindChild(node, FirstSegment(rem));
                if (child is null)
                {
                    owner = default;
                    return false;
                }

                var edge = child.EdgeText.AsSpan(child.EdgeStart, child.EdgeLength);
                if (rem.Length < edge.Length || !rem[..edge.Length].SequenceEqual(edge))
                {
                    owner = default;
                    return false;
                }

                if (rem.Length == edge.Length)
                {
                    node = child;
                    break;
                }

                if (rem[edge.Length] != '/')
                {
                    owner = default;
                    return false;
                }

                start += edge.Length + 1;
                length -= edge.Length + 1;
                node = child;
            }
        }

        if (node.Owner is { } held)
        {
            owner = held;
            return true;
        }

        owner = default;
        return false;
    }

    /// <summary>The pointer of a fragment (OT-CAT-090): <c>/&lt;i&gt;</c>, the index among the catalogs.</summary>
    private static string Fragment(int index) => "/" + index.ToString(CultureInfo.InvariantCulture);

    /// <summary>
    /// Normalizes a path part once as a <c>'/'</c>-joined route template without regard to ASCII
    /// case (OT-CAT-070): every <c>{name}</c> within one segment becomes <c>{}</c>, and each
    /// delimiter is scanned at most once so unclosed braces stay O(n) and never collapse across
    /// <c>'/'</c>.
    /// </summary>
    private static string NormalizePart(string part)
    {
        var span = part.AsSpan();
        var builder = new StringBuilder(part.Length);
        var start = 0;
        while (true)
        {
            var slash = span[start..].IndexOf('/');
            var segment = slash < 0 ? span[start..] : span.Slice(start, slash);
            AppendNormalizedSegment(builder, segment);
            if (slash < 0)
            {
                return builder.ToString();
            }

            builder.Append('/');
            start += slash + 1;
        }
    }

    private static void AppendNormalizedSegment(StringBuilder builder, ReadOnlySpan<char> segment)
    {
        var nextClose = -1;
        for (var i = 0; i < segment.Length; i++)
        {
            if (segment[i] == '{')
            {
                if (nextClose <= i)
                {
                    var rel = segment[(i + 1)..].IndexOf('}');
                    nextClose = rel < 0 ? segment.Length : i + 1 + rel;
                }

                if (nextClose < segment.Length)
                {
                    builder.Append("{}");
                    i = nextClose;
                    continue;
                }
            }

            builder.Append(
                char.IsAsciiLetterLower(segment[i]) ? (char)(segment[i] - ('a' - 'A')) : segment[i]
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
