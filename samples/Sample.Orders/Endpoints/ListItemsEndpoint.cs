// Copyright (c) 2026 Objective Holdings Inc.
// SPDX-License-Identifier: LicenseRef-Objective-Holdings-SAL-1.0
// Source-available, not open source. Use is subject to LICENSE.md in the repository root.
using System.Net;
using OpenEndpoints;
using OpenEndpoints.Endpoints;
using OpenEndpoints.Enums;
using OpenEndpoints.Interfaces;

namespace Sample.Orders.Endpoints;

public sealed class ListItemsEndpoint : ResponseEndpoint<ListItemsEndpoint, ItemList>, IEndpoint
{
    public static string Pattern => "";

    public static EndpointMethods Method => EndpointMethods.Get;

    public static string Name => "ListItems";

    public static string DisplayName => "List items";

    public static string Description => "Line items of an order group.";

    public static IReadOnlyCollection<string> Tags => ["orders"];

    public static IReadOnlyCollection<HttpStatusCode> Problems => [];

    public static IReadOnlyCollection<Enum>? Roles => [AppRoles.Reader];

    public override ValueTask<EndpointResult<ItemList>> HandleAsync(
        CancellationToken cancellationToken
    )
    {
        EndpointResult<ItemList> result = new ItemList { Names = [] };
        return ValueTask.FromResult(result);
    }
}

public sealed record ItemList
{
    public required IReadOnlyList<string> Names { get; init; }
}
