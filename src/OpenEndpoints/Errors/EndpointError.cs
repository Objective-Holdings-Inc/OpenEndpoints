using Minimal.Abstractions.Errors;

namespace MinimalEndpoints.Errors;

public record EndpointError(string? Message = null) : MinimalError(Message);
