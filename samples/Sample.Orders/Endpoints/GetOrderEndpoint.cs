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

public sealed class GetOrderEndpoint
    : RequestResponseEndpoint<GetOrderEndpoint, GetOrderRequest, OrderDto>,
        IEndpoint
{
    public static string Pattern => "/{Id:guid}";

    public static EndpointMethods Method => EndpointMethods.Get;

    public static string Name => "GetOrder";

    public static string DisplayName => "Get order";

    public static string Description => "Returns one order by id.";

    public static IReadOnlyCollection<string> Tags => ["orders"];

    public static IReadOnlyCollection<HttpStatusCode> Problems => [HttpStatusCode.NotFound];

    public static IReadOnlyCollection<Enum>? Roles => [AppRoles.Reader];

    public override ValueTask<EndpointResult<OrderDto>> HandleAsync(
        GetOrderRequest request,
        CancellationToken cancellationToken
    )
    {
        EndpointResult<OrderDto> result = new NotFound("order");
        return ValueTask.FromResult(result);
    }
}
