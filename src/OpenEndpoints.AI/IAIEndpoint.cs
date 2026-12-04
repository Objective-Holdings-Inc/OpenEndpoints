using OpenEndpoints.Interfaces;

namespace OpenEndpoints.AI;

public interface IAIEndpoint<TEndpoint, TRequest, TResponse>
    : IRequestResponseEndpoint<TEndpoint, TRequest, TResponse>
    where TEndpoint : IRequestResponseEndpoint<TEndpoint, TRequest, TResponse>, IEndpoint
{
    public string AIUsageDescription { get; }
}
