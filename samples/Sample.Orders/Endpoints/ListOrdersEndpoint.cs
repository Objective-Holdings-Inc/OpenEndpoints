using System.Net;
using OpenEndpoints;
using OpenEndpoints.Abstractions;
using OpenEndpoints.Endpoints;
using OpenEndpoints.Enums;
using OpenEndpoints.Interfaces;
using Sample.Orders.Models;

namespace Sample.Orders.Endpoints;

public sealed class ListOrdersEndpoint
    : ResponseEndpoint<ListOrdersEndpoint, ListOrdersResponse>,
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

    public override ValueTask<EndpointResult<ListOrdersResponse>> HandleAsync(
        CancellationToken cancellationToken
    )
    {
        EndpointResult<ListOrdersResponse> result = new ListOrdersResponse { Items = [] };
        return ValueTask.FromResult(result);
    }
}
