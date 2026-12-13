// Copyright (c) 2026 Objective Holdings Inc.
// SPDX-License-Identifier: LicenseRef-Objective-Holdings-SAL-1.0
// Source-available, not open source. Use is subject to LICENSE.md in the repository root.
namespace OpenEndpoints.Abstractions;

/// <summary>
/// HTTP error outcome. Each named derived type carries one standard 4xx or 5xx status.
/// Handlers return these through <c>EndpointResult&lt;T&gt;</c>; the set is open to the library
/// and closed to the host.
/// </summary>
public abstract record Outcome
{
    public abstract int Status { get; }

    public virtual string Title => GetType().Name;

    public string? Detail { get; init; }
}

public sealed record BadRequest : Outcome
{
    public const int StatusCode = 400;

    public override int Status => StatusCode;

    public BadRequest(string? detail = null) => Detail = detail;
}

public sealed record Unauthorized : Outcome
{
    public const int StatusCode = 401;

    public override int Status => StatusCode;

    public string? WwwAuthenticate { get; init; }

    public Unauthorized(string? detail = null, string? wwwAuthenticate = null)
    {
        Detail = detail;
        WwwAuthenticate = wwwAuthenticate;
    }
}

public sealed record Forbidden : Outcome
{
    public const int StatusCode = 403;

    public override int Status => StatusCode;

    public Forbidden(string? detail = null) => Detail = detail;
}

public sealed record NotFound : Outcome
{
    public const int StatusCode = 404;

    public override int Status => StatusCode;

    public NotFound(string? detail = null) => Detail = detail;
}

public sealed record Conflict : Outcome
{
    public const int StatusCode = 409;

    public override int Status => StatusCode;

    public string? FieldName { get; init; }

    public Conflict(string? fieldName = null, string? detail = null)
    {
        FieldName = fieldName;
        Detail = detail;
    }
}

public sealed record RequestTimeout : Outcome
{
    public const int StatusCode = 408;

    public override int Status => StatusCode;

    public RequestTimeout(string? detail = null) => Detail = detail;
}

public sealed record UnprocessableEntity : Outcome
{
    public const int StatusCode = 422;

    public override int Status => StatusCode;

    public UnprocessableEntity(string? detail = null) => Detail = detail;
}

public sealed record ValidationError : Outcome
{
    public const int StatusCode = 422;

    public override int Status => StatusCode;

    public IReadOnlyDictionary<string, string[]> Errors { get; }

    public ValidationError(IReadOnlyDictionary<string, string[]> errors, string? detail = null)
    {
        Errors = new Dictionary<string, string[]>(errors, StringComparer.Ordinal);
        Detail = detail;
    }

    public ValidationError(string detail)
        : this(new Dictionary<string, string[]>(StringComparer.Ordinal), detail) { }
}

public sealed record TooManyRequests : Outcome
{
    public const int StatusCode = 429;

    public override int Status => StatusCode;

    public string? RetryAfter { get; init; }

    public TooManyRequests(string? detail = null, string? retryAfter = null)
    {
        Detail = detail;
        RetryAfter = retryAfter;
    }
}

public sealed record InternalServerError : Outcome
{
    public const int StatusCode = 500;

    public override int Status => StatusCode;

    public InternalServerError(string? detail = null) => Detail = detail;
}
