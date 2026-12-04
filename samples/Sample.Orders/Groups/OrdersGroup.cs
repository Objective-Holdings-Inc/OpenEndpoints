using Microsoft.AspNetCore.Routing;
using OpenEndpoints;
using OpenEndpoints.Interfaces;
using Sample.Orders.Endpoints;

namespace Sample.Orders.Groups;

public sealed class OrdersGroup : Group<OrdersGroup>, IGroup<OrdersGroup>
{
    public static string Pattern => "/orders";

    public static void RegisterEndpoints(IEndpointRouteBuilder builder)
    {
        ListOrdersEndpoint.Register(builder);
        GetOrderEndpoint.Register(builder);
        CreateOrderEndpoint.Register(builder);
        UploadReceiptEndpoint.Register(builder);
    }

    public static void RegisterSubGroups(IEndpointRouteBuilder builder)
    {
        ItemsGroup.Register(builder);
    }
}
