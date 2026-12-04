using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Routing;

namespace MinimalEndpoints.Interfaces;

public interface IGroup<TSelf>
    where TSelf : IGroup<TSelf>
{
    public static abstract string Pattern { get; }

    public static void Register(IEndpointRouteBuilder builder)
    {
        var group = builder.MapGroup(TSelf.Pattern);
        TSelf.RegisterEndpoints(group);
        TSelf.RegisterSubGroups(group);
    }

    public static abstract void RegisterEndpoints(IEndpointRouteBuilder builder);
    public static abstract void RegisterSubGroups(IEndpointRouteBuilder builder);
}
