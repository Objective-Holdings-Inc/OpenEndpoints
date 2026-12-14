// Copyright (c) 2026 Objective Holdings Inc.
// SPDX-License-Identifier: LicenseRef-Objective-Holdings-SAL-1.0
// Source-available, not open source. Use is subject to LICENSE.md in the repository root.
using System.Net;
using Microsoft.AspNetCore.Http;
using OpenEndpoints;
using OpenEndpoints.Endpoints;
using OpenEndpoints.Enums;
using OpenEndpoints.Interfaces;
using Sample.Orders.Models;

namespace Sample.Orders.Endpoints;

public sealed class UploadReceiptEndpoint
    : RequestResponseEndpoint<UploadReceiptEndpoint, UploadReceiptRequest, OrderDto>,
        IEndpoint
{
    public static string Pattern => "/{Id:guid}/receipt";

    public static EndpointMethods Method => EndpointMethods.FormPost;

    public static string Name => "UploadReceipt";

    public static string DisplayName => "Upload receipt";

    public static string Description => "Attaches a receipt file to an order.";

    public static IReadOnlyCollection<string> Tags => ["orders"];

    public static IReadOnlyCollection<HttpStatusCode> Problems => [HttpStatusCode.NotFound];

    public static IReadOnlyCollection<Enum>? Roles => [AppRoles.Writer];

    public override ValueTask<EndpointResult<OrderDto>> HandleAsync(
        UploadReceiptRequest request,
        CancellationToken cancellationToken
    )
    {
        ArgumentNullException.ThrowIfNull(request);
        EndpointResult<OrderDto> result = new OrderDto
        {
            Id = request.Id,
            Name = request.File.FileName,
            Quantity = 0,
            Status = OrderStatus.Open,
        };
        return ValueTask.FromResult(result);
    }
}

public sealed record UploadReceiptRequest
{
    public required Guid Id { get; init; }

    public required IFormFile File { get; init; }
}
