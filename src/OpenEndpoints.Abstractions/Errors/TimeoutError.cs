namespace Minimal.Abstractions.Errors;

public sealed record TimeoutError(string? Message = null) : MinimalError(Message);
