// Copyright (c) 2026 Objective Holdings Inc.
// SPDX-License-Identifier: LicenseRef-Objective-Holdings-SAL-1.0
// Source-available, not open source. Use is subject to LICENSE.md in the repository root.
using System.Text.Json.Nodes;
using OpenEndpoints.Merge.Diagnostics;
using OpenEndpoints.Merge.Json;

namespace OpenEndpoints.Merge.CrossKind;

internal static class EntityLinker
{
    public static IReadOnlyList<EntityLink> Link(
        JsonObject? openApi,
        JsonObject? catalog,
        List<MergeDiagnostic> diagnostics
    )
    {
        if (openApi is null || catalog is null)
        {
            return [];
        }

        var schemas = JsonTree.GetObject(
            JsonTree.RequireObject(JsonTree.GetObject(openApi, "components")),
            "schemas"
        );
        var types = JsonTree.GetArray(catalog, "types");
        if (schemas is null || types is null)
        {
            return [];
        }

        var links = new List<EntityLink>();
        for (var i = 0; i < types.Count; i++)
        {
            if (types[i] is not JsonObject type)
            {
                continue;
            }

            var name = JsonTree.GetString(type, "name");
            if (
                name is null
                || !schemas.TryGetPropertyValue(name, out var schema)
                || schema is null
            )
            {
                continue;
            }

            var catalogShape = CatalogShape.Of(type);
            var openApiShape = OpenApiShape.Of(schema, schemas);
            var pointer = "/types/" + i.ToString(System.Globalization.CultureInfo.InvariantCulture);
            if (catalogShape != openApiShape)
            {
                diagnostics.Add(
                    new MergeDiagnostic(
                        OemCodes.EntityShapeConflict,
                        MergeSeverity.Error,
                        pointer,
                        $"Entity '{name}' exists as both an OpenAPI schema and a catalog type with different shape.",
                        "openapi",
                        "opentransport",
                        $"catalog={catalogShape}; openapi={openApiShape}"
                    )
                );
                continue;
            }

            links.Add(
                new EntityLink(
                    name,
                    "#/components/schemas/" + name,
                    "#" + pointer,
                    DeterministicJson.Hash(schema)
                )
            );
        }

        links.Sort(static (a, b) => string.CompareOrdinal(a.Name, b.Name));
        return links;
    }

    public static void Stamp(JsonObject? openApi, IReadOnlyList<EntityLink> links)
    {
        if (openApi is null || links.Count == 0)
        {
            return;
        }

        var array = new JsonArray();
        foreach (var link in links)
        {
            JsonTree.Add(
                array,
                new JsonObject
                {
                    ["name"] = link.Name,
                    ["openapi"] = link.OpenApiPointer,
                    ["catalog"] = link.CatalogPointer,
                    ["hash"] = link.Hash,
                }
            );
        }

        openApi["x-openendpoints-entities"] = array;
    }
}

public sealed record EntityLink(
    string Name,
    string OpenApiPointer,
    string CatalogPointer,
    string Hash
);

internal static class CatalogShape
{
    public static string Of(JsonObject type)
    {
        var entry = JsonTree.GetString(type, "entry") ?? "object";
        if (entry == "enum")
        {
            var members = JsonTree.GetArray(type, "members") ?? [];
            var values = members
                .Select(static m => m as JsonObject)
                .Where(static m => m is not null)
                .Select(static m => JsonTree.GetString(m!, "name") ?? "")
                .OrderBy(static n => n, StringComparer.Ordinal);
            return "enum|" + string.Join(',', values);
        }

        if (entry == "union")
        {
            var cases = JsonTree.GetArray(type, "cases") ?? [];
            var ids = cases
                .Select(static c => c as JsonObject)
                .Where(static c => c is not null)
                .Select(static c => JsonTree.GetString(c!, "id") ?? "")
                .OrderBy(static n => n, StringComparer.Ordinal);
            return "union|" + string.Join(',', ids);
        }

        var membersObj = JsonTree.GetArray(type, "members") ?? [];
        var parts = membersObj
            .Select(static m => m as JsonObject)
            .Where(static m => m is not null)
            .Select(static m =>
                (JsonTree.GetString(m!, "name") ?? "")
                + ":"
                + MapCatalogType(JsonTree.GetString(m!, "type"))
            )
            .OrderBy(static n => n, StringComparer.Ordinal);
        return "object|" + string.Join(',', parts);
    }

    internal static string MapCatalogType(string? type) =>
        type switch
        {
            null => "unknown",
            "uuid" => "uuid",
            "string" => "string",
            "boolean" => "boolean",
            "int32" => "int32",
            "int64" => "int64",
            "datetime" => "date-time",
            "date" => "date",
            "bytes" => "bytes",
            _ when type.StartsWith("list<", StringComparison.Ordinal) => "array|"
                + MapCatalogType(Unwrap(type, "list")),
            _ when type.StartsWith("nullable<", StringComparison.Ordinal) => MapCatalogType(
                Unwrap(type, "nullable")
            ) + "|null",
            _ => type,
        };

    private static string Unwrap(string type, string ctor)
    {
        var inner = type[(ctor.Length + 1)..];
        return inner.EndsWith('>', StringComparison.Ordinal) ? inner[..^1] : inner;
    }
}

internal static class OpenApiShape
{
    public static string Of(JsonNode schema, JsonObject schemas) =>
        Of(schema, schemas, new HashSet<string>(StringComparer.Ordinal));

    private static string Of(JsonNode schema, JsonObject schemas, HashSet<string> visiting)
    {
        if (visiting.Count > 256)
        {
            return "too-deep";
        }

        if (
            schema is JsonObject obj
            && obj.TryGetPropertyValue("$ref", out var refNode)
            && refNode is JsonValue refValue
            && refValue.TryGetValue<string>(out var refText)
            && refText.StartsWith("#/components/schemas/", StringComparison.Ordinal)
        )
        {
            var name = refText["#/components/schemas/".Length..];
            if (!visiting.Add(name))
            {
                return "cycle";
            }

            if (schemas.TryGetPropertyValue(name, out var target) && target is not null)
            {
                var inner = Of(target, schemas, visiting);
                visiting.Remove(name);
                return inner;
            }

            visiting.Remove(name);
        }

        if (schema is not JsonObject schemaObj)
        {
            return "unknown";
        }

        if (schemaObj.ContainsKey("enum") && JsonTree.GetArray(schemaObj, "enum") is { } enums)
        {
            var names = enums
                .Select(static e => e?.ToJsonString() ?? "")
                .OrderBy(static n => n, StringComparer.Ordinal);
            return "enum|" + string.Join(',', names);
        }

        if (schemaObj.ContainsKey("oneOf"))
        {
            return "union";
        }

        var properties = JsonTree.GetObject(schemaObj, "properties");
        if (properties is null)
        {
            if (schemaObj["type"] is JsonArray)
            {
                // a nullable alias: `"type": ["string","null"]`
                return MapNode(schemaObj);
            }

            var type = JsonTree.GetString(schemaObj, "type");
            var format = JsonTree.GetString(schemaObj, "format");
            return MapScalar(type, format);
        }

        var parts = properties
            .Select(p => p.Key + ":" + MapNode(p.Value))
            .OrderBy(static n => n, StringComparer.Ordinal);
        return "object|" + string.Join(',', parts);
    }

    private static string MapNode(JsonNode? node)
    {
        if (node is not JsonObject obj)
        {
            return "unknown";
        }

        if (
            obj.TryGetPropertyValue("$ref", out var refNode)
            && refNode is JsonValue refValue
            && refValue.TryGetValue<string>(out var refText)
            && refText.StartsWith("#/components/schemas/", StringComparison.Ordinal)
        )
        {
            return refText["#/components/schemas/".Length..];
        }

        var format = JsonTree.GetString(obj, "format");
        if (obj.TryGetPropertyValue("type", out var typeNode) && typeNode is JsonArray typeArray)
        {
            var types = typeArray
                .Select(static t => t?.GetValue<string>() ?? "")
                .ToHashSet(StringComparer.Ordinal);
            types.Remove("null");
            var inner = types.Count == 1 ? types.First() : "unknown";
            return MapScalar(inner, format) + "|null";
        }

        var type = JsonTree.GetString(obj, "type");

        if (type == "array")
        {
            obj.TryGetPropertyValue("items", out var items);
            return "array|" + MapNode(items);
        }

        return MapScalar(type, format);
    }

    private static string MapScalar(string? type, string? format) =>
        (type, format) switch
        {
            ("string", "uuid") => "uuid",
            ("string", "date-time") => "date-time",
            ("string", "date") => "date",
            ("string", "byte") => "bytes",
            ("string", "binary") => "bytes",
            ("string", _) => "string",
            ("integer", "int64") => "int64",
            ("integer", _) => "int32",
            ("boolean", _) => "boolean",
            ("object", _) => "object",
            _ => type ?? "unknown",
        };
}
