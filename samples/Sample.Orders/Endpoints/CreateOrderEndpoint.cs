// Copyright (c) 2026 Objective Holdings Inc.
// SPDX-License-Identifier: LicenseRef-Objective-Holdings-SAL-1.0
// Source-available, not open source. Use is subject to LICENSE.md in the repository root.
using System.Net;
using OpenEndpoints;
using OpenEndpoints.Endpoints;
using OpenEndpoints.Enums;
using OpenEndpoints.Interfaces;
using Sample.Orders.Models;

namespace Sample.Orders.Endpoints;

public sealed class CreateOrderEndpoint
    : RequestResponseEndpoint<CreateOrderEndpoint, CreateOrderRequest, OrderDto>,
        IEndpoint
{
    public static string Pattern => "";

    public static EndpointMethods Method => EndpointMethods.Post;

    public static string Name => "CreateOrder";

    public static string DisplayName => "Create order";

    public static string Description => "Creates an order.";

    public static IReadOnlyCollection<string> Tags => ["orders"];

    public static IReadOnlyCollection<HttpStatusCode> Problems => [HttpStatusCode.Conflict];

    public static IReadOnlyCollection<Enum>? Roles => [AppRoles.Writer];

    public override ValueTask<EndpointResult<OrderDto>> HandleAsync(
        CreateOrderRequest request,
        CancellationToken cancellationToken
    )
    {
        ArgumentNullException.ThrowIfNull(request);
        EndpointResult<OrderDto> result = new OrderDto
        {
            Id = Guid.CreateVersion7(),
            Name = request.Name,
            Quantity = request.Quantity,
            Status = OrderStatus.Open,
        };
        return ValueTask.FromResult(result);
    }
}
