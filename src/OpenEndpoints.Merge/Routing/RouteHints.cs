// Copyright (c) 2026 Objective Holdings Inc.
// SPDX-License-Identifier: LicenseRef-Objective-Holdings-SAL-1.0
// Source-available, not open source. Use is subject to LICENSE.md in the repository root.
using System.Text.Json;
using System.Text.Json.Nodes;
using OpenEndpoints.Merge.Diagnostics;

namespace OpenEndpoints.Merge.Routing;

public sealed class RouteHints
{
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

    private static string[]? ReadStringArray(JsonObject obj, string name)
    {
        if (!obj.TryGetPropertyValue(name, out var node) || node is not JsonArray array)
        {
            return null;
        }

        return array.Select(static n => n?.GetValue<string>() ?? string.Empty).ToArray();
    }

    private static long? ReadInt64(JsonObject obj, string parent, string name)
    {
        if (
            !obj.TryGetPropertyValue(parent, out var node)
            || node is not JsonObject nested
            || !nested.TryGetPropertyValue(name, out var value)
            || value is null
        )
        {
            return null;
        }

        if (value is not JsonValue jsonValue)
        {
            return null;
        }

        if (jsonValue.TryGetValue<long>(out var number))
        {
            return number;
        }

        if (jsonValue.TryGetValue<JsonElement>(out var element) && element.TryGetInt64(out var raw))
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
                source,
                "merge.json"
            )
        );
}
