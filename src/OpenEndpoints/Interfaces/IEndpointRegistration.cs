using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Routing;

namespace OpenEndpoints.Interfaces;

public interface IEndpointRegistration
{
    /// <summary>
    /// Maps the endpoint onto <paramref name="builder"/>: its generated handler, or the dynamic
    /// path while <see cref="Runtime.DynamicRegistration.IsSupported"/>.
    /// </summary>
    public static abstract RouteHandlerBuilder Register(IEndpointRouteBuilder builder);
}
