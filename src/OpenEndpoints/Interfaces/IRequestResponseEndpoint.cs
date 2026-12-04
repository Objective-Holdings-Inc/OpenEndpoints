namespace MinimalEndpoints.Interfaces;

public interface IRequestResponseEndpoint<in TEndpoint, in TRequest, TSuccess>
    where TEndpoint : IRequestResponseEndpoint<TEndpoint, TRequest, TSuccess>, IEndpoint
{
    public ValueTask<EndpointResult<TSuccess>> HandleAsync(
        TRequest request,
        CancellationToken cancellationToken
    );
}
