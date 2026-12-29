// Copyright (c) 2026 Objective Holdings Inc.
// SPDX-License-Identifier: LicenseRef-Objective-Holdings-SAL-1.0
// Source-available, not open source. Use is subject to LICENSE.md in the repository root.
using System.Globalization;
using System.Runtime.InteropServices;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using OpenEndpoints.Merge.Catalog;
using OpenEndpoints.Merge.Diagnostics;
using OpenEndpoints.Merge.Json;

namespace OpenEndpoints.Merge.CrossKind;

internal static class EntityLinker
{
    public static IReadOnlyList<EntityLink> Link(
        JsonObject? openApi,
        JsonObject? catalog,
        List<MergeDiagnostic> diagnostics,
        bool assumeAcyclic = false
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
        var shapeCache = new Dictionary<string, (string Shape, bool Malformed, int SubtreeDepth)>(
            StringComparer.Ordinal
        );
        var tooDeepAtRoot = new HashSet<string>(StringComparer.Ordinal);
        var minTooDeepDepth = assumeAcyclic
            ? new Dictionary<string, int>(StringComparer.Ordinal)
            : null;
        var invalidJsonCap = new DiagnosticCap(
            diagnostics,
            OemCodes.InvalidJson,
            "malformed entity schema"
        );
        var invalidCatalogCap = new DiagnosticCap(
            diagnostics,
            OemCodes.InvalidCatalog,
            "invalid catalog type expression"
        );
        var conflictCap = new DiagnosticCap(
            diagnostics,
            OemCodes.EntityShapeConflict,
            "entity shape conflict"
        );
        var isFormat11 = string.Equals(
            JsonTree.GetString(catalog, "format"),
            OpenTransportDocumentKind.FORMAT_11,
            StringComparison.Ordinal
        );
        for (var i = 0; i < types.Count; i++)
        {
            if (types[i] is not JsonObject type)
            {
                continue;
            }

            var simpleName = JsonTree.GetString(type, "name");
            var ns = isFormat11 ? JsonTree.GetString(type, "namespace") : null;
            var name =
                simpleName is null ? null
                : ns is null ? simpleName
                : ns + "." + simpleName;
            if (
                name is null
                || !schemas.TryGetPropertyValue(name, out var schema)
                || schema is null
            )
            {
                continue;
            }

            var openApiShape = OpenApiShape.Of(
                schema,
                schemas,
                shapeCache,
                out var malformed,
                tooDeepAtRoot,
                minTooDeepDepth
            );
            if (malformed)
            {
                if (invalidJsonCap.IsFull)
                {
                    invalidJsonCap.CountOnly();
                }
                else
                {
                    invalidJsonCap.Record(
                        new MergeDiagnostic(
                            OemCodes.InvalidJson,
                            MergeSeverity.Error,
                            new JsonTree.PathPointer(null, "/components/schemas/", name).Format(),
                            $"The OpenAPI schema '{DiagnosticText.Bounded(name)}', which is also a catalog type, has a 'type' or a 'format' that is not a string (or an entry of a 'type' array that is not a string), in itself or in a schema it refers to.",
                            "openapi"
                        )
                    );
                }

                continue;
            }

            var catalogShape = CatalogShape.Of(type, out var invalidType, isFormat11);
            var pointer = "/types/" + i.ToString(CultureInfo.InvariantCulture);
            if (invalidType)
            {
                if (invalidCatalogCap.IsFull)
                {
                    invalidCatalogCap.CountOnly();
                }
                else
                {
                    invalidCatalogCap.Record(
                        new MergeDiagnostic(
                            OemCodes.InvalidCatalog,
                            MergeSeverity.Error,
                            pointer,
                            $"The catalog type '{DiagnosticText.Bounded(name)}' has a member type expression that is malformed, longer than {CatalogShape.MAX_TYPE_EXPRESSION_LENGTH.ToString(CultureInfo.InvariantCulture)} characters, or nests more than {CatalogShape.MAX_PARSE_DEPTH.ToString(CultureInfo.InvariantCulture)} syntactic levels (OT-CAT-022).",
                            "opentransport"
                        )
                    );
                }

                continue;
            }

            if (catalogShape != openApiShape)
            {
                if (conflictCap.IsFull)
                {
                    conflictCap.CountOnly();
                }
                else
                {
                    conflictCap.Record(
                        new MergeDiagnostic(
                            OemCodes.EntityShapeConflict,
                            MergeSeverity.Error,
                            pointer,
                            $"Entity '{DiagnosticText.Bounded(name)}' exists as both an OpenAPI schema and a catalog type with different shape.",
                            "openapi",
                            "opentransport",
                            $"catalog={DiagnosticText.Bounded(catalogShape, 120)}; openapi={DiagnosticText.Bounded(openApiShape, 120)}"
                        )
                    );
                }

                continue;
            }

            links.Add(
                new EntityLink(
                    name,
                    "#/components/schemas/" + JsonPointer.Escape(name),
                    "#" + pointer,
                    DeterministicJson.Hash(schema)
                )
            );
        }

        invalidJsonCap.Close();
        invalidCatalogCap.Close();
        conflictCap.Close();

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
    /// <summary>
    /// The most syntactic levels a catalog type expression may nest (OT-CAT-022, OT-CAT-053): 64
    /// levels that count, a <c>nullable</c> around each of them and around the innermost kind
    /// (64 + 65 + 1 = 130).
    /// </summary>
    internal const int MAX_PARSE_DEPTH = 130;

    /// <summary>Maximum length of a catalog type expression (OT-CAT-052).</summary>
    internal const int MAX_TYPE_EXPRESSION_LENGTH = 4096;

    public static string Of(JsonObject type, out bool tooDeep, bool allowQualifiedNames = false)
    {
        tooDeep = false;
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
        var parts = new List<string>(membersObj.Count);
        foreach (var memberNode in membersObj)
        {
            if (memberNode is not JsonObject member)
            {
                continue;
            }

            var mapped = "unknown";
            if (member.TryGetPropertyValue("type", out var typeNode))
            {
                if (
                    typeNode is JsonValue typeValue
                    && JsonTree.TryGetElement(typeValue, out var typeElement)
                    && typeElement.ValueKind == JsonValueKind.String
                    && JsonMarshal.GetRawUtf8Value(typeElement).Length
                        > MAX_TYPE_EXPRESSION_LENGTH * 6 + 2
                )
                {
                    tooDeep = true;
                    return "too-deep";
                }

                if (
                    typeNode is JsonValue scalarType
                    && scalarType.TryGetValue<string>(out var typeText)
                )
                {
                    mapped = MapCatalogType(typeText, out var memberTooDeep, allowQualifiedNames);
                    if (memberTooDeep)
                    {
                        tooDeep = true;
                        return "too-deep";
                    }
                }
            }

            parts.Add((JsonTree.GetString(member, "name") ?? "") + ":" + mapped);
        }

        parts.Sort(StringComparer.Ordinal);
        return "object|" + string.Join(',', parts);
    }

    internal static string MapCatalogType(
        string? type,
        out bool invalid,
        bool allowQualifiedNames = false
    )
    {
        invalid = false;
        if (type is null)
        {
            return "unknown";
        }

        var span = type.AsSpan();
        if (!IsValidTypeExpression(span, allowQualifiedNames))
        {
            invalid = true;
            return "too-deep";
        }

        // Preserve exact outer-to-inner wrapper order with prefix notation ("array|" for list<>,
        // "null|" for nullable<>) so nullable<list<T>> ("null|array|T") and list<nullable<T>>
        // ("array|null|T") stay distinct and match OpenApiShape.MapNode identically.
        Span<byte> wrappers = stackalloc byte[MAX_PARSE_DEPTH];
        var wrapperCount = 0;
        var current = span;
        while (true)
        {
            if (current.StartsWith("list<", StringComparison.Ordinal) && current[^1] == '>')
            {
                wrappers[wrapperCount++] = 1;
                current = current[5..^1];
            }
            else if (
                current.StartsWith("nullable<", StringComparison.Ordinal)
                && current[^1] == '>'
            )
            {
                wrappers[wrapperCount++] = 2;
                current = current[9..^1];
            }
            else
            {
                break;
            }
        }

        var leaf = current switch
        {
            "uuid" => "uuid",
            "string" => "string",
            "boolean" => "boolean",
            "int32" => "int32",
            "int64" => "int64",
            "datetime" => "date-time",
            "date" => "date",
            "bytes" => "bytes",
            _ => wrapperCount == 0 && current.Length == type.Length ? type : current.ToString(),
        };

        if (wrapperCount == 0)
        {
            return leaf;
        }

        var builder = new StringBuilder((wrapperCount * 6) + leaf.Length);
        for (var i = 0; i < wrapperCount; i++)
        {
            builder.Append(wrappers[i] == 1 ? "array|" : "null|");
        }

        builder.Append(leaf);
        return builder.ToString();
    }

    private static bool IsValidTypeExpression(ReadOnlySpan<char> text, bool allowQualifiedNames)
    {
        if (text.Length is 0 or > MAX_TYPE_EXPRESSION_LENGTH)
        {
            return false;
        }

        Span<bool> unaryFrames = stackalloc bool[MAX_PARSE_DEPTH];
        var depth = 1;
        var expectAtom = true;
        var justClosed = false;
        var afterDot = false;
        var atomHasDot = false;
        var atomStart = -1;
        var atomEnd = -1;
        for (var i = 0; i < text.Length; i++)
        {
            var c = text[i];
            switch (c)
            {
                case '<':
                    if (
                        expectAtom
                        || justClosed
                        || afterDot
                        || (atomHasDot && !char.IsAsciiLetterUpper(text[atomStart]))
                        || ++depth > MAX_PARSE_DEPTH
                    )
                    {
                        return false;
                    }

                    var ctor = text[atomStart..atomEnd];
                    unaryFrames[depth - 1] =
                        ctor.SequenceEqual("list") || ctor.SequenceEqual("nullable");
                    expectAtom = true;
                    justClosed = false;
                    afterDot = false;
                    atomHasDot = false;
                    atomStart = -1;
                    atomEnd = -1;
                    break;
                case ',':
                    if (
                        depth == 1
                        || expectAtom
                        || afterDot
                        || (atomHasDot && !char.IsAsciiLetterUpper(text[atomStart]))
                        || unaryFrames[depth - 1]
                    )
                    {
                        return false;
                    }

                    expectAtom = true;
                    justClosed = false;
                    afterDot = false;
                    atomHasDot = false;
                    atomStart = -1;
                    atomEnd = -1;
                    break;
                case '>':
                    if (
                        depth == 1
                        || expectAtom
                        || afterDot
                        || (atomHasDot && !char.IsAsciiLetterUpper(text[atomStart]))
                    )
                    {
                        return false;
                    }

                    depth--;
                    justClosed = true;
                    afterDot = false;
                    atomHasDot = false;
                    atomStart = -1;
                    atomEnd = -1;
                    break;
                case '.':
                    if (
                        !allowQualifiedNames
                        || expectAtom
                        || justClosed
                        || afterDot
                        || !char.IsAsciiLetterUpper(text[atomStart])
                    )
                    {
                        return false;
                    }

                    afterDot = true;
                    atomHasDot = true;
                    atomEnd = i + 1;
                    break;
                default:
                    if (justClosed || !char.IsAsciiLetterOrDigit(c))
                    {
                        return false;
                    }

                    if (afterDot)
                    {
                        if (!char.IsAsciiLetterUpper(c))
                        {
                            return false;
                        }

                        afterDot = false;
                    }
                    else if (expectAtom)
                    {
                        atomStart = i;
                        expectAtom = false;
                        atomHasDot = false;
                    }

                    atomEnd = i + 1;
                    break;
            }
        }

        return depth == 1
            && !expectAtom
            && !afterDot
            && (!atomHasDot || char.IsAsciiLetterUpper(text[atomStart]));
    }
}

internal static class OpenApiShape
{
    private const int MAX_SCHEMA_DEPTH = 256;

    /// <summary>
    /// The shape of an OpenAPI component schema. <paramref name="malformed"/> is set when a 'type'
    /// or a 'format' that the shape reads, in the schema or in a schema it refers to, is not a
    /// string: no shape of such a schema is compared.
    /// </summary>
    public static string Of(JsonNode schema, JsonObject schemas, out bool malformed) =>
        Of(schema, schemas, cache: null, out malformed);

    public static string Of(
        JsonNode schema,
        JsonObject schemas,
        Dictionary<string, (string Shape, bool Malformed, int SubtreeDepth)>? cache,
        out bool malformed,
        HashSet<string>? tooDeepAtRoot = null,
        Dictionary<string, int>? minTooDeepDepth = null
    )
    {
        var walk = new Walk(cache, tooDeepAtRoot, minTooDeepDepth);
        var shape = Of(schema, schemas, walk, out _);
        malformed = walk.Malformed;
        return shape;
    }

    private sealed class Walk(
        Dictionary<string, (string Shape, bool Malformed, int SubtreeDepth)>? cache,
        HashSet<string>? tooDeepAtRoot,
        Dictionary<string, int>? minTooDeepDepth
    )
    {
        public HashSet<string> Visiting { get; } = new(StringComparer.Ordinal);

        public Dictionary<
            string,
            (string Shape, bool Malformed, int SubtreeDepth)
        >? Cache { get; } = cache;

        public HashSet<string>? TooDeepAtRoot { get; } = tooDeepAtRoot;

        public Dictionary<string, int>? MinTooDeepDepth { get; } = minTooDeepDepth;

        public bool Malformed { get; set; }

        public bool HitCycle { get; set; }

        public bool HitTooDeep { get; set; }
    }

    private static string Of(JsonNode schema, JsonObject schemas, Walk walk, out int subtreeDepth)
    {
        var visiting = walk.Visiting;
        if (visiting.Count > MAX_SCHEMA_DEPTH)
        {
            walk.HitTooDeep = true;
            subtreeDepth = 0;
            return "too-deep";
        }

        if (
            schema is JsonObject obj
            && obj.TryGetPropertyValue("$ref", out var refNode)
            && refNode is JsonValue refValue
            && refValue.TryGetValue<string>(out var refText)
            && TryGetSchemaRefName(refText, out var name)
        )
        {
            if (visiting.Contains(name))
            {
                walk.HitCycle = true;
                subtreeDepth = 0;
                return "cycle";
            }

            if (walk.TooDeepAtRoot is not null && walk.TooDeepAtRoot.Contains(name))
            {
                walk.HitTooDeep = true;
                subtreeDepth = MAX_SCHEMA_DEPTH + 1;
                return "too-deep";
            }

            if (
                walk.MinTooDeepDepth is not null
                && walk.MinTooDeepDepth.TryGetValue(name, out var recordedDepth)
                && visiting.Count >= recordedDepth
            )
            {
                walk.HitTooDeep = true;
                subtreeDepth = MAX_SCHEMA_DEPTH + 1 - recordedDepth;
                return "too-deep";
            }

            if (walk.Cache is not null && walk.Cache.TryGetValue(name, out var cached))
            {
                if (visiting.Count + cached.SubtreeDepth > MAX_SCHEMA_DEPTH)
                {
                    walk.HitTooDeep = true;
                    subtreeDepth = cached.SubtreeDepth;
                    return "too-deep";
                }

                walk.Malformed |= cached.Malformed;
                subtreeDepth = cached.SubtreeDepth;
                return cached.Shape;
            }

            var entryVisitingCount = visiting.Count;
            visiting.Add(name);
            if (schemas.TryGetPropertyValue(name, out var target) && target is not null)
            {
                var savedMalformed = walk.Malformed;
                var savedHitCycle = walk.HitCycle;
                var savedHitTooDeep = walk.HitTooDeep;
                walk.Malformed = false;
                walk.HitCycle = false;
                walk.HitTooDeep = false;
                var inner = Of(target, schemas, walk, out var childDepth);
                var targetMalformed = walk.Malformed;
                var targetHitCycle = walk.HitCycle;
                var targetHitTooDeep = walk.HitTooDeep;
                walk.Malformed = savedMalformed || targetMalformed;
                walk.HitCycle = savedHitCycle || targetHitCycle;
                walk.HitTooDeep = savedHitTooDeep || targetHitTooDeep;
                visiting.Remove(name);

                var targetSubtreeDepth = 1 + childDepth;
                if (walk.Cache is not null && !targetHitCycle && !targetHitTooDeep)
                {
                    walk.Cache[name] = (inner, targetMalformed, targetSubtreeDepth);
                }
                else if (!targetHitCycle && targetHitTooDeep)
                {
                    if (walk.TooDeepAtRoot is not null && entryVisitingCount == 0)
                    {
                        walk.TooDeepAtRoot.Add(name);
                    }

                    if (walk.MinTooDeepDepth is not null)
                    {
                        if (
                            !walk.MinTooDeepDepth.TryGetValue(name, out var prior)
                            || entryVisitingCount < prior
                        )
                        {
                            walk.MinTooDeepDepth[name] = entryVisitingCount;
                        }
                    }
                }

                subtreeDepth = targetSubtreeDepth;
                return inner;
            }

            visiting.Remove(name);
        }

        subtreeDepth = 0;
        if (schema is not JsonObject schemaObj)
        {
            return "unknown";
        }

        // Validate top-level 'type' and 'format' before branching into enum/oneOf/properties so a
        // non-string 'type' or 'format' alongside properties/enum/oneOf is still reported as OEM1004,
        // without materializing multi-MB JsonElement strings on composite branches.
        var hasEnum =
            schemaObj.ContainsKey("enum") && JsonTree.GetArray(schemaObj, "enum") is not null;
        var hasOneOf = schemaObj.ContainsKey("oneOf");
        var properties = JsonTree.GetObject(schemaObj, "properties");
        var isCompositeBranch = hasEnum || hasOneOf || properties is not null;

        var hasArrayType =
            schemaObj.TryGetPropertyValue("type", out var rawType) && rawType is JsonArray;
        var topType = (string?)null;
        if (hasArrayType)
        {
            foreach (var entry in (JsonArray)rawType!)
            {
                if (!JsonTree.IsStringValue(entry))
                {
                    walk.Malformed = true;
                    break;
                }
            }
        }
        else if (isCompositeBranch)
        {
            if (
                schemaObj.TryGetPropertyValue("type", out var typeVal)
                && !JsonTree.IsStringValue(typeVal)
            )
            {
                walk.Malformed = true;
            }
        }
        else
        {
            topType = TypeText(schemaObj, walk);
        }

        var topFormat = (string?)null;
        if (isCompositeBranch)
        {
            if (
                schemaObj.TryGetPropertyValue("format", out var formatVal)
                && !JsonTree.IsStringValue(formatVal)
            )
            {
                walk.Malformed = true;
            }
        }
        else
        {
            topFormat = FormatText(schemaObj, walk);
        }

        if (walk.Malformed)
        {
            return "unknown";
        }

        if (hasEnum && JsonTree.GetArray(schemaObj, "enum") is { } enums)
        {
            var names = enums
                .Select(static e => e is null ? "" : DeterministicJson.CanonicalText(e))
                .OrderBy(static n => n, StringComparer.Ordinal);
            return "enum|" + string.Join(',', names);
        }

        if (hasOneOf)
        {
            return "union";
        }

        if (properties is null)
        {
            if (hasArrayType || topType == "array")
            {
                // a nullable alias (`"type": ["string","null"]`) or top-level array schema
                return MapNode(schemaObj, walk, depth: 0);
            }

            return MapScalar(topType, topFormat);
        }

        var parts = properties
            .Select(p => p.Key + ":" + MapNode(p.Value, walk, depth: 0))
            .OrderBy(static n => n, StringComparer.Ordinal);
        return "object|" + string.Join(',', parts);
    }

    // Longest format matched by MapScalar is "date-time" (9 chars -> at most 9 * 6 + 2 = 56 raw
    // UTF-8 bytes when fully \uXXXX-escaped). Longer JsonElement strings cannot match any known
    // format, so return null without materializing them.
    private const int MAX_KNOWN_FORMAT_RAW_UTF8_BYTES = 56;

    /// <summary>A format member of a schema; avoids materializing overlong JsonElement strings.</summary>
    private static string? FormatText(JsonObject schema, Walk walk)
    {
        if (!schema.TryGetPropertyValue("format", out var node))
        {
            return null;
        }

        if (node is JsonValue value)
        {
            if (JsonTree.TryGetElement(value, out var element))
            {
                if (element.ValueKind != JsonValueKind.String)
                {
                    walk.Malformed = true;
                    return null;
                }

                if (JsonMarshal.GetRawUtf8Value(element).Length > MAX_KNOWN_FORMAT_RAW_UTF8_BYTES)
                {
                    return null;
                }
            }

            if (value.TryGetValue<string>(out var text))
            {
                return text;
            }
        }

        walk.Malformed = true;
        return null;
    }

    private const int MAX_TYPE_NAME_RAW_UTF8_BYTES =
        CatalogShape.MAX_TYPE_EXPRESSION_LENGTH * 6 + 2;
    private const string OVERLONG_TYPE_SENTINEL = "<overlong>";

    /// <summary>A 'type' member of a schema; avoids materializing overlong JsonElement strings.</summary>
    private static string? TypeText(JsonObject schema, Walk walk)
    {
        if (!schema.TryGetPropertyValue("type", out var node))
        {
            return null;
        }

        return ReadTypeString(node, walk, out _);
    }

    private static string? ReadTypeString(JsonNode? node, Walk walk, out bool isOverlong)
    {
        isOverlong = false;
        if (node is JsonValue value)
        {
            if (JsonTree.TryGetElement(value, out var element))
            {
                if (element.ValueKind != JsonValueKind.String)
                {
                    walk.Malformed = true;
                    return null;
                }

                if (JsonMarshal.GetRawUtf8Value(element).Length > MAX_TYPE_NAME_RAW_UTF8_BYTES)
                {
                    isOverlong = true;
                    return OVERLONG_TYPE_SENTINEL;
                }
            }

            if (value.TryGetValue<string>(out var text))
            {
                if (text.Length > CatalogShape.MAX_TYPE_EXPRESSION_LENGTH)
                {
                    isOverlong = true;
                    return OVERLONG_TYPE_SENTINEL;
                }

                return text;
            }
        }

        walk.Malformed = true;
        return null;
    }

    private static string MapNode(JsonNode? node, Walk walk, int depth)
    {
        if (depth > MAX_SCHEMA_DEPTH)
        {
            return "too-deep";
        }

        if (node is not JsonObject obj)
        {
            return "unknown";
        }

        if (
            obj.TryGetPropertyValue("$ref", out var refNode)
            && refNode is JsonValue refValue
            && refValue.TryGetValue<string>(out var refText)
            && TryGetSchemaRefName(refText, out var refName)
        )
        {
            return refName;
        }

        var format = FormatText(obj, walk);
        if (obj.TryGetPropertyValue("type", out var typeNode) && typeNode is JsonArray typeArray)
        {
            var types = new HashSet<string>(StringComparer.Ordinal);
            var hasOverlong = false;
            foreach (var entry in typeArray)
            {
                var name = ReadTypeString(entry, walk, out var entryOverlong);
                if (entryOverlong)
                {
                    hasOverlong = true;
                }
                else if (name is not null)
                {
                    types.Add(name);
                }
            }

            var isNullable = types.Remove("null");
            var prefix = isNullable ? "null|" : "";
            if (hasOverlong)
            {
                return prefix + OVERLONG_TYPE_SENTINEL;
            }

            var inner = types.Count == 1 ? types.First() : "unknown";
            if (inner == "array")
            {
                obj.TryGetPropertyValue("items", out var arrayItems);
                return prefix + "array|" + MapNode(arrayItems, walk, depth + 1);
            }

            return prefix + MapScalar(inner, format);
        }

        var type = TypeText(obj, walk);

        if (type == "array")
        {
            obj.TryGetPropertyValue("items", out var items);
            return "array|" + MapNode(items, walk, depth + 1);
        }

        return MapScalar(type, format);
    }

    private static bool TryGetSchemaRefName(string refText, out string name)
    {
        const string PREFIX = "#/components/schemas/";
        if (!refText.StartsWith(PREFIX, StringComparison.Ordinal))
        {
            name = string.Empty;
            return false;
        }

        var token = refText.AsSpan(PREFIX.Length);
        if (token.IsEmpty || token.Contains('/'))
        {
            name = string.Empty;
            return false;
        }

        return JsonPointer.TryUnescape(token, out name);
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
