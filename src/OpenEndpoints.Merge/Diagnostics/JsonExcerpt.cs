// Copyright (c) 2026 Objective Holdings Inc.
// SPDX-License-Identifier: LicenseRef-Objective-Holdings-SAL-1.0
// Source-available, not open source. Use is subject to LICENSE.md in the repository root.
using System.Buffers;
using System.Globalization;
using System.Runtime.InteropServices;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using OpenEndpoints.Merge.Json;

namespace OpenEndpoints.Merge.Diagnostics;

/// <summary>
/// Bounded JSON excerpts, prefix decoding for oversized string elements, and capped refusal
/// collection used when reporting diagnostics for OpenAPI source documents.
/// </summary>
internal static class JsonExcerpt
{
    /// <summary>The refusals listed for one document; the rest are counted in one closing diagnostic.</summary>
    public const int MAX_LISTED = 100;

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

    /// <summary>
    /// The refusals of one document. A hostile input may be refused once per entry (millions of
    /// them), so only the first <see cref="MAX_LISTED"/> are kept and the others are counted in a
    /// closing diagnostic; callers check <see cref="IsFull"/> to skip string formatting past the
    /// cap.
    /// </summary>
    internal sealed class Refusals(
        List<MergeDiagnostic> target,
        string source,
        string code,
        string noun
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
