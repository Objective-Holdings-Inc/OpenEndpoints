namespace Minimal.Abstractions.Errors;

public sealed record NotFoundError(string? Message = null) : MinimalError(Message);
