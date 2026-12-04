using System.Security;
using OpenEndpoints.Abstractions.Exceptions;

namespace OpenEndpoints.Abstractions.Results;

public readonly union Result<TSuccess>(TSuccess, Outcome)
{
    public TSuccess Success =>
        Value is TSuccess success
            ? success
            : throw new InvalidOperationException("Result does not contain a success value.");

    public bool Failure => Value is Outcome;

    public Outcome Error =>
        Value as Outcome
        ?? throw new InvalidOperationException("Result does not contain an error value.");

    public static implicit operator Result<TSuccess>(Exception exception)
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
