using Minimal.Abstractions.Enums;
using Minimal.Abstractions.Errors;
using Minimal.Abstractions.Exceptions;

namespace Minimal.Abstractions.Results;

public readonly union SuccessResult(SuccessOutcome, MinimalError)
{
    public static implicit operator SuccessResult(bool outcome) => outcome ? new SuccessResult(SuccessOutcome.Success) : throw new InvalidOperationException("Cannot convert false to SuccessResult.");

    public bool Failure => Value is MinimalError;

    public MinimalError Error => Value as MinimalError ?? throw new InvalidOperationException("Result does not contain an error value.");

    public static implicit operator SuccessResult(Exception exception) =>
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
