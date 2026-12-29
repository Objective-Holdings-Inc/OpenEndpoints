// Copyright (c) 2026 Objective Holdings Inc.
// SPDX-License-Identifier: LicenseRef-Objective-Holdings-SAL-1.0
// Source-available, not open source. Use is subject to LICENSE.md in the repository root.
using System.Buffers;
using System.Globalization;
using System.Text;
using System.Text.Encodings.Web;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Threading;
using OpenEndpoints.Merge.Diagnostics;

namespace OpenEndpoints.Merge.Json;

internal enum JsonTreeValidationError
{
    None,
    NestingTooDeep,
    NonScalarValue,
    PrototypePollutionKey,
}

internal static class JsonTree
{
    private static readonly Type JsonElementValueType = GetJsonElementValueType();

    private static Type GetJsonElementValueType()
    {
        using var doc = JsonDocument.Parse("0");
        return JsonValue.Create(doc.RootElement)!.GetType();
    }

    /// <summary>
    /// Extracts the underlying <see cref="JsonElement"/> only when <paramref name="value"/> is a
    /// native <c>JsonValueOfElement</c> (not a custom-converter or boxed wrapper).
    /// </summary>
    internal static bool TryGetElement(JsonValue value, out JsonElement element)
    {
        if (value.GetType() == JsonElementValueType)
        {
            return value.TryGetValue(out element);
        }

        element = default;
        return false;
    }

    /// <summary>
    /// Iteratively deep-clones <paramref name="node"/> while stripping any custom
    /// <c>JsonTypeInfo&lt;T&gt;</c> / <c>JsonConverter&lt;T&gt;</c> attached to scalar
    /// <see cref="JsonValue"/> leaves so <c>DeepCloneCore</c> never invokes untrusted converters.
    /// </summary>
    public static JsonNode? Clone(JsonNode? node)
    {
        if (node is null)
        {
            return null;
        }

        if (node is JsonValue rootValue)
        {
            return CloneLeaf(rootValue);
        }

        var root = node is JsonObject ? (JsonNode)new JsonObject() : new JsonArray();
        var stack = new Stack<(JsonNode Source, JsonNode Target)>();
        stack.Push((node, root));
        while (stack.Count > 0)
        {
            var (source, target) = stack.Pop();
            if (source is JsonObject srcObj && target is JsonObject dstObj)
            {
                foreach (var property in srcObj)
                {
                    if (property.Value is null)
                    {
                        dstObj[property.Key] = null;
                    }
                    else if (property.Value is JsonValue leaf)
                    {
                        dstObj[property.Key] = CloneLeaf(leaf);
                    }
                    else if (property.Value is JsonObject childObj)
                    {
                        var clonedChild = new JsonObject();
                        dstObj[property.Key] = clonedChild;
                        stack.Push((childObj, clonedChild));
                    }
                    else if (property.Value is JsonArray childArr)
                    {
                        var clonedChild = new JsonArray();
                        dstObj[property.Key] = clonedChild;
                        stack.Push((childArr, clonedChild));
                    }
                }
            }
            else if (source is JsonArray srcArr && target is JsonArray dstArr)
            {
                foreach (var item in srcArr)
                {
                    if (item is null)
                    {
                        dstArr.Add((JsonNode?)null);
                    }
                    else if (item is JsonValue leaf)
                    {
                        dstArr.Add((JsonNode?)CloneLeaf(leaf));
                    }
                    else if (item is JsonObject childObj)
                    {
                        var clonedChild = new JsonObject();
                        dstArr.Add((JsonNode)clonedChild);
                        stack.Push((childObj, clonedChild));
                    }
                    else if (item is JsonArray childArr)
                    {
                        var clonedChild = new JsonArray();
                        dstArr.Add((JsonNode)clonedChild);
                        stack.Push((childArr, clonedChild));
                    }
                }
            }
        }

        return root;
    }

    private static JsonValue? CloneLeaf(JsonValue value)
    {
        if (TryGetElement(value, out var element))
        {
            return JsonValue.Create(element.Clone());
        }

        if (value.TryGetValue<object>(out var raw))
        {
            switch (raw)
            {
                case bool b:
                    return JsonValue.Create(b);
                case string s:
                    return JsonValue.Create(s);
                case byte v:
                    return JsonValue.Create(v);
                case sbyte v:
                    return JsonValue.Create(v);
                case short v:
                    return JsonValue.Create(v);
                case ushort v:
                    return JsonValue.Create(v);
                case int v:
                    return JsonValue.Create(v);
                case uint v:
                    return JsonValue.Create(v);
                case long v:
                    return JsonValue.Create(v);
                case ulong v:
                    return JsonValue.Create(v);
                case decimal v:
                    return JsonValue.Create(v);
                case float v when float.IsFinite(v):
                    return JsonValue.Create(v);
                case double v when double.IsFinite(v):
                    return JsonValue.Create(v);
                case Half v when Half.IsFinite(v):
                    return ParseScalarElement(v.ToString(CultureInfo.InvariantCulture));
                case Int128 v:
                    return ParseScalarElement(v.ToString(CultureInfo.InvariantCulture));
                case UInt128 v:
                    return ParseScalarElement(v.ToString(CultureInfo.InvariantCulture));
                case char c:
                    return JsonValue.Create(c);
                case DateTime dt:
                    return JsonValue.Create(dt);
                case DateTimeOffset dto:
                    return JsonValue.Create(dto);
                case Guid g:
                    return JsonValue.Create(g);
                case DateOnly d:
                    return JsonValue.Create(d.ToString("O", CultureInfo.InvariantCulture));
                case TimeOnly t:
                    return JsonValue.Create(t.ToString("O", CultureInfo.InvariantCulture));
                case TimeSpan ts:
                    return JsonValue.Create(ts.ToString("c", CultureInfo.InvariantCulture));
                case Uri u when u.GetType() == typeof(Uri):
                    return JsonValue.Create(u.OriginalString);
            }
        }

        throw new InvalidOperationException(
            "Unvalidated or non-scalar JsonValue cannot be cloned."
        );
    }

    private static JsonValue ParseScalarElement(string rawJson)
    {
        using var doc = JsonDocument.Parse(rawJson);
        return JsonValue.Create(doc.RootElement.Clone())!;
    }

    /// <summary>
    /// Returns <see langword="true"/> only for JSON scalar values (<see cref="JsonElement"/> with
    /// scalar <see cref="JsonValueKind"/>, or known CLR scalar primitives and exact
    /// <see cref="Uri"/>). Rejects composite or <see cref="JsonValueKind.Undefined"/> elements,
    /// non-finite IEEE floats (unless <paramref name="allowNonFiniteNumbers"/> is set), unsealed
    /// <see cref="Uri"/> subclasses, and non-scalar <c>JsonValueCustomized&lt;T&gt;</c> wrappers in
    /// O(1) without triggering serialization.
    /// </summary>
    internal static bool IsScalarJsonValue(JsonValue value, bool allowNonFiniteNumbers = false)
    {
        if (TryGetElement(value, out var element))
        {
            return element.ValueKind
                is JsonValueKind.String
                    or JsonValueKind.Number
                    or JsonValueKind.True
                    or JsonValueKind.False
                    or JsonValueKind.Null;
        }

        return value.TryGetValue<object>(out var raw)
            && raw switch
            {
                float f => allowNonFiniteNumbers || float.IsFinite(f),
                double d => allowNonFiniteNumbers || double.IsFinite(d),
                Half h => allowNonFiniteNumbers || Half.IsFinite(h),
                Uri u => u.GetType() == typeof(Uri),
                bool
                or byte
                or sbyte
                or short
                or ushort
                or int
                or uint
                or long
                or ulong
                or Int128
                or UInt128
                or decimal
                or char
                or string
                or DateTime
                or DateTimeOffset
                or DateOnly
                or TimeOnly
                or TimeSpan
                or Guid => true,
                _ => false,
            };
    }

    /// <summary>
    /// Writes a non-<see cref="JsonElement"/> CLR scalar directly to <paramref name="writer"/>
    /// without invoking custom <c>JsonConverter&lt;T&gt;.Write</c> through <c>JsonNode.WriteTo</c>.
    /// Mirrors the exact <see cref="IsScalarJsonValue"/> allowlist.
    /// </summary>
    internal static bool TryWriteClrScalar(Utf8JsonWriter writer, object value)
    {
        switch (value)
        {
            case bool b:
                writer.WriteBooleanValue(b);
                return true;
            case string s:
                writer.WriteStringValue(s);
                return true;
            case byte v:
                writer.WriteNumberValue(v);
                return true;
            case sbyte v:
                writer.WriteNumberValue(v);
                return true;
            case short v:
                writer.WriteNumberValue(v);
                return true;
            case ushort v:
                writer.WriteNumberValue(v);
                return true;
            case int v:
                writer.WriteNumberValue(v);
                return true;
            case uint v:
                writer.WriteNumberValue(v);
                return true;
            case long v:
                writer.WriteNumberValue(v);
                return true;
            case ulong v:
                writer.WriteNumberValue(v);
                return true;
            case decimal v:
                writer.WriteNumberValue(v);
                return true;
            case float v when float.IsFinite(v):
                writer.WriteNumberValue(v);
                return true;
            case double v when double.IsFinite(v):
                writer.WriteNumberValue(v);
                return true;
            case Half v when Half.IsFinite(v):
            {
                Span<byte> buf = stackalloc byte[32];
                if (v.TryFormat(buf, out var written, default, CultureInfo.InvariantCulture))
                {
                    writer.WriteRawValue(buf[..written], skipInputValidation: true);
                    return true;
                }

                return false;
            }
            case Int128 v:
            {
                Span<byte> buf = stackalloc byte[48];
                if (v.TryFormat(buf, out var written, default, CultureInfo.InvariantCulture))
                {
                    writer.WriteRawValue(buf[..written], skipInputValidation: true);
                    return true;
                }

                return false;
            }
            case UInt128 v:
            {
                Span<byte> buf = stackalloc byte[48];
                if (v.TryFormat(buf, out var written, default, CultureInfo.InvariantCulture))
                {
                    writer.WriteRawValue(buf[..written], skipInputValidation: true);
                    return true;
                }

                return false;
            }
            case char c:
                writer.WriteStringValue(new ReadOnlySpan<char>(in c));
                return true;
            case DateTime dt:
                writer.WriteStringValue(dt);
                return true;
            case DateTimeOffset dto:
                writer.WriteStringValue(dto);
                return true;
            case Guid g:
                writer.WriteStringValue(g);
                return true;
            case DateOnly d:
            {
                Span<char> buf = stackalloc char[16];
                if (d.TryFormat(buf, out var written, "O", CultureInfo.InvariantCulture))
                {
                    writer.WriteStringValue(buf[..written]);
                    return true;
                }

                return false;
            }
            case TimeOnly t:
            {
                Span<char> buf = stackalloc char[32];
                if (t.TryFormat(buf, out var written, "O", CultureInfo.InvariantCulture))
                {
                    writer.WriteStringValue(buf[..written]);
                    return true;
                }

                return false;
            }
            case TimeSpan ts:
            {
                Span<char> buf = stackalloc char[32];
                if (ts.TryFormat(buf, out var written, "c", CultureInfo.InvariantCulture))
                {
                    writer.WriteStringValue(buf[..written]);
                    return true;
                }

                return false;
            }
            case Uri u when u.GetType() == typeof(Uri):
                writer.WriteStringValue(u.OriginalString);
                return true;
            default:
                return false;
        }
    }

    internal static string DecodeUtf8Prefix(ReadOnlySpan<byte> bytes)
    {
        // Trim any trailing incomplete multi-byte UTF-8 sequence when truncated mid-rune.
        var len = bytes.Length;
        if (len > 0 && (bytes[len - 1] & 0x80) != 0)
        {
            var start = len - 1;
            while (start > 0 && len - start < 4 && (bytes[start] & 0xC0) == 0x80)
            {
                start--;
            }

            var lead = bytes[start];
            var expected =
                (lead & 0xE0) == 0xC0 ? 2
                : (lead & 0xF0) == 0xE0 ? 3
                : (lead & 0xF8) == 0xF0 ? 4
                : 0;
            if (expected == 0 || len - start < expected)
            {
                len = start;
            }
        }

        return Encoding.UTF8.GetString(bytes[..len]);
    }

    internal static readonly CancellationToken BoundedBufferLimitToken = CreateLimitToken();

    private static CancellationToken CreateLimitToken()
    {
        var source = new CancellationTokenSource();
        source.Cancel();
        return source.Token;
    }

    /// <summary>
    /// Fixed-capacity <see cref="IBufferWriter{T}"/> for bounded <see cref="Utf8JsonWriter"/>
    /// serialization, leaving at least 4,096 bytes of headroom beyond <paramref name="maxBytes"/>.
    /// </summary>
    internal sealed class BoundedUtf8Buffer(int maxBytes, bool abortOnAdvanceOverflow = true)
        : IBufferWriter<byte>
    {
        private readonly byte[] _buffer = new byte[Math.Max(maxBytes + 4096, 8192)];
        private int _written;

        public bool Truncated { get; private set; }

        public ReadOnlySpan<byte> WrittenSpan => _buffer.AsSpan(0, Math.Min(_written, maxBytes));

        public void Reset()
        {
            _written = 0;
            Truncated = false;
        }

        public void Advance(int count)
        {
            if (Truncated)
            {
                return;
            }

            _written += count;
            if (_written > maxBytes)
            {
                Truncated = true;
                if (abortOnAdvanceOverflow)
                {
                    throw new OperationCanceledException(BoundedBufferLimitToken);
                }
            }
        }

        public Memory<byte> GetMemory(int sizeHint = 0)
        {
            var spanLen = PrepareSpanLength(sizeHint);
            return _buffer.AsMemory(_written, spanLen);
        }

        public Span<byte> GetSpan(int sizeHint = 0)
        {
            var spanLen = PrepareSpanLength(sizeHint);
            return _buffer.AsSpan(_written, spanLen);
        }

        private int PrepareSpanLength(int sizeHint)
        {
            var needed = Math.Max(sizeHint, 1);
            var remaining = _buffer.Length - _written;
            if (Truncated || needed > remaining)
            {
                Truncated = true;
                throw new OperationCanceledException(BoundedBufferLimitToken);
            }

            var chunk = Math.Max(needed, Math.Min(maxBytes + 1 - _written, remaining));
            return Math.Min(chunk, remaining);
        }
    }

    /// <summary>
    /// Returns <see langword="true"/> when <paramref name="node"/> is a JSON string without
    /// materializing a <see cref="JsonElement"/>-backed string onto the managed heap.
    /// </summary>
    internal static bool IsStringValue(JsonNode? node) =>
        node is JsonValue value
        && (
            TryGetElement(value, out var element)
                ? element.ValueKind == JsonValueKind.String
                : value.TryGetValue<string>(out _)
        );

    /// <summary>
    /// Validates <paramref name="node"/> iteratively against 1-based container nesting depth
    /// (matching <see cref="Utf8JsonReader"/> and <see cref="Utf8JsonWriter"/>: <c>{}</c> is depth
    /// 1, <c>{"a":1}</c> is depth 1, <c>{"a":{}}</c> is depth 2; scalar leaves do not increment
    /// container depth) and rejects non-scalar <see cref="JsonValue"/> leaves before any
    /// <c>DeepClone()</c> or plugin normalization runs.
    /// </summary>
    internal static JsonTreeValidationError ValidateTree(JsonNode? node, int maxDepth)
    {
        if (node is null)
        {
            return JsonTreeValidationError.None;
        }

        var worst = JsonTreeValidationError.None;
        var stack = new Stack<(JsonNode Node, int ContainerDepth)>();
        stack.Push((node, 0));
        while (stack.Count > 0)
        {
            var (current, parentDepth) = stack.Pop();
            switch (current)
            {
                case JsonObject obj:
                    var objDepth = parentDepth + 1;
                    if (objDepth > maxDepth)
                    {
                        if (worst != JsonTreeValidationError.NestingTooDeep)
                        {
                            worst = JsonTreeValidationError.NestingTooDeep;
                        }

                        break;
                    }

                    foreach (var property in obj)
                    {
                        if (StrictJsonParser.IsPrototypePollutionKey(property.Key))
                        {
                            return JsonTreeValidationError.PrototypePollutionKey;
                        }

                        if (property.Value is not null)
                        {
                            stack.Push((property.Value, objDepth));
                        }
                    }

                    break;
                case JsonArray array:
                    var arrayDepth = parentDepth + 1;
                    if (arrayDepth > maxDepth)
                    {
                        if (worst != JsonTreeValidationError.NestingTooDeep)
                        {
                            worst = JsonTreeValidationError.NestingTooDeep;
                        }

                        break;
                    }

                    for (var i = 0; i < array.Count; i++)
                    {
                        if (array[i] is { } item)
                        {
                            stack.Push((item, arrayDepth));
                        }
                    }

                    break;
                case JsonValue value:
                    if (!IsScalarJsonValue(value) && worst == JsonTreeValidationError.None)
                    {
                        worst = JsonTreeValidationError.NonScalarValue;
                    }

                    break;
            }
        }

        return worst;
    }

    internal static long EscapedJsonStringBytes(string text, long cap)
    {
        var bytes = 0L;
        for (var i = 0; i < text.Length; i++)
        {
            var c = text[i];
            bytes +=
                c >= 0x80 ? 6L
                : c is '\b' or '\f' or '\n' or '\r' or '\t' or '\\' ? 2L
                : JavaScriptEncoder.Default.WillEncode(c) ? 6L
                : 1L;
            if (bytes >= cap)
            {
                return cap;
            }
        }

        return bytes;
    }

    internal static MergeDiagnostic? CreateValidationDiagnostic(
        JsonTreeValidationError error,
        int maxDepth,
        string serviceId
    ) =>
        error switch
        {
            JsonTreeValidationError.None => null,
            JsonTreeValidationError.NestingTooDeep => new MergeDiagnostic(
                OemCodes.NestingTooDeep,
                MergeSeverity.Error,
                "/",
                $"Nesting exceeds {maxDepth.ToString(CultureInfo.InvariantCulture)}.",
                DiagnosticText.BoundedSource(serviceId)
            ),
            JsonTreeValidationError.NonScalarValue => new MergeDiagnostic(
                OemCodes.InvalidJson,
                MergeSeverity.Error,
                "/",
                "Document contains a non-scalar JSON value node.",
                DiagnosticText.BoundedSource(serviceId)
            ),
            JsonTreeValidationError.PrototypePollutionKey => new MergeDiagnostic(
                OemCodes.PrototypePollutionKey,
                MergeSeverity.Error,
                "/",
                "Document contains a forbidden prototype-pollution property name.",
                DiagnosticText.BoundedSource(serviceId)
            ),
            _ => null,
        };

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

    public static bool IsReferenceObject(JsonObject obj) =>
        obj.TryGetPropertyValue("$ref", out var refNode) && IsStringValue(refNode);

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
            if (
                property.Key.StartsWith('/', StringComparison.Ordinal)
                && property.Value is JsonObject item
            )
            {
                yield return (property.Key, item);
            }
        }
    }

    internal sealed class PathPointer(PathPointer? parent, string prefix, string? token)
    {
        public PathPointer? Parent { get; } = parent;

        public string Prefix { get; } = prefix;

        public string? Token { get; } = token;

        public string Format(int maxPointerLength = 256) =>
            FormatInternal(
                extraPrefix: null,
                extraToken: null,
                extraSuffix: null,
                maxPointerLength
            );

        public string FormatWith(
            string extraPrefix,
            string? extraToken = null,
            string? extraSuffix = null,
            int maxPointerLength = 256
        ) => FormatInternal(extraPrefix, extraToken, extraSuffix, maxPointerLength);

        private string FormatInternal(
            string? extraPrefix,
            string? extraToken,
            string? extraSuffix,
            int maxPointerLength
        )
        {
            var segments = new Stack<PathPointer>();
            for (var current = this; current is not null; current = current.Parent)
            {
                segments.Push(current);
            }

            var sb = new StringBuilder();
            while (segments.Count > 0)
            {
                var segment = segments.Pop();
                if (!DiagnosticText.TryAppendBounded(sb, segment.Prefix, maxPointerLength))
                {
                    return sb.ToString();
                }

                if (
                    segment.Token is not null
                    && !DiagnosticText.TryAppendBoundedPointerToken(
                        sb,
                        segment.Token,
                        maxPointerLength
                    )
                )
                {
                    return sb.ToString();
                }
            }

            if (
                extraPrefix is not null
                && !DiagnosticText.TryAppendBounded(sb, extraPrefix, maxPointerLength)
            )
            {
                return sb.ToString();
            }

            if (
                extraToken is not null
                && !DiagnosticText.TryAppendBoundedPointerToken(sb, extraToken, maxPointerLength)
            )
            {
                return sb.ToString();
            }

            if (extraSuffix is not null)
            {
                _ = DiagnosticText.TryAppendBounded(sb, extraSuffix, maxPointerLength);
            }

            return sb.ToString();
        }
    }

    internal readonly record struct WalkedPathItem(
        JsonObject PathItem,
        PathPointer Pointer,
        int SecurityBaseDepth,
        string? ComponentMapName,
        string? ComponentKey
    );

    public static IEnumerable<WalkedPathItem> EnumerateAllDocumentPathItems(JsonObject document)
    {
        var seeds = new List<WalkedPathItem>();
        AddPathsAndWebhooksSeeds(document, seeds);
        AddComponentSeeds(document, seeds);
        return EnumerateFromSeeds(seeds);
    }

    public static IEnumerable<WalkedPathItem> EnumeratePathsAndWebhooksTree(JsonObject document)
    {
        var seeds = new List<WalkedPathItem>();
        AddPathsAndWebhooksSeeds(document, seeds);
        return EnumerateFromSeeds(seeds);
    }

    public static IEnumerable<WalkedPathItem> EnumerateComponentPathItemsAndCallbacksTree(
        JsonObject document
    )
    {
        var seeds = new List<WalkedPathItem>();
        AddComponentSeeds(document, seeds);
        return EnumerateFromSeeds(seeds);
    }

    public static IEnumerable<WalkedPathItem> EnumerateSingleComponentTree(
        string mapName,
        string key,
        JsonObject componentClone
    )
    {
        var seeds = new List<WalkedPathItem>();
        if (string.Equals(mapName, "pathItems", StringComparison.Ordinal))
        {
            seeds.Add(
                new WalkedPathItem(
                    componentClone,
                    new PathPointer(null, "/components/pathItems/", key),
                    5,
                    "pathItems",
                    key
                )
            );
        }
        else if (
            string.Equals(mapName, "callbacks", StringComparison.Ordinal)
            && !IsReferenceObject(componentClone)
        )
        {
            var cbPointer = new PathPointer(null, "/components/callbacks/", key);
            foreach (var expr in componentClone)
            {
                if (
                    !expr.Key.StartsWith("x-", StringComparison.Ordinal)
                    && expr.Value is JsonObject exprItem
                )
                {
                    seeds.Add(
                        new WalkedPathItem(
                            exprItem,
                            new PathPointer(cbPointer, "/", expr.Key),
                            6,
                            "callbacks",
                            key
                        )
                    );
                }
            }
        }

        return EnumerateFromSeeds(seeds);
    }

    private static void AddPathsAndWebhooksSeeds(JsonObject document, List<WalkedPathItem> seeds)
    {
        if (GetObject(document, "paths") is { } paths)
        {
            foreach (var property in paths)
            {
                if (
                    property.Key.StartsWith('/', StringComparison.Ordinal)
                    && property.Value is JsonObject item
                )
                {
                    seeds.Add(
                        new WalkedPathItem(
                            item,
                            new PathPointer(null, "/paths/", property.Key),
                            4,
                            null,
                            null
                        )
                    );
                }
            }
        }

        if (GetObject(document, "webhooks") is { } webhooks)
        {
            foreach (var property in webhooks)
            {
                if (property.Value is JsonObject item)
                {
                    seeds.Add(
                        new WalkedPathItem(
                            item,
                            new PathPointer(null, "/webhooks/", property.Key),
                            4,
                            null,
                            null
                        )
                    );
                }
            }
        }
    }

    private static void AddComponentSeeds(JsonObject document, List<WalkedPathItem> seeds)
    {
        if (GetObject(document, "components") is not { } components)
        {
            return;
        }

        if (GetObject(components, "pathItems") is { } pathItems)
        {
            foreach (var property in pathItems)
            {
                if (property.Value is JsonObject item)
                {
                    seeds.Add(
                        new WalkedPathItem(
                            item,
                            new PathPointer(null, "/components/pathItems/", property.Key),
                            5,
                            "pathItems",
                            property.Key
                        )
                    );
                }
            }
        }

        if (GetObject(components, "callbacks") is { } callbacks)
        {
            foreach (var property in callbacks)
            {
                if (property.Value is not JsonObject cbObj || IsReferenceObject(cbObj))
                {
                    continue;
                }

                var cbPointer = new PathPointer(null, "/components/callbacks/", property.Key);
                foreach (var expr in cbObj)
                {
                    if (
                        !expr.Key.StartsWith("x-", StringComparison.Ordinal)
                        && expr.Value is JsonObject exprItem
                    )
                    {
                        seeds.Add(
                            new WalkedPathItem(
                                exprItem,
                                new PathPointer(cbPointer, "/", expr.Key),
                                6,
                                "callbacks",
                                property.Key
                            )
                        );
                    }
                }
            }
        }
    }

    private static IEnumerable<WalkedPathItem> EnumerateFromSeeds(List<WalkedPathItem> seeds)
    {
        if (seeds.Count == 0)
        {
            yield break;
        }

        var stack = new Stack<WalkedPathItem>(seeds.Count);
        for (var i = seeds.Count - 1; i >= 0; i--)
        {
            stack.Push(seeds[i]);
        }

        var nested = (List<WalkedPathItem>?)null;
        while (stack.Count > 0)
        {
            var current = stack.Pop();
            yield return current;

            nested?.Clear();
            foreach (
                var (methodKey, isAdditional, operation, extraDepth) in EnumerateAllOperations(
                    current.PathItem
                )
            )
            {
                if (GetObject(operation, "callbacks") is not { } callbacks)
                {
                    continue;
                }

                var opDepth = current.SecurityBaseDepth + extraDepth;
                var opPointer = isAdditional
                    ? new PathPointer(current.Pointer, "/additionalOperations/", methodKey)
                    : new PathPointer(current.Pointer, "/" + methodKey, null);
                foreach (var cbEntry in callbacks)
                {
                    if (cbEntry.Value is not JsonObject cbObj || IsReferenceObject(cbObj))
                    {
                        continue;
                    }

                    var cbPointer = new PathPointer(opPointer, "/callbacks/", cbEntry.Key);
                    foreach (var exprEntry in cbObj)
                    {
                        if (
                            !exprEntry.Key.StartsWith("x-", StringComparison.Ordinal)
                            && exprEntry.Value is JsonObject exprItem
                        )
                        {
                            nested ??= [];
                            nested.Add(
                                new WalkedPathItem(
                                    exprItem,
                                    new PathPointer(cbPointer, "/", exprEntry.Key),
                                    opDepth + 4,
                                    current.ComponentMapName,
                                    current.ComponentKey
                                )
                            );
                        }
                    }
                }
            }

            if (nested is { Count: > 0 })
            {
                for (var i = nested.Count - 1; i >= 0; i--)
                {
                    stack.Push(nested[i]);
                }
            }
        }
    }

    public static IEnumerable<(
        string MethodKey,
        bool IsAdditional,
        JsonObject Operation,
        int ExtraDepth
    )> EnumerateAllOperations(JsonObject pathItem)
    {
        foreach (var property in pathItem)
        {
            if (OpenApiMethods.IsMethod(property.Key) && property.Value is JsonObject operation)
            {
                yield return (property.Key, false, operation, 0);
            }
        }

        if (GetObject(pathItem, "additionalOperations") is { } additional)
        {
            foreach (var property in additional)
            {
                if (property.Value is JsonObject operation)
                {
                    yield return (property.Key, true, operation, 1);
                }
            }
        }
    }
}

internal static class OpenApiMethods
{
    private static readonly HashSet<string> Methods = new(StringComparer.Ordinal)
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

    private static readonly HashSet<string> MethodsIgnoreCase = new(
        Methods,
        StringComparer.OrdinalIgnoreCase
    );

    public static bool IsMethod(string key) => Methods.Contains(key);

    public static bool IsStandardMethodIgnoreCase(string key) => MethodsIgnoreCase.Contains(key);

    public static bool IsNonLowercaseMethod(string key) =>
        !Methods.Contains(key) && MethodsIgnoreCase.Contains(key);

    public static bool IsValidMethodToken(string key)
    {
        if (key.Length == 0)
        {
            return false;
        }

        foreach (var c in key)
        {
            if (
                !(
                    (c >= 'a' && c <= 'z')
                    || (c >= 'A' && c <= 'Z')
                    || (c >= '0' && c <= '9')
                    || c
                        is '!'
                            or '#'
                            or '$'
                            or '%'
                            or '&'
                            or '\''
                            or '*'
                            or '+'
                            or '-'
                            or '.'
                            or '^'
                            or '_'
                            or '`'
                            or '|'
                            or '~'
                )
            )
            {
                return false;
            }
        }

        return true;
    }
}
