// Copyright (c) 2026 Objective Holdings Inc.
// SPDX-License-Identifier: LicenseRef-Objective-Holdings-SAL-1.0
// Source-available, not open source. Use is subject to LICENSE.md in the repository root.
using System.Net;

namespace OpenEndpoints.Merge;

/// <summary>
/// Section G: OpenAPI <c>servers</c> come from explicit config, then
/// <c>OT_BASE_ADDRESS</c> / <c>OpenTransport:BaseAddress</c>, else omitted.
/// Loopback hosts are refused.
/// </summary>
public static class InjectedServerAddress
{
    public const string OtBaseAddressVariable = "OT_BASE_ADDRESS";
    public const string OpenTransportNestedVariable = "OpenTransport__BaseAddress";
    public const string OpenTransportColonVariable = "OpenTransport:BaseAddress";

    private static readonly string[] VariableNames =
    [
        OtBaseAddressVariable,
        OpenTransportNestedVariable,
        OpenTransportColonVariable,
    ];

    public static IReadOnlyList<string> Resolve(
        IReadOnlyList<string>? configured,
        Func<string, string?>? getVariable = null
    )
    {
        if (configured is { Count: > 0 })
        {
            return configured;
        }

        getVariable ??= Environment.GetEnvironmentVariable;
        foreach (var name in VariableNames)
        {
            var value = getVariable(name);
            if (!string.IsNullOrWhiteSpace(value))
            {
                return [value.Trim()];
            }
        }

        return [];
    }

    public static bool IsForbidden(string server)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(server);
        if (IsLoopback(server))
        {
            return true;
        }

        var trimmed = server.Trim();
        return !(
            trimmed.StartsWith("https://", StringComparison.OrdinalIgnoreCase)
            || trimmed.StartsWith("http://", StringComparison.OrdinalIgnoreCase)
        );
    }

    public static bool IsLoopback(string server)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(server);
        var trimmed = server.Trim();
        var candidate = trimmed;
        if (candidate.StartsWith("//", StringComparison.Ordinal))
        {
            candidate = "http:" + candidate;
        }
        else if (candidate.IndexOf("://", StringComparison.Ordinal) < 0)
        {
            candidate = "http://" + candidate;
        }

        if (!Uri.TryCreate(candidate, UriKind.Absolute, out var uri))
        {
            return true;
        }

        var host = uri.Host.TrimEnd('.');
        if (host.Length == 0)
        {
            return true;
        }

        if (string.Equals(host, "localhost", StringComparison.OrdinalIgnoreCase))
        {
            return true;
        }

        if (
            IPAddress.TryParse(host, out var address)
            && (
                IPAddress.IsLoopback(address)
                || address.Equals(IPAddress.Any)
                || address.Equals(IPAddress.IPv6Any)
            )
        )
        {
            return true;
        }

        return string.Equals(host, "0.0.0.0", StringComparison.Ordinal)
            || string.Equals(host, "::", StringComparison.Ordinal);
    }
}
