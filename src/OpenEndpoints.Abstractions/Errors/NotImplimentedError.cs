namespace Minimal.Abstractions.Errors;

public sealed record NotImplementedError(string? Message = null) : MinimalError(Message);
