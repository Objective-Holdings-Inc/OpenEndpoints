namespace Minimal.Abstractions.Errors;

public sealed record ExpiredError(string? Message = null) : MinimalError(Message);
