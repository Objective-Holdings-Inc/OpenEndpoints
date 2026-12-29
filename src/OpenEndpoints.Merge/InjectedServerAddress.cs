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
        foreach (var ch in server)
        {
            if (char.IsControl(ch))
            {
                return true;
            }
        }

        var trimmed = server.Trim();
        foreach (var ch in trimmed)
        {
            if (char.IsWhiteSpace(ch))
            {
                return true;
            }
        }

        var candidate = trimmed;
        if (candidate.StartsWith("//", StringComparison.Ordinal))
        {
            candidate = "http:" + candidate;
        }
        else if (candidate.IndexOf("://", StringComparison.Ordinal) < 0)
        {
            candidate = "http://" + candidate;
        }

        if (candidate.Contains('\\', StringComparison.Ordinal))
        {
            return true;
        }

        var schemeEnd = candidate.IndexOf("://", StringComparison.Ordinal);
        if (schemeEnd >= 0)
        {
            var authorityStart = schemeEnd + 3;
            var authorityEnd = candidate.IndexOfAny(['/', '?', '#'], authorityStart);
            var authority =
                authorityEnd < 0
                    ? candidate.AsSpan(authorityStart)
                    : candidate.AsSpan(authorityStart, authorityEnd - authorityStart);
            if (authority.Contains('@'))
            {
                return true;
            }
        }

        if (!Uri.TryCreate(candidate, UriKind.Absolute, out var uri))
        {
            return true;
        }

        if (!string.IsNullOrEmpty(uri.UserInfo))
        {
            return true;
        }

        var host = uri.Host.TrimEnd('.');
        if (host.Length == 0)
        {
            return true;
        }

        if (IsLoopbackHost(host))
        {
            return true;
        }

        return uri.HostNameType == UriHostNameType.Dns && IsLoopbackHost(uri.IdnHost.TrimEnd('.'));
    }

    private static bool IsLoopbackHost(string host)
    {
        if (
            host.Length == 0
            || string.Equals(host, "localhost", StringComparison.OrdinalIgnoreCase)
            || host.EndsWith(".localhost", StringComparison.OrdinalIgnoreCase)
        )
        {
            return true;
        }

        if (IPAddress.TryParse(host, out var address))
        {
            if (address.IsIPv4MappedToIPv6)
            {
                address = address.MapToIPv4();
            }

            if (
                IPAddress.IsLoopback(address)
                || address.Equals(IPAddress.Any)
                || address.Equals(IPAddress.IPv6Any)
            )
            {
                return true;
            }
        }

        return string.Equals(host, "0.0.0.0", StringComparison.Ordinal)
            || string.Equals(host, "::", StringComparison.Ordinal);
    }
}
