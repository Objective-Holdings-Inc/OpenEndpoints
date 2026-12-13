// Copyright (c) 2026 Objective Holdings Inc.
// SPDX-License-Identifier: LicenseRef-Objective-Holdings-SAL-1.0
// Source-available, not open source. Use is subject to LICENSE.md in the repository root.
using System.Net;
using OpenEndpoints;
using OpenEndpoints.Abstractions;
using OpenEndpoints.Endpoints;
using OpenEndpoints.Enums;
using OpenEndpoints.Interfaces;
using Sample.Orders.Models;

namespace Sample.Orders.Endpoints;

public sealed class ListOrdersEndpoint
    : ResponseEndpoint<ListOrdersEndpoint, PagedResult<OrderDto>>,
        IEndpoint
{
    public static string Pattern => "";

    public static EndpointMethods Method => EndpointMethods.Get;

    public static string Name => "ListOrders";

    public static string DisplayName => "List orders";

    public static string Description => "Returns every order.";

    public static IReadOnlyCollection<string> Tags => ["orders"];

    public static IReadOnlyCollection<HttpStatusCode> Problems => [];

    public static IReadOnlyCollection<Enum>? Roles => [AppRoles.Reader];

    public override ValueTask<EndpointResult<PagedResult<OrderDto>>> HandleAsync(
        CancellationToken cancellationToken
    )
    {
        EndpointResult<PagedResult<OrderDto>> result = new PagedResult<OrderDto>
        {
            Items = [],
            Total = 0,
        };
        return ValueTask.FromResult(result);
    }
}
