// Copyright (c) 2026 Objective Holdings Inc.
// SPDX-License-Identifier: LicenseRef-Objective-Holdings-SAL-1.0
// Source-available, not open source. Use is subject to LICENSE.md in the repository root.
using System.Globalization;
using System.Text.Json.Nodes;
using OpenEndpoints.Merge.Json;
using OpenEndpoints.Merge.Routing;

namespace OpenEndpoints.Merge.Yarp;

public static class YarpConfigRenderer
{
    public static JsonObject Render(RouteTable table)
    {
        ArgumentNullException.ThrowIfNull(table);
        var routes = new JsonObject();
        foreach (
            var route in table
                .Routes.OrderBy(static r => r.Path, StringComparer.Ordinal)
                .ThenBy(static r => string.Join(',', r.Methods), StringComparer.Ordinal)
        )
        {
            var key = RouteKey(route);
            var match = new JsonObject { ["Path"] = route.Path };
            if (route.Methods.Count > 0)
            {
                var methods = new JsonArray();
                foreach (var method in route.Methods)
                {
                    JsonTree.Add(methods, method);
                }

                match["Methods"] = methods;
            }

            if (route.Hosts.Count > 0)
            {
                var hosts = new JsonArray();
                foreach (var host in route.Hosts.OrderBy(static h => h, StringComparer.Ordinal))
                {
                    JsonTree.Add(hosts, host);
                }

                match["Hosts"] = hosts;
            }

            var entry = new JsonObject { ["ClusterId"] = route.Destination, ["Match"] = match };
            if (route.RequestMicroseconds is { } request)
            {
                entry["Timeout"] = ToTimeout(request);
            }

            routes[key] = entry;
        }

        var clusters = new JsonObject();
        foreach (
            var service in table.Services.OrderBy(static s => s.Service, StringComparer.Ordinal)
        )
        {
            if (StrictJsonParser.IsPrototypePollutionKey(service.Service))
            {
                throw new ArgumentException(
                    "Route table service name must not use a forbidden prototype-pollution property name.",
                    nameof(table)
                );
            }

            if (StrictJsonParser.IsPrototypePollutionKey(service.Destination))
            {
                throw new ArgumentException(
                    "Route table destination must not use a forbidden prototype-pollution property name.",
                    nameof(table)
                );
            }

            var destination = new JsonObject();
            var address = "http://" + service.Destination;
            if (
                IsValidDestinationHost(service.Destination)
                && !InjectedServerAddress.IsLoopback(service.Destination)
                && !InjectedServerAddress.IsLoopback(address)
            )
            {
                destination["Address"] = address;
            }

            var destinations = new JsonObject { [service.Destination] = destination };
            clusters[service.Destination] = new JsonObject { ["Destinations"] = destinations };
        }

        return new JsonObject
        {
            ["ReverseProxy"] = new JsonObject { ["Routes"] = routes, ["Clusters"] = clusters },
        };
    }

    public static byte[] WriteUtf8(RouteTable table) =>
        DeterministicJson.Write(Render(table), indented: true);

    private static bool IsValidDestinationHost(string destination)
    {
        if (string.IsNullOrWhiteSpace(destination))
        {
            return false;
        }

        foreach (var c in destination)
        {
            if (char.IsWhiteSpace(c) || char.IsControl(c) || c is '\\' or '/' or '?' or '#' or '@')
            {
                return false;
            }
        }

        return true;
    }

    private static string RouteKey(RouteEntry route) =>
        route.Service + ":" + route.Path + ":" + string.Join(',', route.Methods);

    private static string ToTimeout(long microseconds)
    {
        if (microseconds < 1 || microseconds > RouteHints.MAX_TIMEOUT_MICROSECONDS)
        {
            throw new ArgumentOutOfRangeException(
                nameof(microseconds),
                microseconds,
                $"Timeout microseconds must be between 1 and {RouteHints.MAX_TIMEOUT_MICROSECONDS.ToString(CultureInfo.InvariantCulture)}."
            );
        }

        var ticks = checked(microseconds * 10);
        var span = TimeSpan.FromTicks(ticks);
        return span.ToString("c", CultureInfo.InvariantCulture);
    }
}
