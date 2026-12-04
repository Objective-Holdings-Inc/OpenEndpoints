using System.ComponentModel.DataAnnotations;
using System.Diagnostics.CodeAnalysis;
using System.Security;
using System.Text.Json;
using Microsoft.AspNetCore.Diagnostics;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Http.Features;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using OpenEndpoints.Extensions;
using Raven.Client.Exceptions;

namespace OpenEndpoints.Handlers;

public sealed partial class GlobalExceptionHandler(
    ILogger<GlobalExceptionHandler> logger,
    IOptions<OpenEndpointsOptions> options,
    IProblemDetailsService problemDetailsService
) : IExceptionHandler
{
    public async ValueTask<bool> TryHandleAsync(
        HttpContext httpContext,
        Exception exception,
        CancellationToken cancellationToken
    )
    {
        ArgumentNullException.ThrowIfNull(httpContext);
        ArgumentNullException.ThrowIfNull(exception);
        if (httpContext.RequestAborted.IsCancellationRequested)
        {
            return true;
        }

        if (exception is ConcurrencyException)
        {
            Log.WriteConflict(logger, exception, httpContext.TraceIdentifier);
        }
        else
        {
            Log.UnexpectedUnhandledException(logger, exception, httpContext.TraceIdentifier);
        }

        if (httpContext.Response.HasStarted) //We can't write the response if it's already started
        {
            return false;
        }

        var problemDetails = ToProblemDetails(exception, options.Value.DetailedErrors);
        problemDetails.Instance = $"{httpContext.Request.Method} {httpContext.Request.Path}";

        problemDetails.Extensions.TryAdd("requestId", httpContext.TraceIdentifier);
        var activity = httpContext.Features.Get<IHttpActivityFeature>()?.Activity;
        problemDetails.Extensions.TryAdd("traceId", activity?.Id);

        httpContext.Response.StatusCode = problemDetails.Status ?? StatusCodes.Status400BadRequest;
        return await problemDetailsService.TryWriteAsync(
            new ProblemDetailsContext
            {
                HttpContext = httpContext,
                ProblemDetails = problemDetails,
                Exception = exception,
            }
        );
    }

    /// <summary>
    /// When <paramref name="detailed"/> is true, the response carries the exception's own text
    /// and type. Otherwise it answers a fixed text per status, with no exception type and no
    /// message, because exception text can carry store keys, ids and personal data. The full
    /// exception is in the server log under the request id the response carries.
    /// </summary>
    [UnconditionalSuppressMessage(
        "TrimAnalysis",
        "IL2026",
        Justification = "ProblemDetails.Extensions values are string or string[]; generated codecs replace this in a later slice. See docs/aot-baseline.md."
    )]
    private static ProblemDetails ToProblemDetails(Exception exception, bool detailed)
    {
        var type = detailed ? exception.GetType().Name : null;
        return exception switch
        {
            ValidationException ve => new ValidationProblemDetails
            {
                Status = StatusCodes.Status400BadRequest,
                Type = type,
                Title = "Validation Exception",
                Detail = ve.ValidationResult.ErrorMessage ?? ve.Message,
                Errors =
                {
                    {
                        ve.ValidationResult.ErrorMessage ?? "Validation Error",
                        ve.ValidationResult.MemberNames.ToArray()
                    },
                },
            },
            FluentValidation.ValidationException ve => new ValidationProblemDetails
            {
                Status = StatusCodes.Status400BadRequest,
                Type = type,
                Title = "Validation Exception",
                Detail = ve.Message,
                Errors = ve
                    .Errors.GroupBy(g => g.PropertyName, StringComparer.Ordinal)
                    .ToDictionary(
                        k => k.Key,
                        v => v.Select(e => e.ErrorMessage).ToArray(),
                        StringComparer.Ordinal
                    ),
            },
            // ASP.NET wraps a request body it cannot read (bad JSON, a missing required member)
            // in this exception with the status it chose (400); without this case it fell to 500.
            BadHttpRequestException bre => new ValidationProblemDetails
            {
                Status = bre.StatusCode,
                Type = type,
                Title = "Validation Exception",
                Detail = detailed ? bre.GetDescription(detailed) : "The request body is not valid.",
                Errors =
                {
                    {
                        "request",
                        [detailed ? (bre.InnerException ?? bre).Message : "The value is not valid."]
                    },
                },
            },
            JsonException je => new ValidationProblemDetails
            {
                Status = StatusCodes.Status400BadRequest,
                Type = type,
                Title = "Validation Exception",
                Detail = detailed ? je.Message : "The request body is not valid.",
                Errors =
                {
                    {
                        string.IsNullOrWhiteSpace(je.Path) ? "request" : je.Path,
                        [detailed ? je.Message : "The value is not valid."]
                    },
                },
            },
            // The record changed between the read and the write (another request, a second device):
            // the caller reads it again and repeats. Its own text names store keys and change
            // vectors, so it is never sent.
            ConcurrencyException => new ProblemDetails
            {
                Status = StatusCodes.Status409Conflict,
                Type = type,
                Title = "record-changed",
                Detail = "It changed while you were saving. Try again.",
            },
            TimeoutException te => new ProblemDetails
            {
                Status = StatusCodes.Status408RequestTimeout,
                Type = type,
                Title = "A timeout occurred",
                Detail = detailed ? te.GetDescription(detailed) : "The request timed out.",
            },
            UnauthorizedAccessException or SecurityException => new ProblemDetails
            {
                Status = StatusCodes.Status403Forbidden,
                Type = type,
                Title = "Unauthorized",
                Detail = detailed ? exception.GetDescription(detailed) : "Access is denied.",
            },
            // File and AI endpoint paths throw MapException(), which uses KeyNotFoundException for NotFound.
            KeyNotFoundException => new ProblemDetails
            {
                Status = StatusCodes.Status404NotFound,
                Type = type,
                Title = "Not Found",
                Detail = detailed
                    ? exception.GetDescription(detailed)
                    : "The requested item was not found.",
            },
            InvalidOperationException or ArgumentException => //Note: Includes all other types of argument exception
            new ProblemDetails
            {
                Status = StatusCodes.Status400BadRequest,
                Type = type,
                Title = "Bad Request Data",
                Detail = detailed
                    ? exception.GetDescription(detailed)
                    : "The request could not be processed.",
            },
            _ => new()
            {
                Status = StatusCodes.Status500InternalServerError,
                Type = type,
                Title = detailed ? exception.Message : "An unexpected error occurred",
                Detail = detailed
                    ? exception.GetDescription(detailed)
                    : "An unexpected error occurred. Quote the request id when reporting it.",
            },
        };
    }

    private static partial class Log
    {
        [LoggerMessage(
            EventId = 1,
            Level = LogLevel.Critical,
            Message = "An unexpected and unhandled exception occurred. RequestId={RequestId}"
        )]
        public static partial void UnexpectedUnhandledException(
            ILogger logger,
            Exception exception,
            string requestId
        );

        [LoggerMessage(
            EventId = 2,
            Level = LogLevel.Warning,
            Message = "A write lost to another write of the same record. RequestId={RequestId}"
        )]
        public static partial void WriteConflict(
            ILogger logger,
            Exception exception,
            string requestId
        );
    }
}
