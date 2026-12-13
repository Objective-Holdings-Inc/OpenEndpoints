// Copyright (c) 2026 Objective Holdings Inc.
// SPDX-License-Identifier: LicenseRef-Objective-Holdings-SAL-1.0
// Source-available, not open source. Use is subject to LICENSE.md in the repository root.
using System.Text.Json.Nodes;
using OpenEndpoints.Merge.Documents;
using OpenEndpoints.Merge.Json;

namespace OpenEndpoints.Merge.Routing;

internal static class RouteTableBuilder
{
    public static RouteTable Build(IReadOnlyList<NormalizedDocument> documents, JsonObject? openApi)
    {
        var services = new Dictionary<string, RouteServiceEntry>(StringComparer.Ordinal);
        foreach (var document in documents)
        {
            if (!services.TryGetValue(document.ServiceId, out var existing))
            {
                services[document.ServiceId] = ToService(document);
            }
            else
            {
                services[document.ServiceId] = MergeService(existing, document);
            }
        }

        var routes = new List<RouteEntry>();
        if (openApi is not null)
        {
            foreach (var (path, pathItem) in JsonTree.EnumeratePathItems(openApi))
            {
                var service = JsonTree.GetString(pathItem, "x-openendpoints-service") ?? "";
                services.TryGetValue(service, out var entry);
                var methods = new List<string>();
                string? operationId = null;
                var roles = new List<string>();
                foreach (var (method, operation) in JsonTree.EnumerateOperations(pathItem))
                {
                    methods.Add(method.ToUpperInvariant());
                    operationId ??= JsonTree.GetString(operation, "operationId");
                    roles.AddRange(ReadRoles(operation));
                }

                methods.Sort(StringComparer.Ordinal);
                routes.Add(
                    new RouteEntry
                    {
                        Service = service,
                        Destination = entry?.Destination ?? service,
                        Path = path,
                        Methods = methods,
                        OperationId = operationId,
                        Roles = roles
                            .Distinct(StringComparer.Ordinal)
                            .OrderBy(static r => r, StringComparer.Ordinal)
                            .ToArray(),
                        Shape = "rest",
                        Hosts = entry?.Hosts ?? [],
                        RequestMicroseconds = entry?.RequestMicroseconds,
                        IdleMicroseconds = entry?.IdleMicroseconds,
                    }
                );
            }
        }

        foreach (var document in documents)
        {
            foreach (var mount in document.Mounts)
            {
                var shape =
                    mount.Kind == "webtransport" ? "webtransport"
                    : mount.Kind == "websocket" ? "websocket"
                    : "opentransport-hub";
                routes.Add(
                    new RouteEntry
                    {
                        Service = document.ServiceId,
                        Destination = document.Destination,
                        Path = mount.Path.StartsWith('/', StringComparison.Ordinal)
                            ? mount.Path
                            : "/" + mount.Path,
                        Methods = ["CONNECT"],
                        Shape = shape,
                        Hosts = document.RouteHints?.Hosts ?? [],
                        RequestMicroseconds = document.RouteHints?.RequestMicroseconds,
                        IdleMicroseconds = document.RouteHints?.IdleMicroseconds,
                    }
                );
            }
        }

        return new RouteTable
        {
            Services = services
                .Values.OrderBy(static s => s.Service, StringComparer.Ordinal)
                .ToArray(),
            Routes = routes,
        };
    }

    private static RouteServiceEntry ToService(NormalizedDocument document)
    {
        var hints = document.RouteHints;
        return new RouteServiceEntry
        {
            Service = document.ServiceId,
            Prefix = string.IsNullOrEmpty(document.MountPrefix) ? "/" : document.MountPrefix,
            StripPrefix = document.StripPrefix,
            Destination = document.Destination,
            Protocols = hints?.Protocols ?? ["http1", "http2"],
            Hosts = hints?.Hosts ?? [],
            Mounts = document.Mounts,
            RequestMicroseconds = hints?.RequestMicroseconds,
            IdleMicroseconds = hints?.IdleMicroseconds,
            MaxRequestBodyBytes = hints?.MaxRequestBodyBytes,
            Policies = hints?.Policies ?? [],
        };
    }

    private static RouteServiceEntry MergeService(
        RouteServiceEntry existing,
        NormalizedDocument document
    )
    {
        var mounts = existing.Mounts.Concat(document.Mounts).Distinct().ToArray();
        return new RouteServiceEntry
        {
            Service = existing.Service,
            Prefix = existing.Prefix,
            StripPrefix = existing.StripPrefix,
            Destination = existing.Destination,
            Protocols = existing.Protocols,
            Hosts = existing.Hosts,
            Mounts = mounts,
            RequestMicroseconds = existing.RequestMicroseconds,
            IdleMicroseconds = existing.IdleMicroseconds,
            MaxRequestBodyBytes = existing.MaxRequestBodyBytes,
            Policies = existing.Policies,
        };
    }

    private static IEnumerable<string> ReadRoles(JsonObject operation)
    {
        if (operation.TryGetPropertyValue("x-roles", out var node) && node is JsonArray array)
        {
            foreach (var item in array)
            {
                if (item is JsonValue value && value.TryGetValue<string>(out var role))
                {
                    yield return role;
                }
            }
        }
    }
}
