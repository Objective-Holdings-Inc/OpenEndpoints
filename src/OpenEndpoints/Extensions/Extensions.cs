using System.ComponentModel.DataAnnotations;
using System.Diagnostics.CodeAnalysis;
using System.Security;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using OpenEndpoints.Abstractions;
using OpenEndpoints.Abstractions.Exceptions;

namespace OpenEndpoints.Extensions;

public static class OpenEndpointsExtensions
{
    internal static async Task<IResult?> Validate<TRequest>(
        this IRequestValidator<TRequest>? validator,
        TRequest request,
        CancellationToken cancellationToken
    )
    {
        if (validator is null)
        {
            return null;
        }

        var errors = await validator.ValidateAsync(request, cancellationToken);
        return errors is { Count: > 0 } ? new ValidationError(errors).MapError() : null;
    }

    public static RouteHandlerBuilder AcceptsFormData<TRequest>(this RouteHandlerBuilder builder)
        where TRequest : notnull =>
        builder.DisableAntiforgery().Accepts<TRequest>("multipart/form-data");

    /// <summary>
    /// Maps unexpected infrastructure exceptions thrown outside closed EndpointResult arms.
    /// Domain failures must return EndpointResult error cases, not exceptions. With
    /// <paramref name="detailed"/> off the problem carries the same fixed title and detail per
    /// status as <see cref="Handlers.GlobalExceptionHandler"/>, and neither the exception type
    /// nor its message, because exception text can carry store keys, ids and personal data.
    /// Validation messages are written by the developer for the caller and stay visible.
    /// </summary>
    [UnconditionalSuppressMessage(
        "TrimAnalysis",
        "IL2026",
        Justification = "Results.Problem/ValidationProblem serialize object until generated codecs land. See docs/aot-baseline.md."
    )]
    [UnconditionalSuppressMessage(
        "AotAnalysis",
        "IL3050",
        Justification = "Results.Problem/ValidationProblem serialize object until generated codecs land. See docs/aot-baseline.md."
    )]
    internal static IResult ProcessException(this Exception exception, bool detailed)
    {
        if (exception is AggregateException aggregate)
        {
            if (aggregate.InnerExceptions.Any(static e => e is ValidationException))
            {
                return Results.ValidationProblem(
                    aggregate
                        .InnerExceptions.OfType<ValidationException>()
                        .GroupBy(
                            static g => string.Join(",", g.ValidationResult.MemberNames),
                            StringComparer.Ordinal
                        )
                        .ToDictionary(
                            static k => k.Key,
                            static v =>
                                v.Select(static e => e.ValidationResult.ErrorMessage ?? e.Message)
                                    .ToArray(),
                            StringComparer.Ordinal
                        )
                );
            }

            var mapped = aggregate.InnerExceptions.FirstOrDefault(static e =>
                e is SecurityException or UnauthorizedAccessException
            )
                ?? aggregate.InnerExceptions.FirstOrDefault(static e => e is NotFoundException)
                ?? aggregate.InnerExceptions.FirstOrDefault(static e => e is ConflictException);
            return mapped is null
                ? Problem(StatusCodes.Status400BadRequest, aggregate, aggregate, detailed)
                : Problem(StatusOf(mapped), mapped, aggregate, detailed);
        }

        if (exception is ValidationException ve)
        {
            return Results.ValidationProblem(
                new Dictionary<string, string[]>(StringComparer.Ordinal)
                {
                    {
                        ve.ValidationResult.MemberNames.FirstOrDefault() ?? "ValidationError",
                        new[] { ve.ValidationResult.ErrorMessage ?? ve.Message }
                    },
                },
                ve.Message
            );
        }

        return Problem(StatusOf(exception), exception, exception, detailed);
    }

    private static int StatusOf(Exception exception) =>
        exception switch
        {
            SecurityException or UnauthorizedAccessException => StatusCodes.Status403Forbidden,
            NotFoundException => StatusCodes.Status404NotFound,
            ConflictException => StatusCodes.Status409Conflict,
            _ => StatusCodes.Status400BadRequest,
        };

    [UnconditionalSuppressMessage(
        "TrimAnalysis",
        "IL2026",
        Justification = "Results.Problem serializes object until generated codecs land. See docs/aot-baseline.md."
    )]
    [UnconditionalSuppressMessage(
        "AotAnalysis",
        "IL3050",
        Justification = "Results.Problem serializes object until generated codecs land. See docs/aot-baseline.md."
    )]
    private static IResult Problem(int status, Exception shown, Exception thrown, bool detailed)
    {
        if (detailed)
        {
            return Results.Problem(
                thrown.StackTrace,
                statusCode: status,
                title: shown.Message,
                type: shown.GetType().Name
            );
        }

        var (title, detail) = status switch
        {
            StatusCodes.Status403Forbidden => ("Unauthorized", "Access is denied."),
            StatusCodes.Status404NotFound => ("Not Found", "The requested item was not found."),
            StatusCodes.Status409Conflict => (
                "Conflict",
                "The request conflicts with the current state of the record."
            ),
            _ => ("Bad Request Data", "The request could not be processed."),
        };
        return Results.Problem(detail, statusCode: status, title: title);
    }
}
