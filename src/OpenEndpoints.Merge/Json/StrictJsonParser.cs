// Copyright (c) 2026 Objective Holdings Inc.
// SPDX-License-Identifier: LicenseRef-Objective-Holdings-SAL-1.0
// Source-available, not open source. Use is subject to LICENSE.md in the repository root.
using System.Buffers;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using OpenEndpoints.Merge.Diagnostics;

namespace OpenEndpoints.Merge.Json;

internal static class StrictJsonParser
{
    private static readonly HashSet<string> PrototypePollutionKeys = new(StringComparer.Ordinal)
    {
        "__proto__",
        "__defineGetter__",
        "__defineSetter__",
        "__lookupGetter__",
        "__lookupSetter__",
        "constructor",
        "prototype",
    };

    public static JsonNode Parse(ReadOnlySpan<byte> utf8, MergeOptions options, string source)
    {
        if (utf8.Length > options.MaxDocumentBytes)
        {
            throw new MergeParseException(
                new MergeDiagnostic(
                    OemCodes.DocumentTooLarge,
                    MergeSeverity.Error,
                    "/",
                    $"Document is {utf8.Length} bytes; the limit is {options.MaxDocumentBytes}.",
                    source
                )
            );
        }

        var reader = new Utf8JsonReader(
            utf8,
            new JsonReaderOptions
            {
                AllowTrailingCommas = false,
                CommentHandling = JsonCommentHandling.Disallow,
                MaxDepth = options.MaxNestingDepth,
            }
        );

        try
        {
            if (!reader.Read())
            {
                throw new MergeParseException(
                    new MergeDiagnostic(
                        OemCodes.InvalidJson,
                        MergeSeverity.Error,
                        "/",
                        "Document is empty.",
                        source
                    )
                );
            }

            return ReadNode(ref reader, options, source, "/")!;
        }
        catch (MergeParseException)
        {
            throw;
        }
        catch (JsonException ex)
        {
            var message = ex.Message;
            if (message.Contains("depth", StringComparison.OrdinalIgnoreCase))
            {
                throw new MergeParseException(
                    new MergeDiagnostic(
                        OemCodes.NestingTooDeep,
                        MergeSeverity.Error,
                        "/",
                        $"Nesting exceeds {options.MaxNestingDepth}.",
                        source
                    )
                );
            }

            throw new MergeParseException(
                new MergeDiagnostic(OemCodes.InvalidJson, MergeSeverity.Error, "/", message, source)
            );
        }
    }

    public static JsonNode Parse(string text, MergeOptions options, string source) =>
        Parse(Encoding.UTF8.GetBytes(text), options, source);

    private static JsonNode? ReadNode(
        ref Utf8JsonReader reader,
        MergeOptions options,
        string source,
        string pointer
    )
    {
        return reader.TokenType switch
        {
            JsonTokenType.StartObject => ReadObject(ref reader, options, source, pointer),
            JsonTokenType.StartArray => ReadArray(ref reader, options, source, pointer),
            JsonTokenType.String => JsonValue.Create(reader.GetString()),
            JsonTokenType.Number => ReadNumber(ref reader),
            JsonTokenType.True => JsonValue.Create(true),
            JsonTokenType.False => JsonValue.Create(false),
            JsonTokenType.Null => null,
            _ => throw new MergeParseException(
                new MergeDiagnostic(
                    OemCodes.InvalidJson,
                    MergeSeverity.Error,
                    pointer,
                    $"Unexpected token {reader.TokenType}.",
                    source
                )
            ),
        };
    }

    private static JsonObject ReadObject(
        ref Utf8JsonReader reader,
        MergeOptions options,
        string source,
        string pointer
    )
    {
        var obj = new JsonObject();
        while (reader.Read())
        {
            if (reader.TokenType == JsonTokenType.EndObject)
            {
                return obj;
            }

            if (reader.TokenType != JsonTokenType.PropertyName)
            {
                throw new MergeParseException(
                    new MergeDiagnostic(
                        OemCodes.InvalidJson,
                        MergeSeverity.Error,
                        pointer,
                        "Expected a property name.",
                        source
                    )
                );
            }

            var name = reader.GetString() ?? string.Empty;
            var childPointer =
                pointer == "/"
                    ? "/" + JsonPointer.Escape(name)
                    : pointer + "/" + JsonPointer.Escape(name);
            if (PrototypePollutionKeys.Contains(name))
            {
                throw new MergeParseException(
                    new MergeDiagnostic(
                        OemCodes.PrototypePollutionKey,
                        MergeSeverity.Error,
                        childPointer,
                        $"Key '{name}' is refused.",
                        source
                    )
                );
            }

            if (obj.ContainsKey(name))
            {
                throw new MergeParseException(
                    new MergeDiagnostic(
                        OemCodes.DuplicateJsonKey,
                        MergeSeverity.Error,
                        pointer,
                        $"Duplicate key '{name}'.",
                        source
                    )
                );
            }

            if (!reader.Read())
            {
                throw new MergeParseException(
                    new MergeDiagnostic(
                        OemCodes.InvalidJson,
                        MergeSeverity.Error,
                        pointer,
                        "Expected a value.",
                        source
                    )
                );
            }

            obj[name] = ReadNode(ref reader, options, source, childPointer);
        }

        throw new MergeParseException(
            new MergeDiagnostic(
                OemCodes.InvalidJson,
                MergeSeverity.Error,
                pointer,
                "Unterminated object.",
                source
            )
        );
    }

    private static JsonArray ReadArray(
        ref Utf8JsonReader reader,
        MergeOptions options,
        string source,
        string pointer
    )
    {
        var array = new JsonArray();
        var index = 0;
        while (reader.Read())
        {
            if (reader.TokenType == JsonTokenType.EndArray)
            {
                return array;
            }

            array.Add(
                ReadNode(
                    ref reader,
                    options,
                    source,
                    pointer
                        + "/"
                        + index.ToString(System.Globalization.CultureInfo.InvariantCulture)
                )
            );
            index++;
        }

        throw new MergeParseException(
            new MergeDiagnostic(
                OemCodes.InvalidJson,
                MergeSeverity.Error,
                pointer,
                "Unterminated array.",
                source
            )
        );
    }

    private static JsonValue ReadNumber(ref Utf8JsonReader reader)
    {
        var raw = reader.HasValueSequence
            ? Encoding.UTF8.GetString(reader.ValueSequence.ToArray())
            : Encoding.UTF8.GetString(reader.ValueSpan);
        using var tmp = JsonDocument.Parse(raw);
        return JsonValue.Create(tmp.RootElement.Clone())!;
    }
}

public sealed class MergeParseException : Exception
{
    public MergeParseException()
        : this(new MergeDiagnostic(OemCodes.InvalidJson, MergeSeverity.Error, "/", "Invalid JSON."))
    { }

    public MergeParseException(string message)
        : this(new MergeDiagnostic(OemCodes.InvalidJson, MergeSeverity.Error, "/", message)) { }

    public MergeParseException(string message, Exception innerException)
        : base(message, innerException)
    {
        Diagnostic = new MergeDiagnostic(OemCodes.InvalidJson, MergeSeverity.Error, "/", message);
    }

    public MergeParseException(MergeDiagnostic diagnostic)
        : base((diagnostic ?? throw new ArgumentNullException(nameof(diagnostic))).Message)
    {
        Diagnostic = diagnostic;
    }

    public MergeDiagnostic Diagnostic { get; }
}
