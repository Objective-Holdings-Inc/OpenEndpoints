using System.Diagnostics.CodeAnalysis;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Routing;
using OpenEndpoints.Enums;
using OpenEndpoints.Extensions;
using OpenEndpoints.Interfaces;

namespace OpenEndpoints.Endpoints;

public abstract class ResponseEndpoint<TEndpoint, TResponse> : EndpointBase, IEndpointRegistration
    where TEndpoint : ResponseEndpoint<TEndpoint, TResponse>, IEndpoint
    where TResponse : notnull
{
    public abstract ValueTask<EndpointResult<TResponse>> HandleAsync(
        CancellationToken cancellationToken
    );

    [RequiresUnreferencedCode(
        "Generic MapMethods uses RequestDelegateFactory. Generated handlers replace this in a later slice. See docs/aot-baseline.md."
    )]
    [RequiresDynamicCode(
        "Generic MapMethods uses RequestDelegateFactory. Generated handlers replace this in a later slice. See docs/aot-baseline.md."
    )]
    public static RouteHandlerBuilder Register(IEndpointRouteBuilder builder)
    {
        var handler = MapMethod(builder);

        if (TEndpoint.Method == EndpointMethods.FormPost)
        {
            handler.DisableAntiforgery();
        }

        handler.ApplyProblems<TEndpoint>();
        handler.ApplySecurity<TEndpoint>();
        handler.ApplyMetadata<TEndpoint>();
        TEndpoint.Configure(handler);

        return handler;
    }

    [RequiresUnreferencedCode(
        "Generic MapMethods uses RequestDelegateFactory. Generated handlers replace this in a later slice. See docs/aot-baseline.md."
    )]
    [RequiresDynamicCode(
        "Generic MapMethods uses RequestDelegateFactory. Generated handlers replace this in a later slice. See docs/aot-baseline.md."
    )]
    private static RouteHandlerBuilder MapMethod(IEndpointRouteBuilder builder) =>
        builder
            .MapMethods(
                TEndpoint.Pattern,
                [TEndpoint.Method.ToHttpMethod().Method],
                async ([FromServices] TEndpoint endpoint, CancellationToken cancellationToken) =>
                {
                    var result = await endpoint.HandleAsync(cancellationToken);

                    return result.ToHttpResult<TEndpoint, TResponse>();
                }
            )
            .Produces<TResponse>();
}
