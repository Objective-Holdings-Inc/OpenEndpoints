namespace Minimal.Abstractions.Errors;

public sealed record ErrorWithCode(string Code, string? Message = null) : MinimalError(Message);
