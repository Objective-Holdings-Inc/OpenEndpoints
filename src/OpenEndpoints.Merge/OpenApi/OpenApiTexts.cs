using System.Text.Json;
using System.Text.Json.Nodes;
using OpenEndpoints.Merge.Catalog;
using OpenEndpoints.Merge.Diagnostics;
using OpenEndpoints.Merge.Json;

namespace OpenEndpoints.Merge.OpenApi;

/// <summary>
/// The texts of an OpenAPI source document that the merge reads as strings without a type test: a
/// tag <c>name</c> and <c>description</c> and an <c>operationId</c>, plus the <c>openapi</c> 3.2
/// version floor check. One that is present and not a string is refused with
/// <see cref="OemCodes.InvalidJson"/> before the merge reads it.
/// </summary>
internal static class OpenApiTexts
{
    public static MergeDiagnostic? CheckVersionFloor(
        JsonObject document,
        string messagePrefix,
        string? source = null
    )
    {
        var hasVersion = document.TryGetPropertyValue("openapi", out var versionNode);
        var (version, versionCut) = ReadVersionPrefix(versionNode);
        if (version is not null && version.StartsWith("3.2.", StringComparison.Ordinal))
        {
            return null;
        }

        var found =
            version is not null ? $"'{FormatBoundedVersion(version, versionCut)}'"
            : !hasVersion ? "'<missing>'"
            : CatalogSchema.Shown(versionNode);
        return new MergeDiagnostic(
            OemCodes.VersionFloor,
            MergeSeverity.Error,
            "/openapi",
            $"{messagePrefix}{found}.",
            DiagnosticText.BoundedSource(source)
        );
    }

    private static (string? Version, bool Truncated) ReadVersionPrefix(JsonNode? versionNode)
    {
        if (versionNode is not JsonValue versionValue)
        {
            return (null, false);
        }

        if (
            CatalogSchema.TryReadLongJsonElementStringPrefix(
                versionValue,
                65,
                out var longPrefix,
                out var longCut
            )
        )
        {
            return (longPrefix, longCut);
        }

        return versionValue.TryGetValue<string>(out var text) ? (text, false) : (null, false);
    }

    private static string FormatBoundedVersion(string version, bool alreadyTruncated)
    {
        var bounded = DiagnosticText.Bounded(version);
        if (alreadyTruncated && !bounded.EndsWith("...", StringComparison.Ordinal))
        {
            return bounded + "...";
        }

        return bounded;
    }

    public static void Check(JsonObject document, string source, List<MergeDiagnostic> diagnostics)
    {
        var refusals = new CatalogSchema.Refusals(
            diagnostics,
            source,
            OemCodes.InvalidJson,
            "document"
        );
        var refCap = new DiagnosticCap(diagnostics, OemCodes.ExternalRef, "invalid $ref target");
        if (
            document.TryGetPropertyValue("security", out var rootSecurity)
            && rootSecurity is not JsonArray
        )
        {
            if (refusals.IsFull)
            {
                refusals.CountOnly();
            }
            else
            {
                refusals.Add(
                    "/security",
                    $"'security' must be an array; found {CatalogSchema.Shown(rootSecurity)}."
                );
            }
        }

        if (document.TryGetPropertyValue("components", out var componentsNode))
        {
            if (componentsNode is not JsonObject componentsObj)
            {
                if (refusals.IsFull)
                {
                    refusals.CountOnly();
                }
                else
                {
                    refusals.Add(
                        "/components",
                        $"'components' must be an object; found {CatalogSchema.Shown(componentsNode)}."
                    );
                }
            }
            else
            {
                foreach (var mapName in OpenApiMerger.ComponentMaps)
                {
                    if (componentsObj.TryGetPropertyValue(mapName, out var mapNode))
                    {
                        if (mapNode is not JsonObject mapObj)
                        {
                            if (refusals.IsFull)
                            {
                                refusals.CountOnly();
                            }
                            else
                            {
                                refusals.Add(
                                    "/components/" + mapName,
                                    $"'components/{mapName}' must be an object; found {CatalogSchema.Shown(mapNode)}."
                                );
                            }
                        }
                        else
                        {
                            var isSchemas = string.Equals(
                                mapName,
                                "schemas",
                                StringComparison.Ordinal
                            );
                            var isPathItems = string.Equals(
                                mapName,
                                "pathItems",
                                StringComparison.Ordinal
                            );
                            var isCallbacks = string.Equals(
                                mapName,
                                "callbacks",
                                StringComparison.Ordinal
                            );
                            foreach (var entry in mapObj)
                            {
                                if (entry.Value is JsonObject entryObj)
                                {
                                    if (isPathItems)
                                    {
                                        CheckPathItemTree(
                                            entryObj,
                                            new JsonTree.PathPointer(
                                                null,
                                                "/components/pathItems/",
                                                entry.Key
                                            ),
                                            source,
                                            refusals,
                                            refCap
                                        );
                                    }
                                    else if (isCallbacks)
                                    {
                                        var cbPointer = new JsonTree.PathPointer(
                                            null,
                                            "/components/callbacks/",
                                            entry.Key
                                        );
                                        if (
                                            !CheckCallbackReference(
                                                entryObj,
                                                cbPointer,
                                                source,
                                                refusals,
                                                refCap
                                            )
                                        )
                                        {
                                            CheckCallbackObject(
                                                entryObj,
                                                cbPointer,
                                                stack: null,
                                                source,
                                                refusals,
                                                refCap
                                            );
                                        }
                                    }

                                    continue;
                                }

                                if (isSchemas && IsBooleanJsonValue(entry.Value))
                                {
                                    continue;
                                }

                                if (refusals.IsFull)
                                {
                                    refusals.CountOnly();
                                }
                                else
                                {
                                    var expected = isSchemas ? "an object or boolean" : "an object";
                                    refusals.Add(
                                        new JsonTree.PathPointer(
                                            null,
                                            "/components/" + mapName + "/",
                                            entry.Key
                                        ).Format(),
                                        $"'components/{mapName}/{DiagnosticText.Bounded(entry.Key)}' must be {expected}; found {CatalogSchema.Shown(entry.Value)}."
                                    );
                                }
                            }
                        }
                    }
                }
            }
        }

        if (document.TryGetPropertyValue("tags", out var tagsNode))
        {
            if (tagsNode is not JsonArray tags)
            {
                if (refusals.IsFull)
                {
                    refusals.CountOnly();
                }
                else
                {
                    refusals.Add(
                        "/tags",
                        $"'tags' must be an array; found {CatalogSchema.Shown(tagsNode)}."
                    );
                }
            }
            else
            {
                for (var i = 0; i < tags.Count; i++)
                {
                    if (tags[i] is not JsonObject tag)
                    {
                        if (refusals.IsFull)
                        {
                            refusals.CountOnly();
                        }
                        else
                        {
                            var idx = CatalogSchema.Index(i);
                            refusals.Add(
                                "/tags/" + idx,
                                $"'tags/{idx}' must be an object; found {CatalogSchema.Shown(tags[i])}."
                            );
                        }

                        continue;
                    }

                    RequireTagText(tag, "name", i, refusals);
                    RequireTagText(tag, "description", i, refusals);
                }
            }
        }

        if (document.TryGetPropertyValue("paths", out var pathsNode))
        {
            if (pathsNode is not JsonObject pathsObj)
            {
                if (refusals.IsFull)
                {
                    refusals.CountOnly();
                }
                else
                {
                    refusals.Add(
                        "/paths",
                        $"'paths' must be an object; found {CatalogSchema.Shown(pathsNode)}."
                    );
                }
            }
            else
            {
                foreach (var entry in pathsObj)
                {
                    if (entry.Key.StartsWith("x-", StringComparison.Ordinal))
                    {
                        continue;
                    }

                    if (!entry.Key.StartsWith('/', StringComparison.Ordinal))
                    {
                        if (refusals.IsFull)
                        {
                            refusals.CountOnly();
                        }
                        else
                        {
                            refusals.Add(
                                new JsonTree.PathPointer(null, "/paths/", entry.Key).Format(),
                                $"Path key '{DiagnosticText.Bounded(entry.Key)}' must start with '/'."
                            );
                        }

                        continue;
                    }

                    if (entry.Value is not JsonObject pathItem)
                    {
                        if (refusals.IsFull)
                        {
                            refusals.CountOnly();
                        }
                        else
                        {
                            refusals.Add(
                                new JsonTree.PathPointer(null, "/paths/", entry.Key).Format(),
                                $"'paths/{DiagnosticText.Bounded(entry.Key)}' must be an object; found {CatalogSchema.Shown(entry.Value)}."
                            );
                        }

                        continue;
                    }

                    CheckPathItemTree(
                        pathItem,
                        new JsonTree.PathPointer(null, "/paths/", entry.Key),
                        source,
                        refusals,
                        refCap
                    );
                }
            }
        }

        if (document.TryGetPropertyValue("webhooks", out var webhooksNode))
        {
            if (webhooksNode is not JsonObject webhooksObj)
            {
                if (refusals.IsFull)
                {
                    refusals.CountOnly();
                }
                else
                {
                    refusals.Add(
                        "/webhooks",
                        $"'webhooks' must be an object; found {CatalogSchema.Shown(webhooksNode)}."
                    );
                }
            }
            else
            {
                foreach (var entry in webhooksObj)
                {
                    if (entry.Value is not JsonObject webhookItem)
                    {
                        if (refusals.IsFull)
                        {
                            refusals.CountOnly();
                        }
                        else
                        {
                            refusals.Add(
                                new JsonTree.PathPointer(null, "/webhooks/", entry.Key).Format(),
                                $"'webhooks/{DiagnosticText.Bounded(entry.Key)}' must be an object; found {CatalogSchema.Shown(entry.Value)}."
                            );
                        }

                        continue;
                    }

                    CheckPathItemTree(
                        webhookItem,
                        new JsonTree.PathPointer(null, "/webhooks/", entry.Key),
                        source,
                        refusals,
                        refCap
                    );
                }
            }
        }

        refusals.Close();
        refCap.Close();
    }

    private static bool IsBooleanJsonValue(JsonNode? node) =>
        node is JsonValue v
        && (
            JsonTree.TryGetElement(v, out var element)
                ? element.ValueKind is JsonValueKind.True or JsonValueKind.False
                : v.TryGetValue<bool>(out _)
        );

    private static bool CheckCallbackReference(
        JsonObject cbObj,
        JsonTree.PathPointer cbPointer,
        string source,
        CatalogSchema.Refusals refusals,
        DiagnosticCap refCap
    )
    {
        if (!cbObj.TryGetPropertyValue("$ref", out var cbRefNode))
        {
            return false;
        }

        if (cbRefNode is not JsonValue cbRefVal || !cbRefVal.TryGetValue<string>(out var cbRefText))
        {
            if (refusals.IsFull)
            {
                refusals.CountOnly();
            }
            else
            {
                refusals.Add(
                    cbPointer.FormatWith("/$ref"),
                    $"'$ref' must be a string; found {CatalogSchema.Shown(cbRefNode)}."
                );
            }
        }
        else if (
            !(
                RefRewriter.TryParseComponentRef(
                    cbRefText,
                    out var map,
                    out _,
                    out _,
                    out var suffix
                )
                && string.Equals(map, "callbacks", StringComparison.Ordinal)
                && suffix.Length == 0
            )
        )
        {
            if (refCap.IsFull)
            {
                refCap.CountOnly();
            }
            else
            {
                refCap.Record(
                    new MergeDiagnostic(
                        OemCodes.ExternalRef,
                        MergeSeverity.Error,
                        cbPointer.FormatWith("/$ref"),
                        $"Callback $ref '{DiagnosticText.Bounded(cbRefText)}' must target '#/components/callbacks/<name>'.",
                        source
                    )
                );
            }
        }

        foreach (var sibling in cbObj)
        {
            if (string.Equals(sibling.Key, "$ref", StringComparison.Ordinal))
            {
                continue;
            }

            if (
                string.Equals(sibling.Key, "summary", StringComparison.Ordinal)
                || string.Equals(sibling.Key, "description", StringComparison.Ordinal)
            )
            {
                if (!JsonTree.IsStringValue(sibling.Value))
                {
                    if (refusals.IsFull)
                    {
                        refusals.CountOnly();
                    }
                    else
                    {
                        refusals.Add(
                            cbPointer.FormatWith("/", sibling.Key),
                            $"'{sibling.Key}' must be a string; found {CatalogSchema.Shown(sibling.Value)}."
                        );
                    }
                }

                continue;
            }

            if (refusals.IsFull)
            {
                refusals.CountOnly();
            }
            else
            {
                refusals.Add(
                    cbPointer.FormatWith("/", sibling.Key),
                    $"Callback Reference Object must not contain sibling property '{DiagnosticText.Bounded(sibling.Key)}'."
                );
            }
        }

        return true;
    }

    private static void CheckCallbackObject(
        JsonObject callbackObj,
        JsonTree.PathPointer callbackPointer,
        Stack<(JsonObject Item, JsonTree.PathPointer Pointer)>? stack,
        string source,
        CatalogSchema.Refusals refusals,
        DiagnosticCap refCap
    )
    {
        var nested = (List<(JsonObject Item, JsonTree.PathPointer Pointer)>?)null;
        foreach (var expr in callbackObj)
        {
            if (expr.Key.StartsWith("x-", StringComparison.Ordinal))
            {
                continue;
            }

            if (expr.Value is not JsonObject exprItem)
            {
                if (refusals.IsFull)
                {
                    refusals.CountOnly();
                }
                else
                {
                    refusals.Add(
                        callbackPointer.FormatWith("/", expr.Key),
                        $"'{DiagnosticText.Bounded(expr.Key)}' must be an object; found {CatalogSchema.Shown(expr.Value)}."
                    );
                }

                continue;
            }

            var exprPtr = new JsonTree.PathPointer(callbackPointer, "/", expr.Key);
            if (stack is null)
            {
                CheckPathItemTree(exprItem, exprPtr, source, refusals, refCap);
            }
            else
            {
                nested ??= [];
                nested.Add((exprItem, exprPtr));
            }
        }

        if (stack is not null && nested is { Count: > 0 })
        {
            for (var i = nested.Count - 1; i >= 0; i--)
            {
                stack.Push(nested[i]);
            }
        }
    }

    private static void CheckPathItemTree(
        JsonObject rootItem,
        JsonTree.PathPointer rootPointer,
        string source,
        CatalogSchema.Refusals refusals,
        DiagnosticCap refCap
    )
    {
        var stack = new Stack<(JsonObject Item, JsonTree.PathPointer Pointer)>();
        stack.Push((rootItem, rootPointer));
        while (stack.Count > 0)
        {
            var (item, itemPointer) = stack.Pop();
            if (item.TryGetPropertyValue("$ref", out var refNode))
            {
                if (refNode is not JsonValue refVal || !refVal.TryGetValue<string>(out var refText))
                {
                    if (refusals.IsFull)
                    {
                        refusals.CountOnly();
                    }
                    else
                    {
                        refusals.Add(
                            itemPointer.FormatWith("/$ref"),
                            $"'$ref' must be a string; found {CatalogSchema.Shown(refNode)}."
                        );
                    }
                }
                else if (
                    !(
                        RefRewriter.TryParseComponentRef(
                            refText,
                            out var map,
                            out _,
                            out _,
                            out var suffix
                        )
                        && string.Equals(map, "pathItems", StringComparison.Ordinal)
                        && suffix.Length == 0
                    )
                )
                {
                    if (refCap.IsFull)
                    {
                        refCap.CountOnly();
                    }
                    else
                    {
                        refCap.Record(
                            new MergeDiagnostic(
                                OemCodes.ExternalRef,
                                MergeSeverity.Error,
                                itemPointer.FormatWith("/$ref"),
                                $"Path item $ref '{DiagnosticText.Bounded(refText)}' must target '#/components/pathItems/<name>'.",
                                source
                            )
                        );
                    }
                }
            }

            if (
                item.TryGetPropertyValue("servers", out var pathServers)
                && pathServers is not JsonArray
            )
            {
                if (refusals.IsFull)
                {
                    refusals.CountOnly();
                }
                else
                {
                    refusals.Add(
                        itemPointer.FormatWith("/servers"),
                        $"'servers' must be an array; found {CatalogSchema.Shown(pathServers)}."
                    );
                }
            }

            foreach (var member in item)
            {
                if (!OpenApiMethods.IsMethod(member.Key))
                {
                    continue;
                }

                if (member.Value is not JsonObject operation)
                {
                    if (refusals.IsFull)
                    {
                        refusals.CountOnly();
                    }
                    else
                    {
                        refusals.Add(
                            itemPointer.FormatWith("/" + member.Key),
                            $"'{member.Key}' must be an object; found {CatalogSchema.Shown(member.Value)}."
                        );
                    }

                    continue;
                }

                CheckOperation(
                    itemPointer,
                    member.Key,
                    isAdditional: false,
                    operation,
                    stack,
                    source,
                    refusals,
                    refCap
                );
            }

            if (item.TryGetPropertyValue("additionalOperations", out var additionalNode))
            {
                if (additionalNode is not JsonObject additionalObj)
                {
                    if (refusals.IsFull)
                    {
                        refusals.CountOnly();
                    }
                    else
                    {
                        refusals.Add(
                            itemPointer.FormatWith("/additionalOperations"),
                            $"'additionalOperations' must be an object; found {CatalogSchema.Shown(additionalNode)}."
                        );
                    }
                }
                else
                {
                    foreach (var addEntry in additionalObj)
                    {
                        if (addEntry.Value is not JsonObject operation)
                        {
                            if (refusals.IsFull)
                            {
                                refusals.CountOnly();
                            }
                            else
                            {
                                refusals.Add(
                                    itemPointer.FormatWith("/additionalOperations/", addEntry.Key),
                                    $"'additionalOperations/{DiagnosticText.Bounded(addEntry.Key)}' must be an object; found {CatalogSchema.Shown(addEntry.Value)}."
                                );
                            }

                            continue;
                        }

                        CheckOperation(
                            itemPointer,
                            addEntry.Key,
                            isAdditional: true,
                            operation,
                            stack,
                            source,
                            refusals,
                            refCap
                        );
                    }
                }
            }
        }
    }

    private static void CheckOperation(
        JsonTree.PathPointer itemPointer,
        string methodKey,
        bool isAdditional,
        JsonObject operation,
        Stack<(JsonObject Item, JsonTree.PathPointer Pointer)> stack,
        string source,
        CatalogSchema.Refusals refusals,
        DiagnosticCap refCap
    )
    {
        var opPrefix = isAdditional ? "/additionalOperations/" : "/" + methodKey;
        var opToken = isAdditional ? methodKey : null;
        if (
            operation.TryGetPropertyValue("operationId", out var opNode)
            && !JsonTree.IsStringValue(opNode)
        )
        {
            if (refusals.IsFull)
            {
                refusals.CountOnly();
            }
            else
            {
                refusals.Add(
                    itemPointer.FormatWith(opPrefix, opToken, "/operationId"),
                    $"'operationId' must be a string; found {CatalogSchema.Shown(opNode)}."
                );
            }
        }

        if (
            operation.TryGetPropertyValue("security", out var opSecurity)
            && opSecurity is not JsonArray
        )
        {
            if (refusals.IsFull)
            {
                refusals.CountOnly();
            }
            else
            {
                refusals.Add(
                    itemPointer.FormatWith(opPrefix, opToken, "/security"),
                    $"'security' must be an array; found {CatalogSchema.Shown(opSecurity)}."
                );
            }
        }

        if (
            operation.TryGetPropertyValue("servers", out var opServers)
            && opServers is not JsonArray
        )
        {
            if (refusals.IsFull)
            {
                refusals.CountOnly();
            }
            else
            {
                refusals.Add(
                    itemPointer.FormatWith(opPrefix, opToken, "/servers"),
                    $"'servers' must be an array; found {CatalogSchema.Shown(opServers)}."
                );
            }
        }

        if (operation.TryGetPropertyValue("callbacks", out var callbacksNode))
        {
            if (callbacksNode is not JsonObject callbacksObj)
            {
                if (refusals.IsFull)
                {
                    refusals.CountOnly();
                }
                else
                {
                    refusals.Add(
                        itemPointer.FormatWith(opPrefix, opToken, "/callbacks"),
                        $"'callbacks' must be an object; found {CatalogSchema.Shown(callbacksNode)}."
                    );
                }
            }
            else
            {
                var opChain = (JsonTree.PathPointer?)null;
                foreach (var cbEntry in callbacksObj)
                {
                    opChain ??= new JsonTree.PathPointer(itemPointer, opPrefix, opToken);
                    var cbPointer = new JsonTree.PathPointer(opChain, "/callbacks/", cbEntry.Key);
                    if (cbEntry.Value is not JsonObject cbObj)
                    {
                        if (refusals.IsFull)
                        {
                            refusals.CountOnly();
                        }
                        else
                        {
                            refusals.Add(
                                cbPointer.Format(),
                                $"'callbacks/{DiagnosticText.Bounded(cbEntry.Key)}' must be an object; found {CatalogSchema.Shown(cbEntry.Value)}."
                            );
                        }

                        continue;
                    }

                    if (CheckCallbackReference(cbObj, cbPointer, source, refusals, refCap))
                    {
                        continue;
                    }

                    CheckCallbackObject(cbObj, cbPointer, stack, source, refusals, refCap);
                }
            }
        }
    }

    private static void RequireTagText(
        JsonObject owner,
        string name,
        int index,
        CatalogSchema.Refusals refusals
    )
    {
        if (owner.TryGetPropertyValue(name, out var node) && !JsonTree.IsStringValue(node))
        {
            if (refusals.IsFull)
            {
                refusals.CountOnly();
            }
            else
            {
                refusals.Add(
                    "/tags/" + CatalogSchema.Index(index) + "/" + name,
                    $"'{name}' must be a string; found {CatalogSchema.Shown(node)}."
                );
            }
        }
    }
}
