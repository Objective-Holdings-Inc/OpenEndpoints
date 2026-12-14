// Copyright (c) 2026 Objective Holdings Inc.
// SPDX-License-Identifier: LicenseRef-Objective-Holdings-SAL-1.0
// Source-available, not open source. Use is subject to LICENSE.md in the repository root.
using System.Security.Cryptography;
using System.Text;
using System.Text.Encodings.Web;
using System.Text.Json;
using System.Text.Json.Nodes;

namespace OpenEndpoints.Merge.Json;

internal static class DeterministicJson
{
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
            WriteNode(writer, node);
        }

        stream.WriteByte((byte)'\n');
        return stream.ToArray();
    }

    public static string Hash(JsonNode? node)
    {
        var bytes = CanonicalBytes(node);
        var hash = SHA256.HashData(bytes);
        return Convert.ToHexStringLower(hash);
    }

    public static bool StructurallyEqual(JsonNode? a, JsonNode? b) =>
        CanonicalBytes(a).AsSpan().SequenceEqual(CanonicalBytes(b));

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

    public static string Diff(JsonNode? a, JsonNode? b) =>
        $"A: {CanonicalText(a)}\nB: {CanonicalText(b)}";

    private static void WriteCanonical(Utf8JsonWriter writer, JsonNode? node)
    {
        switch (node)
        {
            case null:
                writer.WriteNullValue();
                break;
            case JsonObject obj:
                writer.WriteStartObject();
                foreach (var property in obj.OrderBy(static p => p.Key, StringComparer.Ordinal))
                {
                    writer.WritePropertyName(property.Key);
                    WriteCanonical(writer, property.Value);
                }

                writer.WriteEndObject();
                break;
            case JsonArray array:
                writer.WriteStartArray();
                foreach (var item in array)
                {
                    WriteCanonical(writer, item);
                }

                writer.WriteEndArray();
                break;
            default:
                WriteLeaf(writer, node);
                break;
        }
    }

    private static void WriteNode(Utf8JsonWriter writer, JsonNode? node)
    {
        switch (node)
        {
            case null:
                writer.WriteNullValue();
                break;
            case JsonObject obj:
                writer.WriteStartObject();
                foreach (var property in obj.OrderBy(static p => p.Key, StringComparer.Ordinal))
                {
                    writer.WritePropertyName(property.Key);
                    WriteNode(writer, property.Value);
                }

                writer.WriteEndObject();
                break;
            case JsonArray array:
                writer.WriteStartArray();
                foreach (var item in array)
                {
                    WriteNode(writer, item);
                }

                writer.WriteEndArray();
                break;
            default:
                WriteLeaf(writer, node);
                break;
        }
    }

    private static void WriteLeaf(Utf8JsonWriter writer, JsonNode node)
    {
        if (node is JsonValue value)
        {
            if (value.TryGetValue<JsonElement>(out var element))
            {
                element.WriteTo(writer);
                return;
            }

            if (value.TryGetValue<string>(out var s))
            {
                writer.WriteStringValue(s);
                return;
            }

            if (value.TryGetValue<bool>(out var b))
            {
                writer.WriteBooleanValue(b);
                return;
            }
        }

        node.WriteTo(writer);
    }
}
