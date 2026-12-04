using FluentValidation;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Minimal.Abstractions.Errors;
using MinimalEndpoints.Enums;
using MinimalEndpoints.Errors;
using MinimalEndpoints.Extensions;
using MinimalEndpoints.Interfaces;
using MinimalEndpoints.Models;

namespace MinimalEndpoints.Endpoints;

public abstract partial class RequestFileResponseEndpoint<TEndpoint, TRequest>
    : EndpointBase,
        IEndpointRegistration
    where TEndpoint : RequestFileResponseEndpoint<TEndpoint, TRequest>, IEndpoint
    where TRequest : notnull
{
    public abstract ValueTask<EndpointResult<FileResponse>> HandleAsync(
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
                    [FromServices] IHttpContextAccessor httpContextAccessor,
                    [FromServices] ILogger<TEndpoint> logger,
                    CancellationToken cancellationToken
                ) =>
                    HandleRequest(
                        request,
                        endpoint,
                        validator,
                        httpContextAccessor,
                        logger,
                        cancellationToken
                    )
            ),
            RequestLocations.Form => builder
                .MapMethods(
                    TEndpoint.Pattern,
                    [TEndpoint.Method.ToHttpMethod().Method],
                    (
                        [FromForm] TRequest request,
                        [FromServices] TEndpoint endpoint,
                        [FromServices] IValidator<TRequest>? validator,
                        [FromServices] IHttpContextAccessor httpContextAccessor,
                        [FromServices] ILogger<TEndpoint> logger,
                        CancellationToken cancellationToken
                    ) =>
                        HandleRequest(
                            request,
                            endpoint,
                            validator,
                            httpContextAccessor,
                            logger,
                            cancellationToken
                        )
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
                        [FromServices] IHttpContextAccessor httpContextAccessor,
                        [FromServices] ILogger<TEndpoint> logger,
                        CancellationToken cancellationToken
                    ) =>
                        HandleRequest(
                            request,
                            endpoint,
                            validator,
                            httpContextAccessor,
                            logger,
                            cancellationToken
                        )
                )
                .Accepts<TRequest>("application/json"),
            _ => throw new NotSupportedException(),
        };

        handler.ApplyFileProduces();
        return handler;
    }

    private static async Task<IResult> HandleRequest(
        TRequest request,
        TEndpoint endpoint,
        IValidator<TRequest>? validator,
        IHttpContextAccessor httpContextAccessor,
        ILogger<TEndpoint> logger,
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

        if (result.Value is MinimalError error)
        {
            throw error.MapException();
        }

        var file = (FileResponse)result.Value!;
        httpContextAccessor.HttpContext!.Response.OnCompleted(async () =>
        {
            try
            {
                await file.Stream.DisposeAsync();
                if (!string.IsNullOrEmpty(file.FileToDeleteOnClose))
                {
                    File.Delete(file.FileToDeleteOnClose);
                }
                else if (file.OnComplete is not null)
                {
                    await file.OnComplete(cancellationToken);
                }
            }
            catch (Exception ex)
            {
                Log.TheTemporaryFileCouldNotDeleted(logger, ex);
            }
        });

        return Results.File(
            file.Stream,
            file.ContentType ?? "application/octet-stream",
            file.FileName
        );
    }

    private static partial class Log
    {
        [LoggerMessage(
            EventId = 1,
            Level = LogLevel.Error,
            Message = "The temporary file could not be deleted."
        )]
        public static partial void TheTemporaryFileCouldNotDeleted(
            ILogger logger,
            Exception exception
        );
    }
}
