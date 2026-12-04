using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Routing;
using OpenEndpoints.Interfaces;

namespace OpenEndpoints;

public abstract class Group<TSelf>
    where TSelf : Group<TSelf>, IGroup<TSelf>
{
    public static void Register(IEndpointRouteBuilder builder)
    {
        var group = builder.MapGroup(TSelf.Pattern);
        TSelf.RegisterEndpoints(group);
        TSelf.RegisterSubGroups(group);
    }
}
