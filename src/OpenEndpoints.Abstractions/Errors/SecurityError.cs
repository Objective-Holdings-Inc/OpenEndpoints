namespace Minimal.Abstractions.Errors;

public sealed record SecurityError(string? Message = null) : MinimalError(Message) { }
