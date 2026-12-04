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

public abstract class RequestEndpoint<TEndpoint, TRequest> : EndpointBase, IEndpointRegistration
    where TEndpoint : RequestEndpoint<TEndpoint, TRequest>, IEndpoint
    where TRequest : notnull
{
    public abstract ValueTask<EndpointSuccessResult> HandleAsync(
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
                ) => HandleRequestAsync(request, endpoint, validator, cancellationToken)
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
                    ) => HandleRequestAsync(request, endpoint, validator, cancellationToken)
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
                    ) => HandleRequestAsync(request, endpoint, validator, cancellationToken)
                )
                .Accepts<TRequest>("application/json"),
            _ => throw new NotSupportedException(),
        };

        handler.Produces(
            TEndpoint.Method == EndpointMethods.Get
                ? StatusCodes.Status200OK
                : StatusCodes.Status202Accepted
        );

        return handler;
    }

    private static async ValueTask<IResult> HandleRequestAsync(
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

        return result.ToHttpErrorResult<TEndpoint>();
    }
}
