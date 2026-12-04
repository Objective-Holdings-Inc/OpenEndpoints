using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Routing;

namespace MinimalEndpoints.Interfaces;

public interface IEndpointRegistration
{
    public static abstract RouteHandlerBuilder Register(IEndpointRouteBuilder builder);
}
