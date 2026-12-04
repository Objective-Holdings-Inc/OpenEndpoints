using System.Security;
using OpenEndpoints.Abstractions.Enums;
using OpenEndpoints.Abstractions.Exceptions;

namespace OpenEndpoints.Abstractions.Results;

public readonly union SuccessResult(SuccessOutcome, Outcome)
{
    public static implicit operator SuccessResult(bool outcome) =>
        outcome
            ? new SuccessResult(SuccessOutcome.Success)
            : throw new InvalidOperationException("Cannot convert false to SuccessResult.");

    public bool Failure => Value is Outcome;

    public Outcome Error =>
        Value as Outcome
        ?? throw new InvalidOperationException("Result does not contain an error value.");

    public static implicit operator SuccessResult(Exception exception)
    {
        ArgumentNullException.ThrowIfNull(exception);
        return exception switch
        {
            NotFoundException => new NotFound(exception.Message),
            ConflictException => new Conflict(detail: exception.Message),
            UnauthorizedAccessException or SecurityException => new Forbidden(exception.Message),
            _ => new InternalServerError(exception.Message),
        };
    }
}
