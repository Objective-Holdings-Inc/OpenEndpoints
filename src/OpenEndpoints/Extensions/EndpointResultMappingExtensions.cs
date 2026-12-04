using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Minimal.Abstractions.Enums;
using Minimal.Abstractions.Errors;
using MinimalEndpoints.Enums;
using MinimalEndpoints.Errors;
using MinimalEndpoints.Interfaces;

namespace MinimalEndpoints.Extensions;

/// <summary>
/// Maps closed EndpointResult values to HTTP results.
/// Does not serialize unions to clients — ProblemDetails / ValidationProblem only.
/// </summary>
public static class EndpointResultMappingExtensions
{
    public static IResult ToHttpResult<TEndpoint, TSuccess>(this EndpointResult<TSuccess> result)
        where TEndpoint : IEndpoint
        where TSuccess : notnull
    {
        if (result.Value is MinimalError error)
        {
            return error.MapError();
        }

        if (result.Value is null)
        {
            return InvalidEndpointResult();
        }

        return MapSuccess<TEndpoint, TSuccess>((TSuccess)result.Value);
    }

    public static IResult ToHttpResult<TEndpoint, TSuccess>(
        this EndpointResult<TSuccess, CommonHttpErrors> result
    )
        where TEndpoint : IEndpoint
        where TSuccess : notnull
    {
        if (result.Value is MinimalError error)
        {
            return error.MapError();
        }

        if (result.Value is null)
        {
            return InvalidEndpointResult();
        }

        return MapSuccess<TEndpoint, TSuccess>((TSuccess)result.Value);
    }

    public static IResult ToHttpErrorResult<TEndpoint>(this EndpointErrorResult result)
        where TEndpoint : IEndpoint
    {
        if (result.Value is MinimalError error)
        {
            return error.MapError();
        }

        throw new InvalidOperationException($"Unexpected result type: {result.GetType().Name}");
    }

    public static IResult ToHttpErrorResult<TEndpoint>(this EndpointSuccessResult result)
        where TEndpoint : IEndpoint
    {
        if (result.Value is MinimalError error)
        {
            return error.MapError();
        }

        if (result.Value is null)
        {
            return InvalidEndpointResult();
        }

        return MapSuccess<TEndpoint, SuccessOutcome>((SuccessOutcome)result.Value);
    }

    public static Exception MapException(this MinimalError error) =>
        error switch
        {
            NotFoundError n => new KeyNotFoundException(n.Message),
            ConflictError c => new InvalidOperationException(c.Message),
            SecurityError s => new UnauthorizedAccessException(s.Message),
            NotFoundOrSecurityError sn => new UnauthorizedAccessException(sn.Message),
            ValidationError v => new ArgumentException(v.Message, nameof(error)),
            BadRequestError b => new ArgumentException(b.Message, nameof(error)),
            TimeoutError t => new TimeoutException(t.Message),
            _ => throw new InvalidOperationException(
                $"Unexpected error type: {error.GetType().Name}"
            ),
        };

    /// <summary>
    /// The RFC 9457 problem for <paramref name="error"/> with the status
    /// <see cref="MapError"/> gives it. Its code names the error, which is what
    /// OpenTransport (WT, WSS, and the REST projection) carries as the title.
    /// </summary>
    public static ProblemDetails ToProblemDetails(this MinimalError error)
    {
        ArgumentNullException.ThrowIfNull(error);
        var code = error.GetType().Name;
        var problem = new ProblemDetails
        {
            Title = code,
            Type = code,
            Detail = error.Message ?? code,
            Status = error switch
            {
                NotFoundError => StatusCodes.Status404NotFound,
                ConflictError => StatusCodes.Status409Conflict,
                SecurityError or NotFoundOrSecurityError => StatusCodes.Status403Forbidden,
                ValidationError or BadRequestError => StatusCodes.Status400BadRequest,
                TimeoutError => StatusCodes.Status408RequestTimeout,
                _ => StatusCodes.Status500InternalServerError,
            },
        };
        if (error is ValidationError validation)
        {
            problem.Extensions["errors"] = validation.Errors;
        }

        return problem;
    }

    public static IResult MapError(this MinimalError error) =>
        error switch
        {
            NotFoundError n => Results.Problem(
                statusCode: StatusCodes.Status404NotFound,
                title: n.Message ?? "Not found",
                type: nameof(NotFoundError)
            ),
            ConflictError c => Results.Problem(
                detail: c.FieldName,
                statusCode: StatusCodes.Status409Conflict,
                title: c.Message ?? "Conflict",
                type: nameof(ConflictError)
            ),
            SecurityError s => Results.Problem(
                statusCode: StatusCodes.Status403Forbidden,
                title: s.Message ?? "Forbidden",
                type: nameof(SecurityError)
            ),
            NotFoundOrSecurityError sn => Results.Problem(
                statusCode: StatusCodes.Status403Forbidden,
                title: sn.Message ?? "Forbidden",
                type: nameof(NotFoundOrSecurityError)
            ),
            ValidationError v => Results.ValidationProblem(
                v.Errors.ToDictionary(
                    static k => k.Key,
                    static k => k.Value,
                    StringComparer.Ordinal
                ),
                title: v.Message
            ),
            BadRequestError b => Results.Problem(
                statusCode: StatusCodes.Status400BadRequest,
                title: b.Message ?? "Bad request",
                type: nameof(BadRequestError)
            ),
            TimeoutError t => Results.Problem(
                statusCode: StatusCodes.Status408RequestTimeout,
                title: t.Message ?? "Request timeout",
                type: nameof(TimeoutError)
            ),
            _ => throw new InvalidOperationException(
                $"Unexpected error type: {error.GetType().Name}"
            ),
        };

    private static IResult InvalidEndpointResult() =>
        Results.Problem(
            statusCode: StatusCodes.Status500InternalServerError,
            title: "Invalid endpoint result",
            type: "InvalidEndpointResult"
        );

    private static IResult MapSuccess<TEndpoint, TSuccess>(TSuccess value)
        where TEndpoint : IEndpoint
    {
        if (value is IResult httpResult)
        {
            return httpResult;
        }

        return TEndpoint.Method == EndpointMethods.Get
            ? Results.Ok(value)
            : Results.Accepted(value: value);
    }
}
