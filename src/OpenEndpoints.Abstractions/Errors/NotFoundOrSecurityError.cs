namespace Minimal.Abstractions.Errors;

/// <summary>Thrown only for unexpected infrastructure faults outside closed EndpointResult arms.</summary>
public sealed record NotFoundOrSecurityError(string? Message = null) : MinimalError(Message);
