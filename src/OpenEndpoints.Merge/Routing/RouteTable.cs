// Copyright (c) 2026 Objective Holdings Inc.
// SPDX-License-Identifier: LicenseRef-Objective-Holdings-SAL-1.0
// Source-available, not open source. Use is subject to LICENSE.md in the repository root.
using System.Text.Json.Nodes;
using OpenEndpoints.Merge.Json;

namespace OpenEndpoints.Merge.Routing;

public sealed class RouteTable
{
    public const int CurrentVersion = 1;

    public required IReadOnlyList<RouteServiceEntry> Services { get; init; }

    public required IReadOnlyList<RouteEntry> Routes { get; init; }

    public JsonObject ToJson()
    {
        var services = new JsonArray();
        foreach (var service in Services.OrderBy(static s => s.Service, StringComparer.Ordinal))
        {
            JsonTree.Add(services, service.ToJson());
        }

        var routes = new JsonArray();
        foreach (
            var route in Routes
                .OrderBy(static r => r.Path, StringComparer.Ordinal)
                .ThenBy(static r => string.Join(',', r.Methods), StringComparer.Ordinal)
        )
        {
            JsonTree.Add(routes, route.ToJson());
        }

        return new JsonObject
        {
            ["version"] = CurrentVersion,
            ["services"] = services,
            ["routes"] = routes,
        };
    }
}

public sealed class RouteServiceEntry
{
    public required string Service { get; init; }

    public required string Prefix { get; init; }

    public required bool StripPrefix { get; init; }

    public required string Destination { get; init; }

    public IReadOnlyList<string> Protocols { get; init; } = ["http1", "http2"];

    public IReadOnlyList<string> Hosts { get; init; } = [];

    public IReadOnlyList<MountContribution> Mounts { get; init; } = [];

    public long? RequestMicroseconds { get; init; }

    public long? IdleMicroseconds { get; init; }

    public long? MaxRequestBodyBytes { get; init; }

    public IReadOnlyList<string> Policies { get; init; } = [];

    public JsonObject ToJson()
    {
        var obj = new JsonObject
        {
            ["service"] = Service,
            ["prefix"] = Prefix,
            ["stripPrefix"] = StripPrefix,
            ["destination"] = Destination,
            ["protocols"] = ToArray(Protocols),
        };
        if (Hosts.Count > 0)
        {
            obj["hosts"] = ToArray(Hosts);
        }

        if (Mounts.Count > 0)
        {
            var mounts = new JsonArray();
            foreach (var mount in Mounts.OrderBy(static m => m.Path, StringComparer.Ordinal))
            {
                JsonTree.Add(
                    mounts,
                    new JsonObject { ["kind"] = mount.Kind, ["path"] = mount.Path }
                );
            }

            obj["mounts"] = mounts;
        }

        if (RequestMicroseconds is not null || IdleMicroseconds is not null)
        {
            var timeouts = new JsonObject();
            if (RequestMicroseconds is { } request)
            {
                timeouts["requestMicroseconds"] = request;
            }

            if (IdleMicroseconds is { } idle)
            {
                timeouts["idleMicroseconds"] = idle;
            }

            obj["timeouts"] = timeouts;
        }

        if (MaxRequestBodyBytes is { } limit)
        {
            obj["limits"] = new JsonObject { ["maxRequestBodyBytes"] = limit };
        }

        if (Policies.Count > 0)
        {
            obj["policies"] = ToArray(Policies);
        }

        return obj;
    }

    private static JsonArray ToArray(IReadOnlyList<string> values)
    {
        var array = new JsonArray();
        foreach (var value in values.OrderBy(static v => v, StringComparer.Ordinal))
        {
            JsonTree.Add(array, value);
        }

        return array;
    }
}

public sealed class RouteEntry
{
    public required string Service { get; init; }

    public required string Destination { get; init; }

    public required string Path { get; init; }

    public required IReadOnlyList<string> Methods { get; init; }

    public string? OperationId { get; init; }

    /// <summary>
    /// Unified roles for the route: <see langword="null"/> is anonymous (omitted on the wire),
    /// empty is deny-all, and a non-empty list is any-of.
    /// </summary>
    public IReadOnlyList<string>? Roles { get; init; }

    public required string Shape { get; init; }

    public IReadOnlyList<string> Hosts { get; init; } = [];

    public long? RequestMicroseconds { get; init; }

    public long? IdleMicroseconds { get; init; }

    public JsonObject ToJson()
    {
        var obj = new JsonObject
        {
            ["service"] = Service,
            ["destination"] = Destination,
            ["path"] = Path,
            ["methods"] = MethodsToArray(Methods),
            ["shape"] = Shape,
        };
        if (OperationId is not null)
        {
            obj["operationId"] = OperationId;
        }

        if (Roles is not null)
        {
            obj["roles"] = RolesToArray(Roles);
        }

        if (Hosts.Count > 0)
        {
            obj["hosts"] = RolesToArray(Hosts);
        }

        if (RequestMicroseconds is not null || IdleMicroseconds is not null)
        {
            var timeouts = new JsonObject();
            if (RequestMicroseconds is { } request)
            {
                timeouts["requestMicroseconds"] = request;
            }

            if (IdleMicroseconds is { } idle)
            {
                timeouts["idleMicroseconds"] = idle;
            }

            obj["timeouts"] = timeouts;
        }

        return obj;
    }

    private static JsonArray MethodsToArray(IReadOnlyList<string> methods)
    {
        var array = new JsonArray();
        foreach (var method in methods)
        {
            JsonTree.Add(array, method);
        }

        return array;
    }

    private static JsonArray RolesToArray(IReadOnlyList<string> values)
    {
        var array = new JsonArray();
        foreach (var value in values.OrderBy(static v => v, StringComparer.Ordinal))
        {
            JsonTree.Add(array, value);
        }

        return array;
    }
}
