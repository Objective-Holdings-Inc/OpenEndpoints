namespace MinimalEndpoints.Errors;

public sealed record BadRequestError(string? Message = null) : EndpointError(Message);
