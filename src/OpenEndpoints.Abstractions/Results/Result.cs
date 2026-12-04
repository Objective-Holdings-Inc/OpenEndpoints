using Minimal.Abstractions.Exceptions;
using Minimal.Abstractions.Errors;

namespace Minimal.Abstractions.Results;

public readonly union Result<TSuccess>(TSuccess, MinimalError)
{
    public TSuccess Success => Value is TSuccess success ? success : throw new InvalidOperationException("Result does not contain a success value.");

    public bool Failure => Value is MinimalError;

    public MinimalError Error => Value as MinimalError ?? throw new InvalidOperationException("Result does not contain an error value.");

    public static implicit operator Result<TSuccess>(Exception exception) =>
        exception switch
        {
            NotFoundOrSecurityException => new NotFoundOrSecurityError(exception.Message),
            NotFoundException => new NotFoundError(exception.Message),
            ConflictException => new ConflictError(string.Empty, exception.Message) { FieldName = string.Empty },
            UnauthorizedAccessException or System.Security.SecurityException => new SecurityError(exception.Message),
            NotImplementedException => new NotImplementedError(exception.Message),
            _ => new InvalidOperationError(exception.Message),
        };
}
