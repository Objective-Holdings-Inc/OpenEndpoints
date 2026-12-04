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

public abstract partial class FileResponseEndpoint<TEndpoint> : EndpointBase, IEndpointRegistration
    where TEndpoint : FileResponseEndpoint<TEndpoint>, IEndpoint
{
    public abstract ValueTask<EndpointResult<FileResponse>> HandleAsync(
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
                async (
                    [FromServices] TEndpoint endpoint,
                    [FromServices] IHostEnvironment environment,
                    [FromServices] IHttpContextAccessor httpContextAccessor,
                    [FromServices] ILogger<TEndpoint> logger,
                    CancellationToken cancellationToken
                ) =>
                {
                    var result = await endpoint.HandleAsync(cancellationToken);

                    if (result.Value is MinimalError error)
                    {
                        throw error.MapException();
                    }

                    var file = (FileResponse)result.Value;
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
            )
            .ApplyFileProduces();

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
