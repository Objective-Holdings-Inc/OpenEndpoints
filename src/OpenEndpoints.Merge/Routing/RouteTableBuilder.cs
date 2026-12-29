// Copyright (c) 2026 Objective Holdings Inc.
// SPDX-License-Identifier: LicenseRef-Objective-Holdings-SAL-1.0
// Source-available, not open source. Use is subject to LICENSE.md in the repository root.
using System.Globalization;
using System.Text.Json.Nodes;
using OpenEndpoints.Merge.Diagnostics;
using OpenEndpoints.Merge.Documents;
using OpenEndpoints.Merge.Json;

namespace OpenEndpoints.Merge.Routing;

internal static class RouteTableBuilder
{
    public static RouteTable? Build(
        IReadOnlyList<NormalizedDocument> documents,
        JsonObject? openApi,
        long maxDocBytes,
        List<MergeDiagnostic> diagnostics
    )
    {
        var cap = maxDocBytes == long.MaxValue ? long.MaxValue : maxDocBytes + 1L;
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

        var serviceCosts = new Dictionary<string, long>(services.Count, StringComparer.Ordinal);
        foreach (var pair in services)
        {
            var entry = pair.Value;
            var cost = ComputeEntryBytes(
                entry.Service,
                entry.Destination,
                entry.Hosts,
                entry.RequestMicroseconds,
                entry.IdleMicroseconds,
                cap
            );
            serviceCosts[pair.Key] = cost;
        }

        var totalRouteBytes = 0L;
        var routes = new List<RouteEntry>();
        if (openApi is not null)
        {
            foreach (var (path, pathItem) in JsonTree.EnumeratePathItems(openApi))
            {
                var service = JsonTree.GetString(pathItem, "x-openendpoints-service") ?? "";
                services.TryGetValue(service, out var entry);
                var serviceEntryBytes = serviceCosts.TryGetValue(service, out var cachedCost)
                    ? cachedCost
                    : ComputeEntryBytes(
                        service,
                        entry?.Destination ?? service,
                        entry?.Hosts,
                        entry?.RequestMicroseconds,
                        entry?.IdleMicroseconds,
                        cap
                    );
                var pathBytes = JsonTree.EscapedJsonStringBytes(path, cap);
                var routeBytes = AddSaturating(
                    AddSaturating(120L, routes.Count == 0 ? 2L : 0L, cap),
                    AddSaturating(serviceEntryBytes, pathBytes, cap),
                    cap
                );
                if (AddSaturating(totalRouteBytes, routeBytes, cap) > maxDocBytes)
                {
                    diagnostics.Add(
                        new MergeDiagnostic(
                            OemCodes.DocumentTooLarge,
                            MergeSeverity.Error,
                            "/",
                            $"Route table exceeds maxDocumentBytes ({maxDocBytes.ToString(CultureInfo.InvariantCulture)}).",
                            DiagnosticText.BoundedSource(service)
                        )
                    );
                    return null;
                }

                var methods = new List<string>();
                string? operationId = null;
                var roles = new List<string>();
                var rolesPresent = false;
                var denyAll = false;
                foreach (
                    var (method, isAdditional, operation, _) in JsonTree.EnumerateAllOperations(
                        pathItem
                    )
                )
                {
                    methods.Add(isAdditional ? method : method.ToUpperInvariant());
                    operationId ??= JsonTree.GetString(operation, "operationId");
                    var operationRoles = new List<string>();
                    switch (TryReadRoles(operation, operationRoles))
                    {
                        case RolesRead.Present:
                            rolesPresent = true;
                            // One deny-all operation on the path item wins over any-of siblings.
                            if (operationRoles.Count == 0)
                            {
                                denyAll = true;
                            }
                            else if (!denyAll)
                            {
                                roles.AddRange(operationRoles);
                            }

                            break;
                        case RolesRead.Invalid:
                            var rolesLocation = isAdditional
                                ? $"/paths/{JsonPointer.Escape(path)}/additionalOperations/{JsonPointer.Escape(method)}/x-roles"
                                : $"/paths/{JsonPointer.Escape(path)}/{method}/x-roles";
                            diagnostics.Add(
                                new MergeDiagnostic(
                                    OemCodes.InvalidJson,
                                    MergeSeverity.Error,
                                    rolesLocation,
                                    "'x-roles' must be an array of strings, or null.",
                                    DiagnosticText.BoundedSource(service)
                                )
                            );
                            return null;
                    }
                }

                methods.Sort(StringComparer.Ordinal);
                string[]? distinctRoles =
                    !rolesPresent ? null
                    : denyAll ? []
                    : roles
                        .Distinct(StringComparer.Ordinal)
                        .OrderBy(static r => r, StringComparer.Ordinal)
                        .ToArray();

                if (methods.Count > 0)
                {
                    routeBytes = AddSaturating(routeBytes, 7L, cap);
                    foreach (var method in methods)
                    {
                        routeBytes = AddSaturating(
                            routeBytes,
                            AddSaturating(12L, JsonTree.EscapedJsonStringBytes(method, cap), cap),
                            cap
                        );
                    }
                }

                if (operationId is not null)
                {
                    routeBytes = AddSaturating(
                        routeBytes,
                        AddSaturating(25L, JsonTree.EscapedJsonStringBytes(operationId, cap), cap),
                        cap
                    );
                }

                if (distinctRoles is not null)
                {
                    routeBytes = AddSaturating(routeBytes, 26L, cap);
                    foreach (var role in distinctRoles)
                    {
                        routeBytes = AddSaturating(
                            routeBytes,
                            AddSaturating(12L, JsonTree.EscapedJsonStringBytes(role, cap), cap),
                            cap
                        );
                    }
                }

                totalRouteBytes = AddSaturating(totalRouteBytes, routeBytes, cap);
                if (totalRouteBytes > maxDocBytes)
                {
                    diagnostics.Add(
                        new MergeDiagnostic(
                            OemCodes.DocumentTooLarge,
                            MergeSeverity.Error,
                            "/",
                            $"Route table exceeds maxDocumentBytes ({maxDocBytes.ToString(CultureInfo.InvariantCulture)}).",
                            DiagnosticText.BoundedSource(service)
                        )
                    );
                    return null;
                }

                routes.Add(
                    new RouteEntry
                    {
                        Service = service,
                        Destination = entry?.Destination ?? service,
                        Path = path,
                        Methods = methods,
                        OperationId = operationId,
                        Roles = distinctRoles,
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
            if (document.Mounts.Count == 0)
            {
                continue;
            }

            var docEntryBytes = ComputeEntryBytes(
                document.ServiceId,
                document.Destination,
                document.RouteHints?.Hosts,
                document.RouteHints?.RequestMicroseconds,
                document.RouteHints?.IdleMicroseconds,
                cap
            );

            foreach (var mount in document.Mounts)
            {
                var (shape, shapeBaseBytes) =
                    mount.Kind == "webtransport" ? ("webtransport", 153L)
                    : mount.Kind == "websocket" ? ("websocket", 146L)
                    : ("opentransport-hub", 158L);
                var mountPathBytes = AddSaturating(
                    JsonTree.EscapedJsonStringBytes(mount.Path, cap),
                    mount.Path.StartsWith('/', StringComparison.Ordinal) ? 0L : 1L,
                    cap
                );
                var mountRouteBytes = AddSaturating(
                    AddSaturating(shapeBaseBytes, routes.Count == 0 ? 2L : 0L, cap),
                    AddSaturating(docEntryBytes, mountPathBytes, cap),
                    cap
                );
                totalRouteBytes = AddSaturating(totalRouteBytes, mountRouteBytes, cap);
                if (totalRouteBytes > maxDocBytes)
                {
                    diagnostics.Add(
                        new MergeDiagnostic(
                            OemCodes.DocumentTooLarge,
                            MergeSeverity.Error,
                            "/",
                            $"Route table exceeds maxDocumentBytes ({maxDocBytes.ToString(CultureInfo.InvariantCulture)}).",
                            DiagnosticText.BoundedSource(document.ServiceId)
                        )
                    );
                    return null;
                }

                routes.Add(
                    new RouteEntry
                    {
                        Service = document.ServiceId,
                        Destination = document.Destination,
                        Path = mount.Path.StartsWith('/', StringComparison.Ordinal)
                            ? mount.Path
                            : "/" + mount.Path,
                        Methods = mount.Kind == "websocket" ? ["GET"] : ["CONNECT"],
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

    private static long ComputeEntryBytes(
        string service,
        string destination,
        IReadOnlyList<string>? hosts,
        long? requestMicroseconds,
        long? idleMicroseconds,
        long cap
    )
    {
        var cost = AddSaturating(
            JsonTree.EscapedJsonStringBytes(service, cap),
            JsonTree.EscapedJsonStringBytes(destination, cap),
            cap
        );
        if (hosts is { Count: > 0 })
        {
            cost = AddSaturating(cost, 26L, cap);
            foreach (var host in hosts)
            {
                var hostEntryBytes = AddSaturating(
                    12L,
                    JsonTree.EscapedJsonStringBytes(host, cap),
                    cap
                );
                cost = AddSaturating(cost, hostEntryBytes, cap);
            }
        }

        if (requestMicroseconds is not null || idleMicroseconds is not null)
        {
            cost = AddSaturating(cost, 29L, cap);
            if (idleMicroseconds is { } idle)
            {
                cost = AddSaturating(cost, AddSaturating(29L, Digits(idle), cap), cap);
            }

            if (requestMicroseconds is { } request)
            {
                cost = AddSaturating(cost, AddSaturating(32L, Digits(request), cap), cap);
            }

            if (requestMicroseconds is not null && idleMicroseconds is not null)
            {
                cost = AddSaturating(cost, 1L, cap);
            }
        }

        return cost;
    }

    private static long Digits(long value) => value.ToString(CultureInfo.InvariantCulture).Length;

    private static long AddSaturating(long left, long right, long cap) =>
        left >= cap || right >= cap - left ? cap : left + right;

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

    /// <summary>
    /// Reads OpenAPI <c>x-roles</c>. A present array of strings is deny-all when empty and any-of
    /// otherwise; omitted or JSON <c>null</c> is anonymous; any other shape is invalid.
    /// </summary>
    private static RolesRead TryReadRoles(JsonObject operation, List<string> roles)
    {
        if (!operation.TryGetPropertyValue("x-roles", out var node) || node is null)
        {
            return RolesRead.Omitted;
        }

        if (node is not JsonArray array)
        {
            return RolesRead.Invalid;
        }

        foreach (var item in array)
        {
            if (!JsonTree.IsStringValue(item))
            {
                return RolesRead.Invalid;
            }

            if (item is JsonValue value && value.TryGetValue<string>(out var role))
            {
                roles.Add(role);
            }
        }

        return RolesRead.Present;
    }

    private enum RolesRead
    {
        Omitted,
        Present,
        Invalid,
    }
}
