using System.Diagnostics.CodeAnalysis;
using Microsoft.Extensions.AI;
using OpenEndpoints.Abstractions;
using OpenEndpoints.Interfaces;

namespace OpenEndpoints.Extensions;

public static class AIExtensions
{
    [RequiresUnreferencedCode(
        "AIFunctionFactory reflects over the delegate. Move to OpenEndpoints.AI generated factories in a later slice. See docs/aot-baseline.md."
    )]
    [RequiresDynamicCode(
        "AIFunctionFactory reflects over the delegate. Move to OpenEndpoints.AI generated factories in a later slice. See docs/aot-baseline.md."
    )]
    public static AIFunction ToAIFunction<TEndpoint, TRequest, TResponse>(this TEndpoint endpoint)
        where TEndpoint : IAIEndpoint<TEndpoint, TRequest, TResponse>, IEndpoint
        where TResponse : notnull
    {
        return AIFunctionFactory.Create(HandleAsync, TEndpoint.Name, endpoint.AIUsageDescription);

        async Task<TResponse> HandleAsync(TRequest request)
        {
            var result = await endpoint.HandleAsync(request, CancellationToken.None);

            if (result.Value is Outcome outcome)
            {
                throw outcome.MapException();
            }

            return (TResponse)result.Value!;
        }
    }
}
