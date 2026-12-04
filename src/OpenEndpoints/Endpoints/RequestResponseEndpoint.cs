using FluentValidation;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.Hosting;
using MinimalEndpoints.Enums;
using MinimalEndpoints.Extensions;
using MinimalEndpoints.Interfaces;

namespace MinimalEndpoints.Endpoints;

public abstract class RequestResponseEndpoint<TEndpoint, TRequest, TResponse>
    : EndpointBase,
        IEndpointRegistration,
        IRequestResponseEndpoint<TEndpoint, TRequest, TResponse>
    where TEndpoint : RequestResponseEndpoint<TEndpoint, TRequest, TResponse>, IEndpoint
    where TRequest : notnull
    where TResponse : notnull
{
    public abstract ValueTask<EndpointResult<TResponse>> HandleAsync(
        TRequest request,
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

    private static RouteHandlerBuilder MapMethod(IEndpointRouteBuilder builder)
    {
        var handler = TEndpoint.Method.ToRequestLocation() switch
        {
            RequestLocations.Parameters => builder.MapMethods(
                TEndpoint.Pattern,
                [TEndpoint.Method.ToHttpMethod().Method],
                (
                    [AsParameters] TRequest request,
                    [FromServices] TEndpoint endpoint,
                    [FromServices] IValidator<TRequest>? validator,
                    CancellationToken cancellationToken
                ) => HandleRequest(request, endpoint, validator, cancellationToken)
            ),
            RequestLocations.Form => builder
                .MapMethods(
                    TEndpoint.Pattern,
                    [TEndpoint.Method.ToHttpMethod().Method],
                    (
                        [FromForm] TRequest request,
                        [FromServices] TEndpoint endpoint,
                        [FromServices] IValidator<TRequest>? validator,
                        CancellationToken cancellationToken
                    ) => HandleRequest(request, endpoint, validator, cancellationToken)
                )
                .AcceptsFormData<TRequest>()
                .DisableAntiforgery(),
            RequestLocations.Body => builder
                .MapMethods(
                    TEndpoint.Pattern,
                    [TEndpoint.Method.ToHttpMethod().Method],
                    (
                        [FromBody] TRequest request,
                        [FromServices] TEndpoint endpoint,
                        [FromServices] IValidator<TRequest>? validator,
                        CancellationToken cancellationToken
                    ) => HandleRequest(request, endpoint, validator, cancellationToken)
                )
                .Accepts<TRequest>("application/json"),
            _ => throw new NotSupportedException(),
        };
        handler.Produces<TResponse>();

        return handler;
    }

    private static async Task<IResult> HandleRequest(
        TRequest request,
        TEndpoint endpoint,
        IValidator<TRequest>? validator,
        CancellationToken cancellationToken
    )
    {
        if (
            validator is not null
            && await validator.Validate(request, cancellationToken) is { } validationProblem
        )
        {
            return validationProblem;
        }

        var result = await endpoint.HandleAsync(request, cancellationToken);

        return result.ToHttpResult<TEndpoint, TResponse>();
    }
}
