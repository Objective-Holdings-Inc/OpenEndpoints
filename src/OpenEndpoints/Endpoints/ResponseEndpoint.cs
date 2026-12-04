using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.Hosting;
using MinimalEndpoints.Enums;
using MinimalEndpoints.Extensions;
using MinimalEndpoints.Interfaces;

namespace MinimalEndpoints.Endpoints;

public abstract class ResponseEndpoint<TEndpoint, TResponse> : EndpointBase, IEndpointRegistration
    where TEndpoint : ResponseEndpoint<TEndpoint, TResponse>, IEndpoint
    where TResponse : notnull
{
    public abstract ValueTask<EndpointResult<TResponse>> HandleAsync(
        CancellationToken cancellationToken
    );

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
