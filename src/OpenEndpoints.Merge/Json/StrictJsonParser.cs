// Copyright (c) 2026 Objective Holdings Inc.
// SPDX-License-Identifier: LicenseRef-Objective-Holdings-SAL-1.0
// Source-available, not open source. Use is subject to LICENSE.md in the repository root.
using System.Buffers;
using System.Globalization;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.Unicode;
using OpenEndpoints.Merge.Diagnostics;

namespace OpenEndpoints.Merge.Json;

internal static class StrictJsonParser
{
    private static readonly UTF8Encoding StrictUtf8 = new(
        encoderShouldEmitUTF8Identifier: false,
        throwOnInvalidBytes: true
    );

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

    internal static bool IsPrototypePollutionKey(string key) =>
        PrototypePollutionKeys.Contains(key);

    public static JsonNode Parse(ReadOnlySpan<byte> utf8, MergeOptions options, string source)
    {
        var maxBytes = Math.Min(options.MaxDocumentBytes, MergeConfiguration.MAX_DOCUMENT_BYTES);
        if (maxBytes < 0 || utf8.Length > maxBytes)
        {
            throw new MergeParseException(
                new MergeDiagnostic(
                    OemCodes.DocumentTooLarge,
                    MergeSeverity.Error,
                    "/",
                    $"Document is {utf8.Length.ToString(CultureInfo.InvariantCulture)} bytes; the limit is {maxBytes.ToString(CultureInfo.InvariantCulture)}.",
                    DiagnosticText.BoundedSource(source)
                )
            );
        }

        if (!Utf8.IsValid(utf8))
        {
            throw new MergeParseException(
                new MergeDiagnostic(
                    OemCodes.InvalidJson,
                    MergeSeverity.Error,
                    "/",
                    "Document is not valid UTF-8.",
                    DiagnosticText.BoundedSource(source)
                )
            );
        }

        var maxDepth = Math.Clamp(options.MaxNestingDepth, 1, MergeConfiguration.MAX_NESTING_DEPTH);
        var reader = new Utf8JsonReader(
            utf8,
            new JsonReaderOptions
            {
                AllowTrailingCommas = false,
                CommentHandling = JsonCommentHandling.Disallow,
                // Allow one level past maxDepth so ReadObject/ReadArray report OEM1009 deterministically
                // and every JsonException from Utf8JsonReader is always OEM1004 (never message/depth guessing).
                MaxDepth = maxDepth + 1,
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
                        DiagnosticText.BoundedSource(source)
                    )
                );
            }

            var path = new List<(string? Key, int Index)>();
            var parsed = ReadNode(ref reader, options, source, path, maxDepth);
            if (reader.Read())
            {
                throw new MergeParseException(
                    new MergeDiagnostic(
                        OemCodes.InvalidJson,
                        MergeSeverity.Error,
                        "/",
                        $"Unexpected trailing token {reader.TokenType}.",
                        DiagnosticText.BoundedSource(source)
                    )
                );
            }

            if (parsed is null)
            {
                throw new MergeParseException(
                    new MergeDiagnostic(
                        OemCodes.InvalidJson,
                        MergeSeverity.Error,
                        "/",
                        "Document root must not be null.",
                        DiagnosticText.BoundedSource(source)
                    )
                );
            }

            return parsed;
        }
        catch (MergeParseException)
        {
            throw;
        }
        catch (JsonException ex)
        {
            throw new MergeParseException(
                new MergeDiagnostic(
                    OemCodes.InvalidJson,
                    MergeSeverity.Error,
                    "/",
                    ex.Message,
                    DiagnosticText.BoundedSource(source)
                )
            );
        }
    }

    public static JsonNode Parse(string text, MergeOptions options, string source)
    {
        var maxBytes = Math.Min(options.MaxDocumentBytes, MergeConfiguration.MAX_DOCUMENT_BYTES);
        if (maxBytes < 0 || text.Length > maxBytes)
        {
            throw new MergeParseException(
                new MergeDiagnostic(
                    OemCodes.DocumentTooLarge,
                    MergeSeverity.Error,
                    "/",
                    $"Document exceeds the limit of {maxBytes.ToString(CultureInfo.InvariantCulture)} bytes (at least {text.Length.ToString(CultureInfo.InvariantCulture)} characters).",
                    DiagnosticText.BoundedSource(source)
                )
            );
        }

        var byteCount = 0;
        var utf8 = Array.Empty<byte>();
        try
        {
            byteCount = StrictUtf8.GetByteCount(text);
            if (byteCount > maxBytes)
            {
                throw new MergeParseException(
                    new MergeDiagnostic(
                        OemCodes.DocumentTooLarge,
                        MergeSeverity.Error,
                        "/",
                        $"Document is {byteCount.ToString(CultureInfo.InvariantCulture)} bytes; the limit is {maxBytes.ToString(CultureInfo.InvariantCulture)}.",
                        DiagnosticText.BoundedSource(source)
                    )
                );
            }

            utf8 = new byte[byteCount];
            StrictUtf8.GetBytes(text, 0, text.Length, utf8, 0);
        }
        catch (EncoderFallbackException)
        {
            throw new MergeParseException(
                new MergeDiagnostic(
                    OemCodes.InvalidJson,
                    MergeSeverity.Error,
                    "/",
                    "Document is not valid UTF-8.",
                    DiagnosticText.BoundedSource(source)
                )
            );
        }

        return Parse(utf8, options, source);
    }

    private static JsonNode? ReadNode(
        ref Utf8JsonReader reader,
        MergeOptions options,
        string source,
        List<(string? Key, int Index)> path,
        int maxDepth
    )
    {
        return reader.TokenType switch
        {
            JsonTokenType.StartObject => ReadObject(ref reader, options, source, path, maxDepth),
            JsonTokenType.StartArray => ReadArray(ref reader, options, source, path, maxDepth),
            JsonTokenType.String => JsonValue.Create(ReadStringToken(ref reader, path, source)),
            JsonTokenType.Number => ReadNumber(ref reader),
            JsonTokenType.True => JsonValue.Create(true),
            JsonTokenType.False => JsonValue.Create(false),
            JsonTokenType.Null => null,
            _ => throw new MergeParseException(
                new MergeDiagnostic(
                    OemCodes.InvalidJson,
                    MergeSeverity.Error,
                    DiagnosticText.FormatPath(path),
                    $"Unexpected token {reader.TokenType}.",
                    DiagnosticText.BoundedSource(source)
                )
            ),
        };
    }

    private static JsonObject ReadObject(
        ref Utf8JsonReader reader,
        MergeOptions options,
        string source,
        List<(string? Key, int Index)> path,
        int maxDepth
    )
    {
        if (path.Count >= maxDepth)
        {
            throw new MergeParseException(
                new MergeDiagnostic(
                    OemCodes.NestingTooDeep,
                    MergeSeverity.Error,
                    "/",
                    $"Nesting exceeds {maxDepth.ToString(CultureInfo.InvariantCulture)}.",
                    DiagnosticText.BoundedSource(source)
                )
            );
        }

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
                        DiagnosticText.FormatPath(path),
                        "Expected a property name.",
                        DiagnosticText.BoundedSource(source)
                    )
                );
            }

            var name = ReadStringToken(ref reader, path, source);
            if (PrototypePollutionKeys.Contains(name))
            {
                path.Add((name, -1));
                throw new MergeParseException(
                    new MergeDiagnostic(
                        OemCodes.PrototypePollutionKey,
                        MergeSeverity.Error,
                        DiagnosticText.FormatPath(path),
                        $"Key '{DiagnosticText.Bounded(name)}' is refused.",
                        DiagnosticText.BoundedSource(source)
                    )
                );
            }

            if (obj.ContainsKey(name))
            {
                throw new MergeParseException(
                    new MergeDiagnostic(
                        OemCodes.DuplicateJsonKey,
                        MergeSeverity.Error,
                        DiagnosticText.FormatPath(path),
                        $"Duplicate key '{DiagnosticText.Bounded(name)}'.",
                        DiagnosticText.BoundedSource(source)
                    )
                );
            }

            if (!reader.Read())
            {
                throw new MergeParseException(
                    new MergeDiagnostic(
                        OemCodes.InvalidJson,
                        MergeSeverity.Error,
                        DiagnosticText.FormatPath(path),
                        "Expected a value.",
                        DiagnosticText.BoundedSource(source)
                    )
                );
            }

            path.Add((name, -1));
            obj[name] = ReadNode(ref reader, options, source, path, maxDepth);
            path.RemoveAt(path.Count - 1);
        }

        throw new MergeParseException(
            new MergeDiagnostic(
                OemCodes.InvalidJson,
                MergeSeverity.Error,
                DiagnosticText.FormatPath(path),
                "Unterminated object.",
                DiagnosticText.BoundedSource(source)
            )
        );
    }

    private static JsonArray ReadArray(
        ref Utf8JsonReader reader,
        MergeOptions options,
        string source,
        List<(string? Key, int Index)> path,
        int maxDepth
    )
    {
        if (path.Count >= maxDepth)
        {
            throw new MergeParseException(
                new MergeDiagnostic(
                    OemCodes.NestingTooDeep,
                    MergeSeverity.Error,
                    "/",
                    $"Nesting exceeds {maxDepth.ToString(CultureInfo.InvariantCulture)}.",
                    DiagnosticText.BoundedSource(source)
                )
            );
        }

        var array = new JsonArray();
        var index = 0;
        while (reader.Read())
        {
            if (reader.TokenType == JsonTokenType.EndArray)
            {
                return array;
            }

            path.Add((null, index));
            array.Add(ReadNode(ref reader, options, source, path, maxDepth));
            path.RemoveAt(path.Count - 1);
            index++;
        }

        throw new MergeParseException(
            new MergeDiagnostic(
                OemCodes.InvalidJson,
                MergeSeverity.Error,
                DiagnosticText.FormatPath(path),
                "Unterminated array.",
                DiagnosticText.BoundedSource(source)
            )
        );
    }

    private static string ReadStringToken(
        ref Utf8JsonReader reader,
        List<(string? Key, int Index)> path,
        string source
    )
    {
        try
        {
            return reader.GetString() ?? string.Empty;
        }
        catch (InvalidOperationException)
        {
            throw new MergeParseException(
                new MergeDiagnostic(
                    OemCodes.InvalidJson,
                    MergeSeverity.Error,
                    DiagnosticText.FormatPath(path),
                    "Invalid Unicode escape sequence in JSON string.",
                    DiagnosticText.BoundedSource(source)
                )
            );
        }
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
