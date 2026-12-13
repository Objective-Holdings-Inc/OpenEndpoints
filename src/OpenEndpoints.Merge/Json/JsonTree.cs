// Copyright (c) 2026 Objective Holdings Inc.
// SPDX-License-Identifier: LicenseRef-Objective-Holdings-SAL-1.0
// Source-available, not open source. Use is subject to LICENSE.md in the repository root.
using System.Text.Json.Nodes;

namespace OpenEndpoints.Merge.Json;

internal static class JsonTree
{
    public static JsonNode? Clone(JsonNode? node) => node?.DeepClone();

    public static JsonObject RequireObject(JsonNode? node, JsonObject? fallback = null) =>
        node as JsonObject ?? fallback ?? new JsonObject();

    public static string? GetString(JsonObject obj, string name) =>
        obj.TryGetPropertyValue(name, out var node) ? node?.GetValue<string>() : null;

    public static JsonObject? GetObject(JsonObject obj, string name) =>
        obj.TryGetPropertyValue(name, out var node) ? node as JsonObject : null;

    public static JsonArray? GetArray(JsonObject obj, string name) =>
        obj.TryGetPropertyValue(name, out var node) ? node as JsonArray : null;

    public static void Add(JsonArray array, JsonNode? node) => array.Add(node);

    public static void Add(JsonArray array, string value) =>
        array.Add((JsonNode?)JsonValue.Create(value));

    public static IEnumerable<(string Path, JsonObject Item)> EnumeratePathItems(
        JsonObject document
    )
    {
        if (GetObject(document, "paths") is not { } paths)
        {
            yield break;
        }

        foreach (var property in paths)
        {
            if (property.Value is JsonObject item)
            {
                yield return (property.Key, item);
            }
        }
    }

    public static IEnumerable<(string Method, JsonObject Operation)> EnumerateOperations(
        JsonObject pathItem
    )
    {
        foreach (var property in pathItem)
        {
            if (OpenApiMethods.IsMethod(property.Key) && property.Value is JsonObject operation)
            {
                yield return (property.Key, operation);
            }
        }
    }
}

internal static class OpenApiMethods
{
    private static readonly HashSet<string> Methods = new(StringComparer.OrdinalIgnoreCase)
    {
        "get",
        "put",
        "post",
        "delete",
        "options",
        "head",
        "patch",
        "trace",
        "query",
    };

    public static bool IsMethod(string key) => Methods.Contains(key);
}
