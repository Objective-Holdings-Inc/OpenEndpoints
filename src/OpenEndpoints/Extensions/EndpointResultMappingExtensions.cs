// Copyright (c) 2026 Objective Holdings Inc.
// SPDX-License-Identifier: LicenseRef-Objective-Holdings-SAL-1.0
// Source-available, not open source. Use is subject to LICENSE.md in the repository root.
using System.Diagnostics.CodeAnalysis;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using OpenEndpoints.Abstractions;
using OpenEndpoints.Abstractions.Enums;
using OpenEndpoints.Enums;
using OpenEndpoints.Interfaces;

namespace OpenEndpoints.Extensions;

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
        if (result.Value is Outcome outcome)
        {
            return outcome.MapError();
        }

        if (result.Value is null)
        {
            return InvalidEndpointResult();
        }

        return MapSuccess<TEndpoint, TSuccess>((TSuccess)result.Value);
    }

    public static IResult ToHttpErrorResult<TEndpoint>(this EndpointSuccessResult result)
        where TEndpoint : IEndpoint
    {
        if (result.Value is Outcome outcome)
        {
            return outcome.MapError();
        }

        if (result.Value is null)
        {
            return InvalidEndpointResult();
        }

        return MapSuccess<TEndpoint, SuccessOutcome>((SuccessOutcome)result.Value);
    }

    public static Exception MapException(this Outcome outcome) =>
        outcome switch
        {
            NotFound n => new KeyNotFoundException(n.Detail),
            Conflict c => new InvalidOperationException(c.Detail),
            Forbidden f => new UnauthorizedAccessException(f.Detail),
            Unauthorized u => new UnauthorizedAccessException(u.Detail),
            ValidationError v => new ArgumentException(v.Detail, nameof(outcome)),
            BadRequest b => new ArgumentException(b.Detail, nameof(outcome)),
            UnprocessableEntity e => new ArgumentException(e.Detail, nameof(outcome)),
            RequestTimeout t => new TimeoutException(t.Detail),
            TooManyRequests r => new TimeoutException(r.Detail),
            InternalServerError i => new InvalidOperationException(i.Detail),
            _ => new InvalidOperationException(
                $"Unexpected outcome type: {outcome.GetType().Name}"
            ),
        };

    /// <summary>
    /// The RFC 9457 problem for <paramref name="outcome"/>. Its type is the outcome name,
    /// which is what the transport layer carries as the problem title.
    /// </summary>
    public static ProblemDetails ToProblemDetails(this Outcome outcome)
    {
        ArgumentNullException.ThrowIfNull(outcome);
        var code = outcome.GetType().Name;
        var problem = new ProblemDetails
        {
            Title = code,
            Type = code,
            Detail = outcome is Conflict { FieldName: { Length: > 0 } fieldName }
                ? fieldName
                : outcome.Detail ?? code,
            Status = outcome.Status,
        };
        if (outcome is ValidationError validation)
        {
            problem.Extensions["errors"] = validation.Errors;
        }

        return problem;
    }

    public static IResult MapError(this Outcome outcome)
    {
        ArgumentNullException.ThrowIfNull(outcome);
        if (outcome is ValidationError validation)
        {
            return ValidationProblem(validation);
        }

        return new OutcomeProblemResult(outcome);
    }

    [UnconditionalSuppressMessage(
        "TrimAnalysis",
        "IL2026",
        Justification = "ValidationProblemDetails is a library-owned type; generated codecs replace this in a later slice. See docs/aot-baseline.md."
    )]
    [UnconditionalSuppressMessage(
        "AotAnalysis",
        "IL3050",
        Justification = "ValidationProblemDetails is a library-owned type; generated codecs replace this in a later slice. See docs/aot-baseline.md."
    )]
    private static IResult ValidationProblem(ValidationError validation) =>
        Results.ValidationProblem(
            validation.Errors.ToDictionary(
                static k => k.Key,
                static k => k.Value,
                StringComparer.Ordinal
            ),
            title: validation.Detail,
            type: nameof(ValidationError),
            statusCode: ValidationError.StatusCode
        );

    private static IResult InvalidEndpointResult() =>
        Results.Problem(
            statusCode: StatusCodes.Status500InternalServerError,
            title: "Invalid endpoint result",
            type: "InvalidEndpointResult"
        );

    [UnconditionalSuppressMessage(
        "TrimAnalysis",
        "IL2026",
        Justification = "ASP.NET Results.Ok/Accepted serialize object until generated codecs land. See docs/aot-baseline.md."
    )]
    [UnconditionalSuppressMessage(
        "AotAnalysis",
        "IL3050",
        Justification = "ASP.NET Results.Ok/Accepted serialize object until generated codecs land. See docs/aot-baseline.md."
    )]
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

    private sealed class OutcomeProblemResult(Outcome outcome) : IResult
    {
        [UnconditionalSuppressMessage(
            "TrimAnalysis",
            "IL2026",
            Justification = "ProblemDetails is a library-owned type; generated codecs replace this in a later slice. See docs/aot-baseline.md."
        )]
        [UnconditionalSuppressMessage(
            "AotAnalysis",
            "IL3050",
            Justification = "ProblemDetails is a library-owned type; generated codecs replace this in a later slice. See docs/aot-baseline.md."
        )]
        public Task ExecuteAsync(HttpContext httpContext)
        {
            switch (outcome)
            {
                case Unauthorized { WwwAuthenticate: { Length: > 0 } scheme }:
                    httpContext.Response.Headers.WWWAuthenticate = scheme;
                    break;
                case TooManyRequests { RetryAfter: { Length: > 0 } retry }:
                    httpContext.Response.Headers.RetryAfter = retry;
                    break;
            }

            var problem = outcome.ToProblemDetails();
            return Results
                .Problem(
                    detail: problem.Detail,
                    statusCode: problem.Status,
                    title: problem.Title,
                    type: problem.Type
                )
                .ExecuteAsync(httpContext);
        }
    }
}
