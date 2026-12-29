// Copyright (c) 2026 Objective Holdings Inc.
// SPDX-License-Identifier: LicenseRef-Objective-Holdings-SAL-1.0
// Source-available, not open source. Use is subject to LICENSE.md in the repository root.
using System.Globalization;
using System.Text.Json;
using System.Text.Json.Nodes;
using OpenEndpoints.Merge.Diagnostics;
using OpenEndpoints.Merge.Json;

namespace OpenEndpoints.Merge.Routing;

public sealed class RouteHints
{
    /// <summary>
    /// Largest timeout in microseconds that converts to <see cref="TimeSpan"/> ticks
    /// (<c>microseconds * 10</c>) without overflowing <see cref="long"/>.
    /// </summary>
    internal const long MAX_TIMEOUT_MICROSECONDS = long.MaxValue / 10;
    public IReadOnlyList<string>? Protocols { get; init; }

    public IReadOnlyList<string>? Hosts { get; init; }

    public long? RequestMicroseconds { get; init; }

    public long? IdleMicroseconds { get; init; }

    public long? MaxRequestBodyBytes { get; init; }

    public IReadOnlyList<string>? Policies { get; init; }

    public static RouteHints? FromDocument(JsonObject document)
    {
        ArgumentNullException.ThrowIfNull(document);
        return document.TryGetPropertyValue("x-openendpoints-route", out var ext)
            ? FromExtension(ext)
            : null;
    }

    public static RouteHints? Combine(
        RouteHints? document,
        RouteHints? configuration,
        ICollection<MergeDiagnostic> diagnostics,
        string source
    )
    {
        ArgumentNullException.ThrowIfNull(diagnostics);
        if (document is null)
        {
            return configuration;
        }

        if (configuration is null)
        {
            return document;
        }

        return new RouteHints
        {
            Protocols = Pick(
                document.Protocols,
                configuration.Protocols,
                "protocols",
                diagnostics,
                source
            ),
            Hosts = Pick(document.Hosts, configuration.Hosts, "hosts", diagnostics, source),
            RequestMicroseconds = Pick(
                document.RequestMicroseconds,
                configuration.RequestMicroseconds,
                "timeouts/requestMicroseconds",
                diagnostics,
                source
            ),
            IdleMicroseconds = Pick(
                document.IdleMicroseconds,
                configuration.IdleMicroseconds,
                "timeouts/idleMicroseconds",
                diagnostics,
                source
            ),
            MaxRequestBodyBytes = Pick(
                document.MaxRequestBodyBytes,
                configuration.MaxRequestBodyBytes,
                "limits/maxRequestBodyBytes",
                diagnostics,
                source
            ),
            Policies = Pick(
                document.Policies,
                configuration.Policies,
                "policies",
                diagnostics,
                source
            ),
        };
    }

    public static RouteHints? FromExtension(JsonNode? node)
    {
        if (node is not JsonObject obj)
        {
            return null;
        }

        return new RouteHints
        {
            Protocols = ReadStringArray(obj, "protocols"),
            Hosts = ReadStringArray(obj, "hosts"),
            RequestMicroseconds = ReadInt64(obj, "timeouts", "requestMicroseconds"),
            IdleMicroseconds = ReadInt64(obj, "timeouts", "idleMicroseconds"),
            MaxRequestBodyBytes = ReadInt64(obj, "limits", "maxRequestBodyBytes"),
            Policies = ReadStringArray(obj, "policies"),
        };
    }

    /// <summary>
    /// The refusals for the route hint of a source document: the reader below takes only an object
    /// whose <c>protocols</c>, <c>hosts</c> and <c>policies</c> are arrays of strings and whose
    /// timeouts and body limit are positive 64-bit integers within range, so any other form is
    /// refused here, never read as absent.
    /// </summary>
    internal static void Check(
        JsonObject document,
        string source,
        List<MergeDiagnostic> diagnostics
    )
    {
        if (document.TryGetPropertyValue("x-openendpoints-route", out var node))
        {
            CheckNode(node, "/x-openendpoints-route", source, OemCodes.InvalidJson, diagnostics);
        }
    }

    /// <summary>
    /// Validates a route-hint JSON node (from an OpenAPI document extension or <c>merge.json</c>)
    /// before <see cref="FromExtension"/> reads it.
    /// </summary>
    internal static void CheckNode(
        JsonNode? node,
        string pointer,
        string source,
        string diagnosticCode,
        List<MergeDiagnostic> diagnostics
    )
    {
        if (node is not JsonObject hint)
        {
            Refuse("must be an object", pointer);
            return;
        }

        foreach (var name in (ReadOnlySpan<string>)["protocols", "hosts", "policies"])
        {
            if (
                hint.TryGetPropertyValue(name, out var list)
                && (
                    list is not JsonArray array || array.Any(static n => !JsonTree.IsStringValue(n))
                )
            )
            {
                Refuse("must be an array of strings", pointer + "/" + name);
            }
        }

        CheckPositiveIntegers(
            "timeouts",
            ["requestMicroseconds", "idleMicroseconds"],
            MAX_TIMEOUT_MICROSECONDS
        );
        CheckPositiveIntegers("limits", ["maxRequestBodyBytes"], long.MaxValue);

        void CheckPositiveIntegers(string parent, ReadOnlySpan<string> fields, long max)
        {
            if (!hint.TryGetPropertyValue(parent, out var container))
            {
                return;
            }

            if (container is not JsonObject nested)
            {
                Refuse("must be an object", pointer + "/" + parent);
                return;
            }

            foreach (var name in fields)
            {
                if (!nested.TryGetPropertyValue(name, out var rawNode))
                {
                    continue;
                }

                var parsed = ReadInt64Value(rawNode);
                if (parsed is null || parsed < 1 || parsed > max)
                {
                    Refuse(FormatRangeRule(max), pointer + "/" + parent + "/" + name);
                }
            }
        }

        void Refuse(string rule, string location) =>
            diagnostics.Add(
                new MergeDiagnostic(
                    diagnosticCode,
                    MergeSeverity.Error,
                    location,
                    $"The route hint '{location}' {rule}.",
                    DiagnosticText.BoundedSource(source)
                )
            );
    }

    /// <summary>
    /// Validates numeric ranges on a pre-constructed <see cref="RouteHints"/> instance (for
    /// example from <see cref="MergeInput.RouteHints"/>, MSBuild metadata, or a custom
    /// <see cref="Documents.IApiDocumentKind"/>).
    /// </summary>
    internal static void CheckValues(
        RouteHints? hints,
        string pointer,
        string source,
        string diagnosticCode,
        List<MergeDiagnostic> diagnostics
    )
    {
        if (hints is null)
        {
            return;
        }

        CheckRange(
            hints.RequestMicroseconds,
            MAX_TIMEOUT_MICROSECONDS,
            pointer + "/timeouts/requestMicroseconds"
        );
        CheckRange(
            hints.IdleMicroseconds,
            MAX_TIMEOUT_MICROSECONDS,
            pointer + "/timeouts/idleMicroseconds"
        );
        CheckRange(
            hints.MaxRequestBodyBytes,
            long.MaxValue,
            pointer + "/limits/maxRequestBodyBytes"
        );

        void CheckRange(long? value, long max, string location)
        {
            if (value is null || (value >= 1 && value <= max))
            {
                return;
            }

            diagnostics.Add(
                new MergeDiagnostic(
                    diagnosticCode,
                    MergeSeverity.Error,
                    location,
                    $"The route hint '{location}' {FormatRangeRule(max)}.",
                    DiagnosticText.BoundedSource(source)
                )
            );
        }
    }

    private static string FormatRangeRule(long max) =>
        max == long.MaxValue
            ? "must be a positive 64-bit integer"
            : $"must be an integer between 1 and {max.ToString(CultureInfo.InvariantCulture)}";

    private static string[]? ReadStringArray(JsonObject obj, string name)
    {
        if (!obj.TryGetPropertyValue(name, out var node) || node is not JsonArray array)
        {
            return null;
        }

        var values = new string[array.Count];
        for (var i = 0; i < array.Count; i++)
        {
            if (array[i] is JsonValue value && value.TryGetValue<string>(out var text))
            {
                values[i] = text;
                continue;
            }

            return null;
        }

        return values;
    }

    private static long? ReadInt64(JsonObject obj, string parent, string name)
    {
        if (
            !obj.TryGetPropertyValue(parent, out var node)
            || node is not JsonObject nested
            || !nested.TryGetPropertyValue(name, out var value)
        )
        {
            return null;
        }

        return ReadInt64Value(value);
    }

    private static long? ReadInt64Value(JsonNode? value)
    {
        if (value is not JsonValue jsonValue)
        {
            return null;
        }

        if (jsonValue.TryGetValue<long>(out var number))
        {
            return number;
        }

        if (jsonValue.TryGetValue<int>(out var intNumber))
        {
            return intNumber;
        }

        if (
            JsonTree.TryGetElement(jsonValue, out var element)
            && element.ValueKind == JsonValueKind.Number
            && element.TryGetInt64(out var raw)
        )
        {
            return raw;
        }

        return null;
    }

    private static IReadOnlyList<string>? Pick(
        IReadOnlyList<string>? document,
        IReadOnlyList<string>? configuration,
        string field,
        ICollection<MergeDiagnostic> diagnostics,
        string source
    )
    {
        if (configuration is null)
        {
            return document;
        }

        if (
            document is null
            || (
                document.Count == configuration.Count
                && document
                    .OrderBy(static v => v, StringComparer.Ordinal)
                    .SequenceEqual(
                        configuration.OrderBy(static v => v, StringComparer.Ordinal),
                        StringComparer.Ordinal
                    )
            )
        )
        {
            return configuration;
        }

        Conflict(field, diagnostics, source);
        return configuration;
    }

    private static long? Pick(
        long? document,
        long? configuration,
        string field,
        ICollection<MergeDiagnostic> diagnostics,
        string source
    )
    {
        if (configuration is null)
        {
            return document;
        }

        if (document is null || document == configuration)
        {
            return configuration;
        }

        Conflict(field, diagnostics, source);
        return configuration;
    }

    private static void Conflict(
        string field,
        ICollection<MergeDiagnostic> diagnostics,
        string source
    ) =>
        diagnostics.Add(
            new MergeDiagnostic(
                OemCodes.RouteHintConflict,
                MergeSeverity.Error,
                "/x-openendpoints-route/" + field,
                $"Route hint '{field}' is set in both the document and the merge configuration with different values.",
                DiagnosticText.BoundedSource(source),
                "merge.json"
            )
        );
}
