using Microsoft.AspNetCore.Routing;
using OpenEndpoints;
using OpenEndpoints.Interfaces;
using Sample.Orders.Endpoints;

namespace Sample.Orders.Groups;

public sealed class ItemsGroup : Group<ItemsGroup>, IGroup<ItemsGroup>
{
    public static string Pattern => "/items";

    public static void RegisterEndpoints(IEndpointRouteBuilder builder)
    {
        ListItemsEndpoint.Register(builder);
    }

    public static void RegisterSubGroups(IEndpointRouteBuilder builder) { }
}
