using System.ComponentModel.DataAnnotations;
using System.Security;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.Hosting;
using Minimal.Abstractions.Exceptions;
using MinimalEndpoints.Errors;

namespace MinimalEndpoints.Extensions;

public static class MinimalEndpointsExtensions
{
    internal static async Task<IResult?> Validate<TRequest>(
        this FluentValidation.IValidator<TRequest>? validator,
        TRequest request,
        CancellationToken cancellationToken
    )
    {
        if (validator is null)
        {
            return null;
        }

        var validationResult = await validator.ValidateAsync(request, cancellationToken);
        if (!validationResult.IsValid)
        {
            return Results.ValidationProblem(validationResult.ToDictionary());
        }

        return null;
    }

    public static RouteHandlerBuilder AcceptsFormData<TRequest>(this RouteHandlerBuilder builder)
        where TRequest : notnull =>
        builder.DisableAntiforgery().Accepts<TRequest>("multipart/form-data");

    /// <summary>
    /// Maps unexpected infrastructure exceptions thrown outside closed EndpointResult arms.
    /// Domain failures must return EndpointResult error cases, not exceptions.
    /// </summary>
    internal static IResult ProcessException(this Exception exception, IHostEnvironment environment)
    {
        switch (exception)
        {
            case AggregateException ae:
                if (
                    ae.InnerExceptions.FirstOrDefault(e =>
                        e is SecurityException or UnauthorizedAccessException
                    ) is
                    { } securityException
                )
                {
                    return Results.Problem(
                        environment.IsDevelopment() ? exception.StackTrace : null,
                        statusCode: StatusCodes.Status403Forbidden,
                        title: securityException.Message,
                        type: securityException.GetType().Name
                    );
                }

                if (
                    ae.InnerExceptions.FirstOrDefault(e => e is NotFoundException) is
                    { } notFoundException
                )
                {
                    return Results.Problem(
                        environment.IsDevelopment() ? exception.StackTrace : null,
                        statusCode: StatusCodes.Status404NotFound,
                        title: notFoundException.Message,
                        type: exception.GetType().Name
                    );
                }

                if (
                    ae.InnerExceptions.FirstOrDefault(e => e is ConflictException) is
                    { } conflictException
                )
                {
                    return Results.Problem(
                        environment.IsDevelopment() ? exception.StackTrace : null,
                        statusCode: StatusCodes.Status409Conflict,
                        title: conflictException.Message,
                        type: conflictException.GetType().Name
                    );
                }

                if (ae.InnerExceptions.Any(e => e is ValidationException))
                {
                    var validationErrors = ae.InnerExceptions.OfType<ValidationException>();
                    return Results.ValidationProblem(
                        validationErrors
                            .GroupBy(
                                g => string.Join(",", g.ValidationResult.MemberNames),
                                StringComparer.Ordinal
                            )
                            .ToDictionary(
                                k => k.Key,
                                v =>
                                    v.Select(e => e.ValidationResult.ErrorMessage ?? e.Message)
                                        .ToArray(),
                                StringComparer.Ordinal
                            )
                    );
                }

                if (ae.InnerExceptions.Any(e => e is FluentValidation.ValidationException))
                {
                    var validationErrors =
                        ae.InnerExceptions.OfType<FluentValidation.ValidationException>();
                    return Results.ValidationProblem(
                        validationErrors
                            .SelectMany(e => e.Errors)
                            .GroupBy(g => g.PropertyName, StringComparer.Ordinal)
                            .ToDictionary(
                                k => k.Key,
                                v => v.Select(e => e.ErrorMessage).ToArray(),
                                StringComparer.Ordinal
                            )
                    );
                }
                return Results.Problem(
                    environment.IsDevelopment() ? exception.StackTrace : null,
                    statusCode: StatusCodes.Status400BadRequest,
                    title: exception.Message,
                    type: exception.GetType().Name
                );
            case ValidationException ve:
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
            case FluentValidation.ValidationException ve:
                return Results.ValidationProblem(
                    ve.Errors.GroupBy(g => g.PropertyName, StringComparer.Ordinal)
                        .ToDictionary(
                            k => k.Key,
                            v => v.Select(e => e.ErrorMessage).ToArray(),
                            StringComparer.Ordinal
                        ),
                    ve.Message
                );

            case SecurityException
            or UnauthorizedAccessException:
                return Results.Problem(
                    environment.IsDevelopment() ? exception.StackTrace : null,
                    statusCode: StatusCodes.Status403Forbidden,
                    title: exception.Message,
                    type: exception.GetType().Name
                );

            case NotFoundException:
                return Results.Problem(
                    environment.IsDevelopment() ? exception.StackTrace : null,
                    statusCode: StatusCodes.Status404NotFound,
                    title: exception.Message,
                    type: exception.GetType().Name
                );
            case ConflictException:
                return Results.Problem(
                    environment.IsDevelopment() ? exception.StackTrace : null,
                    statusCode: StatusCodes.Status409Conflict,
                    title: exception.Message,
                    type: exception.GetType().Name
                );

            default:
                return Results.Problem(
                    environment.IsDevelopment() ? exception.StackTrace : null,
                    statusCode: StatusCodes.Status400BadRequest,
                    title: exception.Message,
                    type: exception.GetType().Name
                );
        }
    }
}
