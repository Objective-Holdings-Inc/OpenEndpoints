// Copyright (c) 2026 Objective Holdings Inc.
// SPDX-License-Identifier: LicenseRef-Objective-Holdings-SAL-1.0
// Source-available, not open source. Use is subject to LICENSE.md in the repository root.
using System.Buffers;
using System.Globalization;
using System.Runtime.InteropServices;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using OpenEndpoints.Merge.Diagnostics;
using OpenEndpoints.Merge.Json;

namespace OpenEndpoints.Merge.Catalog;

/// <summary>
/// The part of the catalog schema (OT-CAT-001, OT-CAT-120, OT-CAT-121) that the merge reads: the
/// closed set of top-level keys, the required keys, unified <c>security.roles</c>, and the JSON
/// type of every container and every text the merge or the cross-kind entity link reads (a member
/// the merge never reads, such as a hub <c>id</c>, is not judged). The merge stops before
/// <c>CatalogMerger</c> when this refuses a catalog, so the merger reads these members without a
/// type test.
/// <c>OpenEndpoints.Merge</c> also runs the shared <c>OpenTransport.Validation</c> validator in
/// <see cref="OpenTransportDocumentKind.Normalize"/> and for catalogs from custom document kinds
/// (DESIGN-LOCK D4, amended 2026-12-29 for OE #30); this pre-check keeps pointer caps and fast
/// structural checks before handing the parsed document to the validator.
/// </summary>
internal static class CatalogSchema
{
    // The keys of a catalog (OT-CAT-001): any other key, at the top level, is refused. A key such
    // as `version` or `serializers` is the precursor dialect, and `x-openendpoints-route` is a
    // route hint, which a catalog never carries: only the merge configuration and the OpenAPI
    // documents may set one.
    private static readonly HashSet<string> Keys = new(StringComparer.Ordinal)
    {
        "$schema",
        "format",
        "info",
        "types",
        "services",
        "closedUses",
    };

    /// <summary>The refusals listed for one catalog; the rest are counted in one closing diagnostic.</summary>
    public const int MAX_LISTED = 100;

    /// <summary>The most UTF-16 code units kept in a formatted diagnostic JSON pointer.</summary>
    public const int MAX_POINTER_LENGTH = 256;

    public static void Check(
        JsonObject document,
        string source,
        List<MergeDiagnostic> diagnostics,
        int maxDepth = 256
    )
    {
        var refusals = new Refusals(diagnostics, source);
        Walk(document, refusals, Math.Clamp(maxDepth, 1, MergeConfiguration.MAX_NESTING_DEPTH));
        refusals.Close();
    }

    private static void Walk(JsonObject document, Refusals refusals, int maxDepth)
    {
        CheckNumbers(document, refusals, maxDepth);
        foreach (var property in document)
        {
            if (!Keys.Contains(property.Key))
            {
                if (refusals.IsFull)
                {
                    refusals.CountOnly();
                }
                else
                {
                    refusals.Add(
                        new JsonTree.PathPointer(null, "/", property.Key).Format(),
                        $"The key {Shown(property.Key)} is not a key of a catalog (OT-CAT-001)."
                    );
                }
            }
        }

        if (document["info"] is not JsonObject)
        {
            refusals.Add("/info", "'info' must be an object (OT-CAT-001).");
        }

        var isFormat11 = string.Equals(
            JsonTree.GetString(document, "format"),
            OpenTransportDocumentKind.FORMAT_11,
            StringComparison.Ordinal
        );
        if (document["types"] is not JsonArray types)
        {
            refusals.Add("/types", "'types' must be an array (OT-CAT-001).");
        }
        else
        {
            for (var i = 0; i < types.Count; i++)
            {
                var path = refusals.IsFull ? "" : "/types/" + Index(i);
                if (types[i] is not JsonObject type)
                {
                    if (refusals.IsFull)
                    {
                        refusals.CountOnly();
                    }
                    else
                    {
                        refusals.Add(path, "A type entry must be an object.");
                    }
                }
                else
                {
                    if (isFormat11)
                    {
                        RequireString(type, "namespace", path, refusals);
                        if (JsonTree.GetString(type, "namespace") is { } ns)
                        {
                            if (ns.Length > OpenTransportDocumentKind.MAX_NAMESPACE_LENGTH)
                            {
                                if (refusals.IsFull)
                                {
                                    refusals.CountOnly();
                                }
                                else
                                {
                                    refusals.Add(
                                        path + "/namespace",
                                        "'namespace' exceeds 256 characters (OT-CAT-097)."
                                    );
                                }
                            }
                            else if (!OpenTransportDocumentKind.IsNamespace(ns))
                            {
                                if (refusals.IsFull)
                                {
                                    refusals.CountOnly();
                                }
                                else
                                {
                                    refusals.Add(
                                        path + "/namespace",
                                        $"'namespace' {Shown(ns)} does not match the namespace grammar (OT-CAT-097)."
                                    );
                                }
                            }
                        }

                        if (
                            JsonTree.GetString(type, "name") is { } typeName
                            && typeName.Contains('.', StringComparison.Ordinal)
                        )
                        {
                            if (refusals.IsFull)
                            {
                                refusals.CountOnly();
                            }
                            else
                            {
                                refusals.Add(
                                    path + "/name",
                                    $"'name' {Shown(typeName)} must be a simple name with no dot in format 1.1 (OT-CAT-097)."
                                );
                            }
                        }
                    }
                    else if (type.ContainsKey("namespace"))
                    {
                        if (refusals.IsFull)
                        {
                            refusals.CountOnly();
                        }
                        else
                        {
                            refusals.Add(
                                path + "/namespace",
                                "'namespace' is not allowed in catalog format 1.0 (OT-CAT-097)."
                            );
                        }
                    }

                    RequireString(type, "name", path, refusals);
                    RequireString(type, "entry", path, refusals);
                    CheckEntries(type, "members", "name", path, refusals);
                    CheckEntries(type, "cases", "id", path, refusals);
                }
            }
        }

        if (document.TryGetPropertyValue("closedUses", out var closedUses))
        {
            if (
                closedUses is not JsonArray uses
                || uses.Any(static u => !JsonTree.IsStringValue(u))
            )
            {
                refusals.Add(
                    "/closedUses",
                    "'closedUses' must be an array of strings (OT-CAT-001)."
                );
            }
        }

        if (document["services"] is not JsonArray services)
        {
            refusals.Add("/services", "'services' must be an array (OT-CAT-001).");
            return;
        }

        for (var i = 0; i < services.Count; i++)
        {
            CheckService(
                services[i],
                refusals.IsFull ? "" : "/services/" + Index(i),
                isFormat11,
                refusals
            );
        }
    }

    /// <summary>
    /// The JSON text of a string value, sliced before JSON encoding so a megabyte string is never
    /// serialized whole, then cut to 64 UTF-16 code units without splitting a surrogate pair.
    /// </summary>
    public static string Shown(string text) => ShownCore(text, alreadyTruncated: false);

    private static string ShownCore(string text, bool alreadyTruncated)
    {
        var slice = SliceText(text, 65, out var truncated);
        var encoded = JsonValue.Create(slice)!.ToJsonString();
        return TruncateShown(encoded, alreadyTruncated || truncated);
    }

    /// <summary>
    /// The JSON text of a value from a source document, which escapes every control and non-ASCII
    /// character, cut to 64 characters without recursing or serializing arbitrarily large subtrees.
    /// </summary>
    public static string Shown(JsonNode? node)
    {
        if (node is null)
        {
            return "null";
        }

        if (node is JsonValue value)
        {
            if (TryReadLongJsonElementStringPrefix(value, 65, out var longPrefix, out var longCut))
            {
                return ShownCore(longPrefix, longCut);
            }

            if (value.TryGetValue<string>(out var text))
            {
                return Shown(text);
            }
        }

        const int MAX_PREFIX_BYTES = 256;
        const int MAX_SHOWN_DEPTH = 65;
        const int MAX_SHOWN_CHILDREN = 65;

        var buffer = new JsonTree.BoundedUtf8Buffer(MAX_PREFIX_BYTES, abortOnAdvanceOverflow: true);
        var stoppedEarly = false;
        try
        {
            using var writer = new Utf8JsonWriter(buffer, new JsonWriterOptions { MaxDepth = 128 });
            var stack = new Stack<(byte Kind, string? Key, JsonNode? Node)>();
            stack.Push((0, null, node));
            var containerDepth = 0;
            while (stack.Count > 0)
            {
                if (writer.BytesPending + writer.BytesCommitted > MAX_PREFIX_BYTES)
                {
                    stoppedEarly = true;
                    break;
                }

                var (kind, key, current) = stack.Pop();
                if (kind == 1)
                {
                    writer.WriteEndObject();
                    containerDepth--;
                    continue;
                }

                if (kind == 2)
                {
                    writer.WriteEndArray();
                    containerDepth--;
                    continue;
                }

                if (key is not null)
                {
                    var keySlice = SliceText(key, 65, out var keyCut);
                    if (keyCut)
                    {
                        stoppedEarly = true;
                    }

                    writer.WritePropertyName(keySlice);
                }

                switch (current)
                {
                    case null:
                        writer.WriteNullValue();
                        break;
                    case JsonObject obj:
                        if (containerDepth >= MAX_SHOWN_DEPTH)
                        {
                            stoppedEarly = true;
                            stack.Clear();
                            break;
                        }

                        writer.WriteStartObject();
                        containerDepth++;
                        stack.Push((1, null, null));
                        var entries = new List<KeyValuePair<string, JsonNode?>>(
                            Math.Min(obj.Count, MAX_SHOWN_CHILDREN)
                        );
                        foreach (var prop in obj)
                        {
                            if (entries.Count >= MAX_SHOWN_CHILDREN)
                            {
                                stoppedEarly = true;
                                break;
                            }

                            entries.Add(prop);
                        }

                        for (var i = entries.Count - 1; i >= 0; i--)
                        {
                            stack.Push((0, entries[i].Key, entries[i].Value));
                        }

                        break;
                    case JsonArray array:
                        if (containerDepth >= MAX_SHOWN_DEPTH)
                        {
                            stoppedEarly = true;
                            stack.Clear();
                            break;
                        }

                        writer.WriteStartArray();
                        containerDepth++;
                        stack.Push((2, null, null));
                        var limit = Math.Min(array.Count, MAX_SHOWN_CHILDREN);
                        if (array.Count > MAX_SHOWN_CHILDREN)
                        {
                            stoppedEarly = true;
                        }

                        for (var i = limit - 1; i >= 0; i--)
                        {
                            stack.Push((0, null, array[i]));
                        }

                        break;
                    case JsonValue longLeaf
                        when TryReadLongJsonElementStringPrefix(
                            longLeaf,
                            65,
                            out var longLeafPrefix,
                            out var longLeafCut
                        ):
                        if (longLeafCut)
                        {
                            stoppedEarly = true;
                        }

                        writer.WriteStringValue(longLeafPrefix);
                        break;
                    case JsonValue leaf when leaf.TryGetValue<string>(out var leafText):
                        var leafSlice = SliceText(leafText, 65, out var leafCut);
                        if (leafCut)
                        {
                            stoppedEarly = true;
                        }

                        writer.WriteStringValue(leafSlice);
                        break;
                    case JsonValue uriLeaf
                        when uriLeaf.TryGetValue<Uri>(out var uri) && uri.GetType() == typeof(Uri):
                        var uriSlice = SliceText(uri.OriginalString, 65, out var uriCut);
                        if (uriCut)
                        {
                            stoppedEarly = true;
                        }

                        writer.WriteStringValue(uriSlice);
                        break;
                    case JsonValue numLeaf when IsNonFiniteNumber(numLeaf):
                        writer.WriteStringValue("<non-finite>");
                        break;
                    case JsonValue customLeaf when !JsonTree.IsScalarJsonValue(customLeaf):
                        return "<value>";
                    case JsonValue scalarLeaf:
                        if (JsonTree.TryGetElement(scalarLeaf, out var scalarElement))
                        {
                            scalarElement.WriteTo(writer);
                        }
                        else if (
                            !scalarLeaf.TryGetValue<object>(out var rawScalar)
                            || !JsonTree.TryWriteClrScalar(writer, rawScalar)
                        )
                        {
                            return "<value>";
                        }

                        break;
                    default:
                        return "<value>";
                }
            }

            writer.Flush();
        }
        catch (OperationCanceledException ex)
            when (ex.CancellationToken == JsonTree.BoundedBufferLimitToken)
        {
            stoppedEarly = true;
        }

        var decoded = JsonTree.DecodeUtf8Prefix(buffer.WrittenSpan);
        return TruncateShown(decoded, stoppedEarly || buffer.Truncated);
    }

    internal static bool TryReadLongJsonElementStringPrefix(
        JsonValue value,
        int maxChars,
        out string prefix,
        out bool truncated
    )
    {
        if (
            JsonTree.TryGetElement(value, out var element)
            && element.ValueKind == JsonValueKind.String
        )
        {
            var raw = JsonMarshal.GetRawUtf8Value(element);
            if (raw.Length > 4096)
            {
                prefix = DecodeJsonStringPrefix(raw, maxChars, out truncated);
                return true;
            }
        }

        prefix = string.Empty;
        truncated = false;
        return false;
    }

    private static string DecodeJsonStringPrefix(
        ReadOnlySpan<byte> rawQuotedUtf8,
        int maxChars,
        out bool truncated
    )
    {
        var inner =
            rawQuotedUtf8.Length >= 2
            && rawQuotedUtf8[0] == (byte)'"'
            && rawQuotedUtf8[^1] == (byte)'"'
                ? rawQuotedUtf8[1..^1]
                : rawQuotedUtf8;
        var builder = new StringBuilder(Math.Min(maxChars, 65));
        Span<char> chars = stackalloc char[2];
        truncated = false;
        var i = 0;
        while (i < inner.Length)
        {
            var b = inner[i];
            if (b == (byte)'\\' && i + 1 < inner.Length)
            {
                var esc = inner[i + 1];
                if (
                    esc == (byte)'u'
                    && i + 6 <= inner.Length
                    && TryParseHex4(inner.Slice(i + 2, 4), out var codeUnit)
                )
                {
                    if (
                        char.IsHighSurrogate(codeUnit)
                        && i + 12 <= inner.Length
                        && inner[i + 6] == (byte)'\\'
                        && inner[i + 7] == (byte)'u'
                        && TryParseHex4(inner.Slice(i + 8, 4), out var low)
                        && char.IsLowSurrogate(low)
                    )
                    {
                        if (builder.Length + 2 > maxChars)
                        {
                            truncated = true;
                            break;
                        }

                        builder.Append(codeUnit);
                        builder.Append(low);
                        i += 12;
                        continue;
                    }

                    if (builder.Length + 1 > maxChars)
                    {
                        truncated = true;
                        break;
                    }

                    builder.Append(codeUnit);
                    i += 6;
                    continue;
                }

                var unescaped = esc switch
                {
                    (byte)'"' => '"',
                    (byte)'\\' => '\\',
                    (byte)'/' => '/',
                    (byte)'b' => '\b',
                    (byte)'f' => '\f',
                    (byte)'n' => '\n',
                    (byte)'r' => '\r',
                    (byte)'t' => '\t',
                    _ => (char)esc,
                };
                if (builder.Length + 1 > maxChars)
                {
                    truncated = true;
                    break;
                }

                builder.Append(unescaped);
                i += 2;
                continue;
            }

            if (b < 0x80)
            {
                if (builder.Length + 1 > maxChars)
                {
                    truncated = true;
                    break;
                }

                builder.Append((char)b);
                i++;
                continue;
            }

            var status = Rune.DecodeFromUtf8(inner[i..], out var rune, out var bytesConsumed);
            if (status != OperationStatus.Done || bytesConsumed <= 0)
            {
                rune = Rune.ReplacementChar;
                bytesConsumed = 1;
            }

            var utf16Len = rune.Utf16SequenceLength;
            if (builder.Length + utf16Len > maxChars)
            {
                truncated = true;
                break;
            }

            rune.EncodeToUtf16(chars);
            builder.Append(chars[..utf16Len]);
            i += bytesConsumed;
        }

        return builder.ToString();
    }

    private static bool TryParseHex4(ReadOnlySpan<byte> hex, out char result)
    {
        var value = 0;
        for (var i = 0; i < 4; i++)
        {
            var b = hex[i];
            var digit = b switch
            {
                >= (byte)'0' and <= (byte)'9' => b - '0',
                >= (byte)'a' and <= (byte)'f' => b - 'a' + 10,
                >= (byte)'A' and <= (byte)'F' => b - 'A' + 10,
                _ => -1,
            };
            if (digit < 0)
            {
                result = default;
                return false;
            }

            value = (value << 4) | digit;
        }

        result = (char)value;
        return true;
    }

    private static string SliceText(string text, int maxChars, out bool truncated)
    {
        if (text.Length <= maxChars)
        {
            truncated = false;
            return text;
        }

        var cut = char.IsHighSurrogate(text[maxChars - 1]) ? maxChars - 1 : maxChars;
        truncated = true;
        return text[..cut];
    }

    private static string TruncateShown(string text, bool alreadyTruncated)
    {
        if (text.Length <= 64)
        {
            return alreadyTruncated ? text + "..." : text;
        }

        var cut = char.IsHighSurrogate(text[63]) ? 63 : 64;
        return text[..cut] + "...";
    }

    public static string Index(int index) => index.ToString(CultureInfo.InvariantCulture);

    private static void CheckService(
        JsonNode? node,
        string path,
        bool isFormat11,
        Refusals refusals
    )
    {
        if (node is not JsonObject service)
        {
            if (refusals.IsFull)
            {
                refusals.CountOnly();
            }
            else
            {
                refusals.Add(path, "A service entry must be an object.");
            }

            return;
        }

        // The id and the mount are read by the kind and by the merger: a string, whose grammar the
        // kind judges (OEM1109, OEM1118).
        RequireString(service, "id", path, refusals);
        OptionalString(service, "mount", path, refusals);
        OptionalString(service, "pattern", path, refusals);
        LimitPattern(service, path, refusals);
        CheckSecurity(service, path, refusals, allowNullRoles: false);
        CheckOperations(service, path, isFormat11, refusals);
        if (service["hubs"] is not JsonArray hubs)
        {
            if (refusals.IsFull)
            {
                refusals.CountOnly();
            }
            else
            {
                refusals.Add(path + "/hubs", "'hubs' must be an array (OT-CAT-001).");
            }

            return;
        }

        for (var i = 0; i < hubs.Count; i++)
        {
            var hubPath = refusals.IsFull ? "" : path + "/hubs/" + Index(i);
            if (hubs[i] is not JsonObject hub)
            {
                if (refusals.IsFull)
                {
                    refusals.CountOnly();
                }
                else
                {
                    refusals.Add(hubPath, "A hub entry must be an object.");
                }

                continue;
            }

            RequireString(hub, "pattern", hubPath, refusals);
            LimitPattern(hub, hubPath, refusals);
            CheckSecurity(hub, hubPath, refusals, allowNullRoles: false);
            CheckOperations(hub, hubPath, isFormat11, refusals);
        }
    }

    private static void CheckOperations(
        JsonObject owner,
        string path,
        bool isFormat11,
        Refusals refusals
    )
    {
        if (owner["operations"] is not JsonArray operations)
        {
            if (refusals.IsFull)
            {
                refusals.CountOnly();
            }
            else
            {
                refusals.Add(path + "/operations", "'operations' must be an array (OT-CAT-001).");
            }

            return;
        }

        for (var i = 0; i < operations.Count; i++)
        {
            var operationPath = refusals.IsFull ? "" : path + "/operations/" + Index(i);
            if (operations[i] is not JsonObject operation)
            {
                if (refusals.IsFull)
                {
                    refusals.CountOnly();
                }
                else
                {
                    refusals.Add(operationPath, "An operation entry must be an object.");
                }

                continue;
            }

            RequireString(operation, "name", operationPath, refusals);
            RequireString(operation, "pattern", operationPath, refusals);
            LimitPattern(operation, operationPath, refusals);
            CheckSecurity(operation, operationPath, refusals, allowNullRoles: true);
            CatalogFileRules.Check(operation, operationPath, isFormat11, refusals);
        }
    }

    /// <summary>
    /// OT-CAT-120 and OT-CAT-121: <c>security</c> is <c>{ "roles": ... }</c>. On an operation,
    /// <c>roles</c> may be <c>null</c> (anonymous), <c>[]</c> (deny-all) or <c>[r…]</c> (any-of).
    /// On a service or hub, <c>null</c> is refused. A legacy <c>anonymous</c> key is not a member
    /// of <c>security</c>.
    /// </summary>
    private static void CheckSecurity(
        JsonObject owner,
        string path,
        Refusals refusals,
        bool allowNullRoles
    )
    {
        if (!owner.TryGetPropertyValue("security", out var node))
        {
            return;
        }

        if (node is not JsonObject security)
        {
            if (refusals.IsFull)
            {
                refusals.CountOnly();
            }
            else
            {
                refusals.Add(path + "/security", "'security' must be an object (OT-CAT-120).");
            }

            return;
        }

        var hasRoles = false;
        foreach (var property in security)
        {
            if (string.Equals(property.Key, "roles", StringComparison.Ordinal))
            {
                hasRoles = true;
                continue;
            }

            if (refusals.IsFull)
            {
                refusals.CountOnly();
            }
            else
            {
                refusals.Add(
                    new JsonTree.PathPointer(null, path + "/security/", property.Key).Format(),
                    $"The key {Shown(property.Key)} is not a key of security (OT-CAT-120)."
                );
            }
        }

        if (!hasRoles)
        {
            if (refusals.IsFull)
            {
                refusals.CountOnly();
            }
            else
            {
                refusals.Add(path + "/security", "'security' must have 'roles' (OT-CAT-121).");
            }

            return;
        }

        var roles = security["roles"];
        if (roles is null)
        {
            if (!allowNullRoles)
            {
                if (refusals.IsFull)
                {
                    refusals.CountOnly();
                }
                else
                {
                    refusals.Add(
                        path + "/security/roles",
                        "'roles' must be an array (OT-CAT-121); null is allowed only on an operation."
                    );
                }
            }

            return;
        }

        if (roles is not JsonArray array || array.Any(static item => !JsonTree.IsStringValue(item)))
        {
            if (refusals.IsFull)
            {
                refusals.CountOnly();
            }
            else
            {
                refusals.Add(
                    path + "/security/roles",
                    allowNullRoles
                        ? "'roles' must be an array of strings, or null (OT-CAT-121)."
                        : "'roles' must be an array of strings (OT-CAT-121)."
                );
            }
        }
    }

    private static void RequireString(JsonObject owner, string name, string path, Refusals refusals)
    {
        if (!IsString(owner, name))
        {
            if (refusals.IsFull)
            {
                refusals.CountOnly();
            }
            else
            {
                refusals.Add(path + "/" + name, $"'{name}' must be a string (OT-CAT-001).");
            }
        }
    }

    /// <summary>An optional array of objects that each have a string member the merge reads.</summary>
    private static void CheckEntries(
        JsonObject owner,
        string array,
        string member,
        string path,
        Refusals refusals
    )
    {
        if (!owner.TryGetPropertyValue(array, out var node))
        {
            return;
        }

        if (node is not JsonArray entries)
        {
            if (refusals.IsFull)
            {
                refusals.CountOnly();
            }
            else
            {
                refusals.Add(path + "/" + array, $"'{array}' must be an array (OT-CAT-001).");
            }

            return;
        }

        for (var i = 0; i < entries.Count; i++)
        {
            var entryPath = refusals.IsFull ? "" : path + "/" + array + "/" + Index(i);
            if (entries[i] is not JsonObject entry)
            {
                if (refusals.IsFull)
                {
                    refusals.CountOnly();
                }
                else
                {
                    refusals.Add(entryPath, "An entry must be an object.");
                }

                continue;
            }

            RequireString(entry, member, entryPath, refusals);
            if (array == "members")
            {
                OptionalString(entry, "type", entryPath, refusals);
            }
        }
    }

    private static void OptionalString(
        JsonObject owner,
        string name,
        string path,
        Refusals refusals
    )
    {
        if (owner.ContainsKey(name))
        {
            RequireString(owner, name, path, refusals);
        }
    }

    /// <summary>The most characters of the text of a number (OT-CAT-001).</summary>
    public const int MAX_NUMBER_LENGTH = 40;

    /// <summary>
    /// OT-CAT-001: a number of a catalog is an integer in canonical text (<c>-?(0|[1-9][0-9]*)</c>,
    /// no <c>-0</c>, no fraction or exponent) of at most 40 characters, so two fragments that spell
    /// one number differently never pass as equal in a merge (OT-CAT-090). Walks iteratively with a
    /// depth guard and skips pointer construction once <see cref="Refusals.IsFull"/> is true.
    /// </summary>
    private static void CheckNumbers(JsonObject document, Refusals refusals, int maxDepth)
    {
        var path = new List<(string? Key, int Index)>();
        var stack = new Stack<(JsonNode? Node, int PathDepth, string? Key, int Index)>();
        stack.Push((document, 0, null, -1));
        var numberBuffer = (JsonTree.BoundedUtf8Buffer?)null;
        var numberWriter = (Utf8JsonWriter?)null;
        try
        {
            while (stack.Count > 0)
            {
                var (node, pathDepth, key, index) = stack.Pop();
                while (path.Count > pathDepth)
                {
                    path.RemoveAt(path.Count - 1);
                }

                if (key is not null || index >= 0)
                {
                    path.Add((key, index));
                }

                switch (node)
                {
                    case JsonObject obj:
                        if (path.Count + 1 > maxDepth)
                        {
                            if (refusals.IsFull)
                            {
                                refusals.CountOnly();
                            }
                            else
                            {
                                refusals.Add(
                                    DiagnosticText.FormatPath(path, MAX_POINTER_LENGTH),
                                    $"Catalog nesting exceeds {maxDepth.ToString(CultureInfo.InvariantCulture)} levels (OT-CAT-001)."
                                );
                            }

                            break;
                        }

                        var entries = obj.ToArray();
                        for (var i = entries.Length - 1; i >= 0; i--)
                        {
                            stack.Push((entries[i].Value, path.Count, entries[i].Key, -1));
                        }

                        break;
                    case JsonArray array:
                        if (path.Count + 1 > maxDepth)
                        {
                            if (refusals.IsFull)
                            {
                                refusals.CountOnly();
                            }
                            else
                            {
                                refusals.Add(
                                    DiagnosticText.FormatPath(path, MAX_POINTER_LENGTH),
                                    $"Catalog nesting exceeds {maxDepth.ToString(CultureInfo.InvariantCulture)} levels (OT-CAT-001)."
                                );
                            }

                            break;
                        }

                        for (var i = array.Count - 1; i >= 0; i--)
                        {
                            stack.Push((array[i], path.Count, null, i));
                        }

                        break;
                    case JsonValue value:
                        if (!JsonTree.IsScalarJsonValue(value, allowNonFiniteNumbers: true))
                        {
                            if (refusals.IsFull)
                            {
                                refusals.CountOnly();
                            }
                            else
                            {
                                refusals.Add(
                                    DiagnosticText.FormatPath(path, MAX_POINTER_LENGTH),
                                    "A catalog value must be a scalar JSON value (OT-CAT-001)."
                                );
                            }

                            break;
                        }

                        if (
                            IsNonFiniteNumber(value)
                            || (
                                IsJsonNumber(value)
                                && !IsCanonicalInteger(value, ref numberBuffer, ref numberWriter)
                            )
                        )
                        {
                            if (refusals.IsFull)
                            {
                                refusals.CountOnly();
                            }
                            else
                            {
                                refusals.Add(
                                    DiagnosticText.FormatPath(path, MAX_POINTER_LENGTH),
                                    "A number must be an integer in canonical text of at most 40 characters (OT-CAT-001)."
                                );
                            }
                        }

                        break;
                }
            }
        }
        finally
        {
            numberWriter?.Dispose();
        }
    }

    private static bool IsNonFiniteNumber(JsonValue value) =>
        !JsonTree.TryGetElement(value, out _)
        && value.TryGetValue<object>(out var raw)
        && raw switch
        {
            double d => !double.IsFinite(d),
            float f => !float.IsFinite(f),
            Half h => !Half.IsFinite(h),
            _ => false,
        };

    private static bool IsJsonNumber(JsonValue value)
    {
        if (JsonTree.TryGetElement(value, out var element))
        {
            return element.ValueKind == JsonValueKind.Number;
        }

        return value.TryGetValue<object>(out var raw)
            && raw
                is byte
                    or sbyte
                    or short
                    or ushort
                    or int
                    or uint
                    or long
                    or ulong
                    or Int128
                    or UInt128
                    or float
                    or double
                    or Half
                    or decimal;
    }

    private static bool IsCanonicalInteger(
        JsonValue value,
        ref JsonTree.BoundedUtf8Buffer? buffer,
        ref Utf8JsonWriter? writer
    )
    {
        buffer ??= new JsonTree.BoundedUtf8Buffer(MAX_NUMBER_LENGTH, abortOnAdvanceOverflow: false);
        buffer.Reset();
        if (writer is null)
        {
            writer = new Utf8JsonWriter(buffer);
        }
        else
        {
            writer.Reset(buffer);
        }

        try
        {
            if (JsonTree.TryGetElement(value, out var element))
            {
                element.WriteTo(writer);
            }
            else if (
                !value.TryGetValue<object>(out var raw) || !JsonTree.TryWriteClrScalar(writer, raw)
            )
            {
                return false;
            }

            writer.Flush();
        }
        catch (OperationCanceledException ex)
            when (ex.CancellationToken == JsonTree.BoundedBufferLimitToken)
        {
            writer.Dispose();
            writer = null;
            buffer.Reset();
            return false;
        }

        if (buffer.Truncated)
        {
            return false;
        }

        return IsCanonicalInteger(buffer.WrittenSpan);
    }

    private static bool IsCanonicalInteger(ReadOnlySpan<byte> text)
    {
        if (text.Length is 0 or > MAX_NUMBER_LENGTH)
        {
            return false;
        }

        if (text.Length == 2 && text[0] == (byte)'-' && text[1] == (byte)'0')
        {
            return false;
        }

        var start = text[0] == (byte)'-' ? 1 : 0;
        if (start == text.Length || (text[start] == (byte)'0' && text.Length > start + 1))
        {
            return false;
        }

        for (var i = start; i < text.Length; i++)
        {
            if (text[i] is < (byte)'0' or > (byte)'9')
            {
                return false;
            }
        }

        return true;
    }

    /// <summary>The most code points of the <c>pattern</c> of a service, a hub or an operation (OT-CAT-071).</summary>
    public const int MAX_PATTERN_CODE_POINTS = 8192;

    /// <summary>
    /// OT-CAT-071: a <c>pattern</c> of more than 8,192 code points (a surrogate pair is one) is refused
    /// at its key before any rule reads it. The limit is on a part, not on the composed path, so the
    /// merge never composes a part of unbounded size.
    /// </summary>
    private static void LimitPattern(JsonObject owner, string path, Refusals refusals)
    {
        if (owner["pattern"] is not JsonValue value)
        {
            return;
        }

        var tooLong =
            JsonTree.TryGetElement(value, out var element)
            && element.ValueKind == JsonValueKind.String
            && JsonMarshal.GetRawUtf8Value(element).Length > MAX_PATTERN_CODE_POINTS * 12 + 2;
        if (
            !tooLong
            && (
                !value.TryGetValue<string>(out var pattern)
                || pattern.Length <= MAX_PATTERN_CODE_POINTS
                || !CodePointsExceed(pattern, MAX_PATTERN_CODE_POINTS)
            )
        )
        {
            return;
        }

        if (refusals.IsFull)
        {
            refusals.CountOnly();
        }
        else
        {
            refusals.Add(
                path + "/pattern",
                "'pattern' has more than 8,192 code points (OT-CAT-071)."
            );
        }
    }

    private static bool CodePointsExceed(string text, int limit)
    {
        var count = 0;
        for (var i = 0; i < text.Length; i++)
        {
            if (!char.IsLowSurrogate(text[i]) || i == 0 || !char.IsHighSurrogate(text[i - 1]))
            {
                if (++count > limit)
                {
                    return true;
                }
            }
        }

        return false;
    }

    /// <summary>Whether the member is present and a JSON string.</summary>
    public static bool IsString(JsonObject owner, string name) =>
        owner.TryGetPropertyValue(name, out var node) && JsonTree.IsStringValue(node);

    /// <summary>
    /// The refusals of one catalog or document. A hostile input may be refused once per entry
    /// (millions of them), so only the first <see cref="MAX_LISTED"/> are kept and the others are
    /// counted in a closing diagnostic; callers check <see cref="IsFull"/> to skip string
    /// formatting past the cap.
    /// </summary>
    internal sealed class Refusals(
        List<MergeDiagnostic> target,
        string source,
        string code = OemCodes.InvalidCatalog,
        string noun = "catalog"
    )
    {
        private readonly string _boundedSource = DiagnosticText.BoundedPrintable(source, 256);
        private int _count;

        public bool IsFull => _count >= MAX_LISTED;

        public void Add(string location, string message)
        {
            if (_count < MAX_LISTED)
            {
                target.Add(
                    new MergeDiagnostic(
                        code,
                        MergeSeverity.Error,
                        location,
                        message,
                        _boundedSource
                    )
                );
            }

            _count++;
        }

        public void CountOnly() => _count++;

        public void Close()
        {
            if (_count > MAX_LISTED)
            {
                var extra = _count - MAX_LISTED;
                var plural = extra == 1 ? "refusal" : "refusals";
                var verb = extra == 1 ? "is" : "are";
                target.Add(
                    new MergeDiagnostic(
                        code,
                        MergeSeverity.Error,
                        "/",
                        $"{extra.ToString(CultureInfo.InvariantCulture)} further {plural} of this {noun} {verb} not listed.",
                        _boundedSource
                    )
                );
            }
        }
    }
}
