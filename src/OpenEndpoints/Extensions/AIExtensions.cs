using Microsoft.Extensions.AI;
using Minimal.Abstractions.Errors;
using MinimalEndpoints.Errors;
using MinimalEndpoints.Interfaces;

namespace MinimalEndpoints.Extensions;

public static class AIExtensions
{
    public static AIFunction ToAIFunction<TEndpoint, TRequest, TResponse>(this TEndpoint endpoint)
        where TEndpoint : IAIEndpoint<TEndpoint, TRequest, TResponse>, IEndpoint
        where TResponse : notnull
    {
        return AIFunctionFactory.Create(HandleAsync, TEndpoint.Name, endpoint.AIUsageDescription);

        async Task<TResponse> HandleAsync(TRequest request)
        {
            var result = await endpoint.HandleAsync(request, CancellationToken.None);

            if (result.Value is MinimalError error)
            {
                throw error.MapException();
            }

            return (TResponse)result.Value;
        }
    }
}
