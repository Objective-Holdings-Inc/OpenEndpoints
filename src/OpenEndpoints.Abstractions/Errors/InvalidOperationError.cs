namespace Minimal.Abstractions.Errors;

public sealed record InvalidOperationError(string? Message = null) : MinimalError(Message);
