// Copyright (c) 2026 Objective Holdings Inc.
// SPDX-License-Identifier: LicenseRef-Objective-Holdings-SAL-1.0
// Source-available, not open source. Use is subject to LICENSE.md in the repository root.
using System.Globalization;
using System.Text;
using System.Text.Json.Nodes;
using OpenEndpoints.Merge.Diagnostics;
using OpenEndpoints.Merge.Documents;
using OpenEndpoints.Merge.Json;

namespace OpenEndpoints.Merge.OpenApi;

internal static class OpenApiMerger
{
    private static readonly string[] ComponentMaps =
    [
        "schemas",
        "responses",
        "parameters",
        "examples",
        "requestBodies",
        "headers",
        "links",
        "callbacks",
        "pathItems",
        "mediaTypes",
    ];

    public static JsonObject? Merge(
        IReadOnlyList<NormalizedDocument> documents,
        MergeOptions options,
        List<MergeDiagnostic> diagnostics
    )
    {
        var openApiDocs = documents.Where(static d => d.OpenApi is not null).ToArray();
        if (openApiDocs.Length == 0)
        {
            return null;
        }

        var merged = new JsonObject
        {
            ["openapi"] = "3.2.0",
            ["info"] = new JsonObject { ["title"] = options.Title, ["version"] = options.Version },
        };
        if (options.Self is not null)
        {
            merged["$self"] = options.Self;
        }

        if (options.JsonSchemaDialect is not null)
        {
            merged["jsonSchemaDialect"] = options.JsonSchemaDialect;
        }

        if (options.Servers.Count > 0)
        {
            var servers = new JsonArray();
            for (var i = 0; i < options.Servers.Count; i++)
            {
                var server = options.Servers[i];
                if (InjectedServerAddress.IsForbidden(server))
                {
                    diagnostics.Add(
                        new MergeDiagnostic(
                            OemCodes.BakedLoopback,
                            MergeSeverity.Error,
                            "/servers/" + i.ToString(CultureInfo.InvariantCulture),
                            "OpenAPI servers must be absolute http(s) and must not use localhost or a loopback address. Inject OT_BASE_ADDRESS or OpenTransport:BaseAddress, or omit servers.",
                            server
                        )
                    );
                    continue;
                }

                JsonTree.Add(servers, new JsonObject { ["url"] = server });
            }

            if (servers.Count > 0)
            {
                merged["servers"] = servers;
            }
        }

        var paths = new JsonObject();
        var components = new JsonObject();
        var tagsByName = new Dictionary<string, (JsonObject Tag, string Service)>(
            StringComparer.Ordinal
        );
        var webhooks = new JsonObject();
        var operationIds = new Dictionary<string, string>(StringComparer.Ordinal);
        var rootExtensions = new Dictionary<string, (JsonNode Node, string Service)>(
            StringComparer.Ordinal
        );
        var firstExtensions = true;

        foreach (var document in openApiDocs)
        {
            var source = (JsonObject)document.OpenApi!.DeepClone();
            RefRewriter.CollectAndValidate(source, document.ServiceId, diagnostics);
            PushSecurityDown(source);
            DropSourceServers(source, document.ServiceId, diagnostics);
            MergeComponents(source, document, options, diagnostics, components);
            CollectOperationIds(source, document, options, diagnostics, operationIds);
            PrefixPathsAndStamp(source, document, diagnostics, paths);
            MergeTags(source, document, tagsByName, diagnostics);
            MergeWebhooks(source, document, diagnostics, webhooks);
            MergeRootExtensions(source, document, ref firstExtensions, rootExtensions, diagnostics);
        }

        merged["paths"] = paths;
        if (components.Count > 0)
        {
            merged["components"] = components;
        }

        var tags = BuildTags(tagsByName, openApiDocs, options);
        if (tags.Count > 0)
        {
            merged["tags"] = tags;
        }

        if (webhooks.Count > 0)
        {
            merged["webhooks"] = webhooks;
        }

        foreach (
            var (name, (node, _)) in rootExtensions.OrderBy(
                static x => x.Key,
                StringComparer.Ordinal
            )
        )
        {
            merged[name] = node.DeepClone();
        }

        return merged;
    }

    private static void PushSecurityDown(JsonObject source)
    {
        var rootSecurity = JsonTree.GetArray(source, "security");
        if (rootSecurity is null)
        {
            return;
        }

        foreach (var (_, pathItem) in JsonTree.EnumeratePathItems(source))
        {
            foreach (var (_, operation) in JsonTree.EnumerateOperations(pathItem))
            {
                if (!operation.ContainsKey("security"))
                {
                    operation["security"] = rootSecurity.DeepClone();
                }
            }
        }

        source.Remove("security");
    }

    private static void DropSourceServers(
        JsonObject source,
        string serviceId,
        List<MergeDiagnostic> diagnostics
    )
    {
        if (source.ContainsKey("servers"))
        {
            diagnostics.Add(
                new MergeDiagnostic(
                    OemCodes.SourceServersDropped,
                    MergeSeverity.Warning,
                    "/servers",
                    "Source servers are dropped; merge configuration supplies servers.",
                    serviceId
                )
            );
            source.Remove("servers");
        }

        foreach (var (path, pathItem) in JsonTree.EnumeratePathItems(source))
        {
            KeepAbsoluteServers(
                pathItem,
                "/paths/" + JsonPointer.Escape(path) + "/servers",
                serviceId,
                diagnostics
            );
            foreach (var (method, operation) in JsonTree.EnumerateOperations(pathItem))
            {
                KeepAbsoluteServers(
                    operation,
                    "/paths/" + JsonPointer.Escape(path) + "/" + method + "/servers",
                    serviceId,
                    diagnostics
                );
            }
        }
    }

    private static void KeepAbsoluteServers(
        JsonObject container,
        string pointer,
        string serviceId,
        List<MergeDiagnostic> diagnostics
    )
    {
        if (JsonTree.GetArray(container, "servers") is not { } servers)
        {
            return;
        }

        var kept = new JsonArray();
        foreach (var item in servers)
        {
            if (
                item is JsonObject server
                && server.TryGetPropertyValue("url", out var urlNode)
                && urlNode is JsonValue urlValue
                && urlValue.TryGetValue<string>(out var url)
                && (
                    url.StartsWith("https://", StringComparison.Ordinal)
                    || url.StartsWith("http://", StringComparison.Ordinal)
                )
            )
            {
                if (InjectedServerAddress.IsLoopback(url))
                {
                    diagnostics.Add(
                        new MergeDiagnostic(
                            OemCodes.BakedLoopback,
                            MergeSeverity.Error,
                            pointer,
                            "Path or operation servers must not use localhost or a loopback address.",
                            serviceId
                        )
                    );
                    continue;
                }

                JsonTree.Add(kept, item.DeepClone());
                diagnostics.Add(
                    new MergeDiagnostic(
                        OemCodes.AbsoluteServerKept,
                        MergeSeverity.Warning,
                        pointer,
                        $"Absolute server '{url}' kept as a path or operation override.",
                        serviceId
                    )
                );
            }
        }

        if (kept.Count > 0)
        {
            container["servers"] = kept;
        }
        else
        {
            container.Remove("servers");
        }
    }

    private static void PrefixPathsAndStamp(
        JsonObject source,
        NormalizedDocument document,
        List<MergeDiagnostic> diagnostics,
        JsonObject paths
    )
    {
        if (JsonTree.GetObject(source, "paths") is not { } sourcePaths)
        {
            return;
        }

        foreach (var property in sourcePaths.ToArray())
        {
            var prefixed = CombinePath(document.MountPrefix, property.Key);
            if (property.Value is not JsonObject pathItem)
            {
                continue;
            }

            pathItem["x-openendpoints-service"] = document.ServiceId;
            foreach (var (_, operation) in JsonTree.EnumerateOperations(pathItem))
            {
                operation["x-openendpoints-service"] = document.ServiceId;
            }

            if (
                !paths.TryGetPropertyValue(prefixed, out var existing)
                || existing is not JsonObject existingItem
            )
            {
                paths[prefixed] = pathItem.DeepClone();
                continue;
            }

            foreach (var (method, operation) in JsonTree.EnumerateOperations(pathItem))
            {
                if (OpenApiMethods.IsMethod(method) && existingItem.ContainsKey(method))
                {
                    diagnostics.Add(
                        new MergeDiagnostic(
                            OemCodes.DuplicatePathMethod,
                            MergeSeverity.Error,
                            "/paths/" + JsonPointer.Escape(prefixed) + "/" + method,
                            $"Path '{prefixed}' method '{method}' is defined by more than one service.",
                            existingItem["x-openendpoints-service"]?.GetValue<string>(),
                            document.ServiceId
                        )
                    );
                    continue;
                }

                existingItem[method] = operation.DeepClone();
            }
        }
    }

    private static void MergeComponents(
        JsonObject source,
        NormalizedDocument document,
        MergeOptions options,
        List<MergeDiagnostic> diagnostics,
        JsonObject components
    )
    {
        if (JsonTree.GetObject(source, "components") is not { } sourceComponents)
        {
            return;
        }

        if (JsonTree.GetObject(sourceComponents, "securitySchemes") is { } schemes)
        {
            MergeMap(
                schemes,
                document,
                GetOrCreate(components, "securitySchemes"),
                "securitySchemes",
                SchemaConflictPolicy.Error,
                diagnostics,
                source
            );
        }

        foreach (var mapName in ComponentMaps)
        {
            if (JsonTree.GetObject(sourceComponents, mapName) is not { } map)
            {
                continue;
            }

            MergeMap(
                map,
                document,
                GetOrCreate(components, mapName),
                mapName,
                options.OnSchemaConflict,
                diagnostics,
                source
            );
        }
    }

    private static void MergeMap(
        JsonObject incoming,
        NormalizedDocument document,
        JsonObject target,
        string mapName,
        SchemaConflictPolicy policy,
        List<MergeDiagnostic> diagnostics,
        JsonObject sourceDocument
    )
    {
        var rename = new Dictionary<string, string>(StringComparer.Ordinal);
        foreach (var property in incoming)
        {
            if (property.Value is null)
            {
                continue;
            }

            if (!target.TryGetPropertyValue(property.Key, out var existing) || existing is null)
            {
                target[property.Key] = property.Value.DeepClone();
                continue;
            }

            if (DeterministicJson.StructurallyEqual(existing, property.Value))
            {
                continue;
            }

            if (policy == SchemaConflictPolicy.Prefix)
            {
                var qualified = QualifyName(document.ServiceId, property.Key);
                var originalRef =
                    "#/components/" + mapName + "/" + JsonPointer.Escape(property.Key);
                var newRef = "#/components/" + mapName + "/" + JsonPointer.Escape(qualified);
                rename[originalRef] = newRef;
                target[qualified] = property.Value.DeepClone();
                continue;
            }

            var code =
                mapName == "securitySchemes"
                    ? OemCodes.SecuritySchemeConflict
                    : OemCodes.ComponentConflict;
            diagnostics.Add(
                new MergeDiagnostic(
                    code,
                    MergeSeverity.Error,
                    "/components/" + mapName + "/" + JsonPointer.Escape(property.Key),
                    $"Component '{mapName}/{property.Key}' differs between services.",
                    existing.Parent is JsonObject parent
                    && parent.TryGetPropertyValue("x-openendpoints-service", out var stamped)
                        ? stamped?.GetValue<string>()
                        : null,
                    document.ServiceId,
                    DeterministicJson.Diff(existing, property.Value)
                )
            );
        }

        if (rename.Count > 0)
        {
            RefRewriter.Rewrite(sourceDocument, rename);
            var paths = JsonTree.GetObject(sourceDocument, "paths");
            if (paths is not null)
            {
                RefRewriter.Rewrite(paths, rename);
            }
        }
    }

    private static void MergeTags(
        JsonObject source,
        NormalizedDocument document,
        Dictionary<string, (JsonObject Tag, string Service)> tagsByName,
        List<MergeDiagnostic> diagnostics
    )
    {
        if (JsonTree.GetArray(source, "tags") is not { } tags)
        {
            return;
        }

        foreach (var item in tags)
        {
            if (item is not JsonObject tag)
            {
                continue;
            }

            var name = JsonTree.GetString(tag, "name");
            if (name is null)
            {
                continue;
            }

            if (!tagsByName.TryGetValue(name, out var existing))
            {
                var clone = (JsonObject)tag.DeepClone();
                if (document.ServiceId.Length > 0 && !clone.ContainsKey("parent"))
                {
                    clone["parent"] = document.ServiceId;
                }

                tagsByName[name] = (clone, document.ServiceId);
                continue;
            }

            var existingDescription = JsonTree.GetString(existing.Tag, "description");
            var incomingDescription = JsonTree.GetString(tag, "description");
            if (!string.Equals(existingDescription, incomingDescription, StringComparison.Ordinal))
            {
                diagnostics.Add(
                    new MergeDiagnostic(
                        OemCodes.TagDescriptionMismatch,
                        MergeSeverity.Warning,
                        "/tags/" + JsonPointer.Escape(name),
                        $"Tag '{name}' has different descriptions; the first service wins.",
                        existing.Service,
                        document.ServiceId
                    )
                );
            }
        }
    }

    private static JsonArray BuildTags(
        Dictionary<string, (JsonObject Tag, string Service)> tagsByName,
        NormalizedDocument[] documents,
        MergeOptions options
    )
    {
        var tags = new JsonArray();
        if (options.GroupByService)
        {
            foreach (
                var document in documents.OrderBy(static d => d.ServiceId, StringComparer.Ordinal)
            )
            {
                JsonTree.Add(
                    tags,
                    new JsonObject
                    {
                        ["name"] = document.ServiceId,
                        ["kind"] = "nav",
                        ["summary"] = document.ServiceId,
                    }
                );
            }
        }

        foreach (var name in tagsByName.Keys.OrderBy(static n => n, StringComparer.Ordinal))
        {
            JsonTree.Add(tags, tagsByName[name].Tag);
        }

        return tags;
    }

    private static void MergeWebhooks(
        JsonObject source,
        NormalizedDocument document,
        List<MergeDiagnostic> diagnostics,
        JsonObject webhooks
    )
    {
        if (JsonTree.GetObject(source, "webhooks") is not { } sourceWebhooks)
        {
            return;
        }

        foreach (var property in sourceWebhooks)
        {
            var name = document.ServiceId + "." + property.Key;
            if (webhooks.ContainsKey(name))
            {
                diagnostics.Add(
                    new MergeDiagnostic(
                        OemCodes.WebhookConflict,
                        MergeSeverity.Error,
                        "/webhooks/" + JsonPointer.Escape(name),
                        $"Webhook '{name}' is defined more than once.",
                        document.ServiceId
                    )
                );
                continue;
            }

            webhooks[name] = property.Value?.DeepClone();
        }
    }

    private static void CollectOperationIds(
        JsonObject source,
        NormalizedDocument document,
        MergeOptions options,
        List<MergeDiagnostic> diagnostics,
        Dictionary<string, string> operationIds
    )
    {
        foreach (var (path, pathItem) in JsonTree.EnumeratePathItems(source))
        {
            foreach (var (method, operation) in JsonTree.EnumerateOperations(pathItem))
            {
                var operationId = JsonTree.GetString(operation, "operationId");
                if (operationId is null)
                {
                    continue;
                }

                if (options.OnOperationIdConflict == OperationIdConflictPolicy.Prefix)
                {
                    var qualified = document.ServiceId + "_" + operationId;
                    operation["operationId"] = qualified;
                    operationId = qualified;
                }

                if (
                    operationIds.TryGetValue(operationId, out var owner)
                    && !string.Equals(owner, document.ServiceId, StringComparison.Ordinal)
                )
                {
                    diagnostics.Add(
                        new MergeDiagnostic(
                            OemCodes.OperationIdConflict,
                            MergeSeverity.Error,
                            "/paths/" + JsonPointer.Escape(path) + "/" + method + "/operationId",
                            $"operationId '{operationId}' is not unique.",
                            owner,
                            document.ServiceId
                        )
                    );
                    continue;
                }

                operationIds[operationId] = document.ServiceId;
            }
        }
    }

    private static void MergeRootExtensions(
        JsonObject source,
        NormalizedDocument document,
        ref bool first,
        Dictionary<string, (JsonNode Node, string Service)> rootExtensions,
        List<MergeDiagnostic> diagnostics
    )
    {
        var incoming = new Dictionary<string, JsonNode>(StringComparer.Ordinal);
        foreach (var property in source)
        {
            if (
                !property.Key.StartsWith("x-", StringComparison.Ordinal)
                || property.Key.Equals("x-openendpoints-service", StringComparison.Ordinal)
                || property.Key.Equals("x-openendpoints-route", StringComparison.Ordinal)
                || property.Value is null
            )
            {
                continue;
            }

            incoming[property.Key] = property.Value;
        }

        if (first)
        {
            foreach (var pair in incoming)
            {
                rootExtensions[pair.Key] = (pair.Value.DeepClone(), document.ServiceId);
            }

            first = false;
            return;
        }

        var drop = new List<string>();
        foreach (var key in rootExtensions.Keys)
        {
            if (
                !incoming.TryGetValue(key, out var node)
                || !DeterministicJson.StructurallyEqual(rootExtensions[key].Node, node)
            )
            {
                drop.Add(key);
            }
        }

        foreach (var key in incoming.Keys)
        {
            if (!rootExtensions.ContainsKey(key))
            {
                drop.Add(key);
            }
        }

        foreach (var key in drop.Distinct(StringComparer.Ordinal))
        {
            diagnostics.Add(
                new MergeDiagnostic(
                    OemCodes.RootExtensionDropped,
                    MergeSeverity.Warning,
                    "/" + key,
                    $"Root extension '{key}' is not identical in every source and was dropped.",
                    document.ServiceId
                )
            );
            rootExtensions.Remove(key);
        }
    }

    private static JsonObject GetOrCreate(JsonObject parent, string name)
    {
        if (parent.TryGetPropertyValue(name, out var existing) && existing is JsonObject obj)
        {
            return obj;
        }

        var created = new JsonObject();
        parent[name] = created;
        return created;
    }

    internal static string CombinePath(string prefix, string path)
    {
        if (string.IsNullOrEmpty(prefix) || prefix == "/")
        {
            return path.StartsWith('/', StringComparison.Ordinal) ? path : "/" + path;
        }

        var trimmedPrefix = prefix.TrimEnd('/');
        if (!trimmedPrefix.StartsWith('/', StringComparison.Ordinal))
        {
            trimmedPrefix = "/" + trimmedPrefix;
        }

        if (string.IsNullOrEmpty(path) || path == "/")
        {
            return trimmedPrefix;
        }

        var trimmedPath = path.StartsWith('/', StringComparison.Ordinal) ? path : "/" + path;
        return trimmedPrefix + trimmedPath;
    }

    internal static string QualifyName(string serviceId, string name)
    {
        var builder = new StringBuilder();
        var upper = true;
        foreach (var ch in serviceId)
        {
            if (ch is '-' or '_' or '.')
            {
                upper = true;
                continue;
            }

            builder.Append(upper ? char.ToUpper(ch, CultureInfo.InvariantCulture) : ch);
            upper = false;
        }

        builder.Append(name);
        return builder.ToString();
    }
}
