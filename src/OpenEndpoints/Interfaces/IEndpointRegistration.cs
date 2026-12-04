using System.Diagnostics.CodeAnalysis;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Routing;

namespace OpenEndpoints.Interfaces;

public interface IEndpointRegistration
{
    [RequiresUnreferencedCode(
        "Generic MapMethods uses RequestDelegateFactory. Generated handlers replace this in a later slice. See docs/aot-baseline.md."
    )]
    [RequiresDynamicCode(
        "Generic MapMethods uses RequestDelegateFactory. Generated handlers replace this in a later slice. See docs/aot-baseline.md."
    )]
    public static abstract RouteHandlerBuilder Register(IEndpointRouteBuilder builder);
}
