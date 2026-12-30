// Copyright (c) 2026 Objective Holdings Inc.
// SPDX-License-Identifier: LicenseRef-Objective-Holdings-SAL-1.0
// Source-available, not open source. Use is subject to LICENSE.md in the repository root.
using System.Buffers;
using System.Security.Cryptography;
using System.Text;
using System.Text.Encodings.Web;
using System.Text.Json;
using System.Text.Json.Nodes;
using OpenEndpoints.Merge.Diagnostics;

namespace OpenEndpoints.Merge.Json;

internal static class DeterministicJson
{
    private const int MAX_DIFF_SIDE_CHARS = 120;
    private const int MAX_DIFF_PREFIX_BYTES = 512;
    private const int MAX_DIFF_DEPTH = 128;
    private const int MAX_DIFF_CHILDREN = 128;

    private static readonly Comparer<string> ReverseOrdinal = Comparer<string>.Create(
        static (a, b) => string.CompareOrdinal(b, a)
    );

    internal static readonly JsonWriterOptions Indented = new()
    {
        Indented = true,
        IndentCharacter = ' ',
        IndentSize = 2,
        NewLine = "\n",
        Encoder = JavaScriptEncoder.Default,
        SkipValidation = false,
    };

    internal static readonly JsonWriterOptions Compact = new()
    {
        Indented = false,
        Encoder = JavaScriptEncoder.Default,
        SkipValidation = false,
    };

    public static byte[] Write(JsonNode node, bool indented)
    {
        using var stream = new MemoryStream();
        using (var writer = new Utf8JsonWriter(stream, indented ? Indented : Compact))
        {
            WriteCanonical(writer, node);
        }

        stream.WriteByte((byte)'\n');
        return stream.ToArray();
    }

    public static string Hash(JsonNode? node) => Signature(node).Sha256;

    /// <summary>
    /// Computes the canonical UTF-8 byte length and SHA-256 hex digest of <paramref name="node"/>
    /// by streaming through a reusable buffer without materializing the full canonical bytes.
    /// </summary>
    public static (long Length, string Sha256) Signature(JsonNode? node)
    {
        using var hasher = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
        var buffer = new HashingUtf8Buffer(hasher);
        using (var writer = new Utf8JsonWriter(buffer, Compact))
        {
            WriteCanonical(writer, node);
            writer.Flush();
        }

        Span<byte> digest = stackalloc byte[32];
        _ = hasher.GetHashAndReset(digest);
        return (buffer.TotalLength, Convert.ToHexStringLower(digest));
    }

    /// <summary>
    /// Iteratively compares <paramref name="a"/> and <paramref name="b"/> for canonical JSON
    /// equality without materializing full canonical byte buffers for both trees simultaneously.
    /// </summary>
    public static bool StructurallyEqual(JsonNode? a, JsonNode? b)
    {
        var stack = new Stack<(JsonNode? Left, JsonNode? Right)>();
        stack.Push((a, b));
        var bufA = (ArrayBufferWriter<byte>?)null;
        var bufB = (ArrayBufferWriter<byte>?)null;
        var writerA = (Utf8JsonWriter?)null;
        var writerB = (Utf8JsonWriter?)null;
        try
        {
            while (stack.Count > 0)
            {
                var (left, right) = stack.Pop();
                if (ReferenceEquals(left, right))
                {
                    continue;
                }

                if (left is null || right is null)
                {
                    return false;
                }

                if (left is JsonObject leftObj)
                {
                    if (right is not JsonObject rightObj || leftObj.Count != rightObj.Count)
                    {
                        return false;
                    }

                    foreach (var property in leftObj)
                    {
                        if (!rightObj.TryGetPropertyValue(property.Key, out var rightVal))
                        {
                            return false;
                        }

                        stack.Push((property.Value, rightVal));
                    }

                    continue;
                }

                if (left is JsonArray leftArr)
                {
                    if (right is not JsonArray rightArr || leftArr.Count != rightArr.Count)
                    {
                        return false;
                    }

                    for (var i = leftArr.Count - 1; i >= 0; i--)
                    {
                        stack.Push((leftArr[i], rightArr[i]));
                    }

                    continue;
                }

                if (right is JsonObject or JsonArray)
                {
                    return false;
                }

                var leftNonFinite = TryGetNonFiniteKind(left, out var leftKind);
                var rightNonFinite = TryGetNonFiniteKind(right, out var rightKind);
                if (leftNonFinite || rightNonFinite)
                {
                    if (leftNonFinite != rightNonFinite || leftKind != rightKind)
                    {
                        return false;
                    }

                    continue;
                }

                bufA ??= new ArrayBufferWriter<byte>(64);
                bufB ??= new ArrayBufferWriter<byte>(64);
                bufA.ResetWrittenCount();
                bufB.ResetWrittenCount();
                if (writerA is null)
                {
                    writerA = new Utf8JsonWriter(bufA, Compact);
                    writerB = new Utf8JsonWriter(bufB, Compact);
                }
                else
                {
                    writerA.Reset(bufA);
                    writerB!.Reset(bufB);
                }

                WriteLeaf(writerA, left);
                writerA.Flush();
                WriteLeaf(writerB!, right);
                writerB!.Flush();
                if (!bufA.WrittenSpan.SequenceEqual(bufB.WrittenSpan))
                {
                    return false;
                }
            }

            return true;
        }
        finally
        {
            writerA?.Dispose();
            writerB?.Dispose();
        }
    }

    public static byte[] CanonicalBytes(JsonNode? node)
    {
        using var stream = new MemoryStream();
        using (var writer = new Utf8JsonWriter(stream, Compact))
        {
            WriteCanonical(writer, node);
        }

        return stream.ToArray();
    }

    public static string CanonicalText(JsonNode? node) =>
        Encoding.UTF8.GetString(CanonicalBytes(node));

    /// <summary>
    /// Produces a bounded diagnostic diff showing at most <see cref="MAX_DIFF_SIDE_CHARS"/> chars
    /// of each canonical side without serializing arbitrarily large subtrees.
    /// </summary>
    public static string Diff(JsonNode? a, JsonNode? b) =>
        $"A: {CanonicalPrefix(a, MAX_DIFF_SIDE_CHARS)}\nB: {CanonicalPrefix(b, MAX_DIFF_SIDE_CHARS)}";

    /// <summary>
    /// Produces a bounded diagnostic diff reusing an already-computed <paramref name="cachedPrefixA"/>.
    /// </summary>
    public static string Diff(string cachedPrefixA, JsonNode? b) =>
        $"A: {cachedPrefixA}\nB: {CanonicalPrefix(b, MAX_DIFF_SIDE_CHARS)}";

    internal static string CanonicalPrefix(JsonNode? node, int maxChars = MAX_DIFF_SIDE_CHARS)
    {
        var buffer = new JsonTree.BoundedUtf8Buffer(
            MAX_DIFF_PREFIX_BYTES,
            abortOnAdvanceOverflow: true
        );
        var stoppedEarly = false;
        try
        {
            using var writer = new Utf8JsonWriter(buffer, Compact);
            var stack = new Stack<(byte Kind, string? Key, JsonNode? Node)>();
            stack.Push((0, null, node));
            var containerDepth = 0;
            while (stack.Count > 0)
            {
                if (writer.BytesPending + writer.BytesCommitted > MAX_DIFF_PREFIX_BYTES)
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
                    var keySlice = SlicePrefix(key, maxChars + 1, out var keyCut);
                    writer.WritePropertyName(keySlice);
                    if (keyCut)
                    {
                        stoppedEarly = true;
                        stack.Clear();
                        break;
                    }
                }

                switch (current)
                {
                    case null:
                        writer.WriteNullValue();
                        break;
                    case JsonObject obj:
                        if (containerDepth >= MAX_DIFF_DEPTH)
                        {
                            stoppedEarly = true;
                            stack.Clear();
                            break;
                        }

                        writer.WriteStartObject();
                        containerDepth++;
                        stack.Push((1, null, null));
                        var entries = TakeSmallestEntries(obj, MAX_DIFF_CHILDREN, out var moreKeys);
                        if (moreKeys)
                        {
                            stoppedEarly = true;
                        }

                        for (var i = entries.Count - 1; i >= 0; i--)
                        {
                            stack.Push((0, entries[i].Key, entries[i].Value));
                        }

                        break;
                    case JsonArray array:
                        if (containerDepth >= MAX_DIFF_DEPTH)
                        {
                            stoppedEarly = true;
                            stack.Clear();
                            break;
                        }

                        writer.WriteStartArray();
                        containerDepth++;
                        stack.Push((2, null, null));
                        var limit = Math.Min(array.Count, MAX_DIFF_CHILDREN);
                        if (array.Count > MAX_DIFF_CHILDREN)
                        {
                            stoppedEarly = true;
                        }

                        for (var i = limit - 1; i >= 0; i--)
                        {
                            stack.Push((0, null, array[i]));
                        }

                        break;
                    case JsonValue longLeaf
                        when JsonExcerpt.TryReadLongJsonElementStringPrefix(
                            longLeaf,
                            maxChars + 1,
                            out var longLeafPrefix,
                            out var longLeafCut
                        ):
                        writer.WriteStringValue(longLeafPrefix);
                        if (longLeafCut)
                        {
                            stoppedEarly = true;
                            stack.Clear();
                            break;
                        }

                        break;
                    case JsonValue strLeaf when strLeaf.TryGetValue<string>(out var str):
                        var strSlice = SlicePrefix(str, maxChars + 1, out var strCut);
                        writer.WriteStringValue(strSlice);
                        if (strCut)
                        {
                            stoppedEarly = true;
                            stack.Clear();
                            break;
                        }

                        break;
                    case JsonValue uriLeaf
                        when uriLeaf.TryGetValue<Uri>(out var uri) && uri.GetType() == typeof(Uri):
                        var uriSlice = SlicePrefix(
                            uri.OriginalString,
                            maxChars + 1,
                            out var uriCut
                        );
                        writer.WriteStringValue(uriSlice);
                        if (uriCut)
                        {
                            stoppedEarly = true;
                            stack.Clear();
                            break;
                        }

                        break;
                    default:
                        WriteLeaf(writer, current);
                        break;
                }
            }

            writer.Flush();
        }
        catch (OperationCanceledException ex)
            when (ex.CancellationToken == JsonTree.BoundedBufferLimitToken)
        {
            stoppedEarly = true;
        }

        var text = JsonTree.DecodeUtf8Prefix(buffer.WrittenSpan);
        if (text.Length > maxChars)
        {
            var cut = char.IsHighSurrogate(text[maxChars - 1]) ? maxChars - 1 : maxChars;
            return text[..cut] + "...";
        }

        return stoppedEarly || buffer.Truncated ? text + "..." : text;
    }

    private static List<KeyValuePair<string, JsonNode?>> TakeSmallestEntries(
        JsonObject obj,
        int limit,
        out bool truncated
    )
    {
        if (obj.Count <= limit)
        {
            truncated = false;
            var all = new List<KeyValuePair<string, JsonNode?>>(obj.Count);
            foreach (var prop in obj)
            {
                all.Add(prop);
            }

            all.Sort(static (a, b) => string.CompareOrdinal(a.Key, b.Key));
            return all;
        }

        truncated = true;
        var smallest = new PriorityQueue<KeyValuePair<string, JsonNode?>, string>(
            limit,
            ReverseOrdinal
        );
        foreach (var prop in obj)
        {
            if (smallest.Count < limit)
            {
                smallest.Enqueue(prop, prop.Key);
            }
            else if (string.CompareOrdinal(prop.Key, smallest.Peek().Key) < 0)
            {
                _ = smallest.EnqueueDequeue(prop, prop.Key);
            }
        }

        var result = new List<KeyValuePair<string, JsonNode?>>(smallest.Count);
        while (smallest.Count > 0)
        {
            result.Add(smallest.Dequeue());
        }

        result.Sort(static (a, b) => string.CompareOrdinal(a.Key, b.Key));
        return result;
    }

    private static string SlicePrefix(string text, int maxChars, out bool truncated)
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

    private static void WriteCanonical(Utf8JsonWriter writer, JsonNode? node)
    {
        var stack = new Stack<(byte Kind, string? Key, JsonNode? Node)>();
        stack.Push((0, null, node));
        while (stack.Count > 0)
        {
            var (kind, key, current) = stack.Pop();
            if (kind == 1)
            {
                writer.WriteEndObject();
                continue;
            }

            if (kind == 2)
            {
                writer.WriteEndArray();
                continue;
            }

            if (key is not null)
            {
                writer.WritePropertyName(key);
            }

            switch (current)
            {
                case null:
                    writer.WriteNullValue();
                    break;
                case JsonObject obj:
                    writer.WriteStartObject();
                    stack.Push((1, null, null));
                    var properties = new List<KeyValuePair<string, JsonNode?>>(obj.Count);
                    foreach (var prop in obj)
                    {
                        properties.Add(prop);
                    }

                    properties.Sort(static (a, b) => string.CompareOrdinal(a.Key, b.Key));
                    for (var i = properties.Count - 1; i >= 0; i--)
                    {
                        stack.Push((0, properties[i].Key, properties[i].Value));
                    }

                    break;
                case JsonArray array:
                    writer.WriteStartArray();
                    stack.Push((2, null, null));
                    for (var i = array.Count - 1; i >= 0; i--)
                    {
                        stack.Push((0, null, array[i]));
                    }

                    break;
                default:
                    WriteLeaf(writer, current);
                    break;
            }
        }
    }

    private static void WriteLeaf(Utf8JsonWriter writer, JsonNode node)
    {
        if (node is JsonValue value)
        {
            if (JsonTree.TryGetElement(value, out var element))
            {
                element.WriteTo(writer);
                return;
            }

            if (value.TryGetValue<object>(out var raw) && JsonTree.TryWriteClrScalar(writer, raw))
            {
                return;
            }
        }

        node.WriteTo(writer);
    }

    private static bool TryGetNonFiniteKind(JsonNode node, out sbyte kind)
    {
        if (
            node is JsonValue value
            && !JsonTree.TryGetElement(value, out _)
            && value.TryGetValue<object>(out var raw)
        )
        {
            switch (raw)
            {
                case double d when !double.IsFinite(d):
                    kind = double.IsNaN(d) ? (sbyte)1 : (d > 0 ? (sbyte)2 : (sbyte)-2);
                    return true;
                case float f when !float.IsFinite(f):
                    kind = float.IsNaN(f) ? (sbyte)1 : (f > 0 ? (sbyte)2 : (sbyte)-2);
                    return true;
                case Half h when !Half.IsFinite(h):
                    kind = Half.IsNaN(h)
                        ? (sbyte)1
                        : (Half.IsPositiveInfinity(h) ? (sbyte)2 : (sbyte)-2);
                    return true;
            }
        }

        kind = 0;
        return false;
    }

    internal sealed class HashingUtf8Buffer(IncrementalHash hasher) : IBufferWriter<byte>
    {
        private byte[] _buffer = new byte[8192];

        public long TotalLength { get; private set; }

        public void Advance(int count)
        {
            if (count > 0)
            {
                hasher.AppendData(_buffer.AsSpan(0, count));
                TotalLength += count;
            }
        }

        public Memory<byte> GetMemory(int sizeHint = 0)
        {
            EnsureCapacity(sizeHint);
            return _buffer;
        }

        public Span<byte> GetSpan(int sizeHint = 0)
        {
            EnsureCapacity(sizeHint);
            return _buffer;
        }

        private void EnsureCapacity(int sizeHint)
        {
            var needed = Math.Max(sizeHint, 1);
            if (needed > _buffer.Length)
            {
                var next =
                    needed > Array.MaxLength
                        ? needed
                        : (int)
                            Math.Min(
                                Math.Max((long)needed, (long)_buffer.Length * 2L),
                                Array.MaxLength
                            );
                _buffer = new byte[next];
            }
        }
    }
}
